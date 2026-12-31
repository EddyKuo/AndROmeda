#include "windows/misc_windows.hpp"
#include "locale/fallback_names.hpp"

#include "windows/item_source.hpp"
#include "ui/line_break.hpp"
#include "ui/text_colour.hpp"
#include "windows/item_tooltip.hpp"
#include "windows/social_data.hpp" // whose name an item carries

#include "ui/chat_tabs.hpp"

#include "ro/appearance.hpp"
#include "ro/grf.hpp"

#include <algorithm>
#include <cctype>
#include <cmath>

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#endif

using namespace ui;
using namespace equip_misc;

namespace {

const ro::Rgba red{255, 120, 120, 255}, blue{140, 190, 255, 255};

std::size_t utf8_length(unsigned char c) { return c < 0xc0 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4; }

bool hex6(const std::string& s, std::size_t at) {
    if (at + 6 > s.size()) return false;
    for (std::size_t i = at; i < at + 6; ++i) {
        if (!std::isxdigit(static_cast<unsigned char>(s[i]))) return false;
    }
    return true;
}

ro::Rgba parse_rgb(const std::string& s, std::size_t at) {
    const auto v = std::stoul(s.substr(at, 6), nullptr, 16);
    return {std::uint8_t(v >> 16), std::uint8_t(v >> 8), std::uint8_t(v), 255};
}


std::string refine_prefix(std::uint8_t refine) { return refine ? "+" + std::to_string(refine) + " " : std::string{}; }

// Legacy text (twRO book files are Big5) as UTF-8.
std::string from_big5(std::string_view bytes) {
#ifdef _WIN32
    if (bytes.empty()) return {};
    const int wide_n = MultiByteToWideChar(950, 0, bytes.data(), int(bytes.size()), nullptr, 0);
    if (wide_n <= 0) return std::string(bytes);
    std::wstring wide(std::size_t(wide_n), L'\0');
    MultiByteToWideChar(950, 0, bytes.data(), int(bytes.size()), wide.data(), wide_n);
    const int n = WideCharToMultiByte(CP_UTF8, 0, wide.data(), wide_n, nullptr, 0, nullptr, nullptr);
    if (n <= 0) return std::string(bytes); // review client#39
    std::string out(std::size_t(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wide.data(), wide_n, out.data(), n, nullptr, nullptr);
    return out;
#else
    return std::string(bytes); // 推論: other systems would need iconv; not built here
#endif
}

std::string book_path(std::uint32_t item_id) { return "data/book/" + std::to_string(item_id) + ".txt"; }

// The icon of an item, 24 x 24, or a placeholder box.
void put_icon(Panel& panel, const WindowContext& ctx, std::uint32_t item_id, int x, int y) {
    auto& out = panel.canvas();
    fill(out, x, y, 26, 26, slot_bg);
    frame(out, x, y, 26, 26, slot_edge);
    if (const auto* icon = ctx.item_icon ? ctx.item_icon(item_id) : nullptr) blit(out, *icon, x + 1, y + 1);
}

} // namespace

// --- shared ------------------------------------------------------------------

const std::vector<EquipSlotName>& general_slots() {
    static const std::vector<EquipSlotName> slots{
        {eqp_head_top, "上段頭飾"}, {eqp_head_mid, "中段頭飾"}, {eqp_head_low, "下段頭飾"}, {eqp_armor, "鎧甲"},
        {eqp_hand_r, "右手"},       {eqp_hand_l, "左手"},       {eqp_garment, "披肩"},     {eqp_shoes, "鞋子"},
        {eqp_acc_l, "飾品（左）"},  {eqp_acc_r, "飾品（右）"},  {eqp_ammo, "箭矢"}};
    return slots;
}

const std::vector<EquipSlotName>& costume_slots() {
    static const std::vector<EquipSlotName> slots{
        {eqp_costume_head_top, "造型上段"}, {eqp_costume_head_mid, "造型中段"}, {eqp_costume_head_low, "造型下段"},
        {eqp_costume_garment, "造型披肩"},  {eqp_shadow_armor, "影子鎧甲"},     {eqp_shadow_weapon, "影子武器"},
        {eqp_shadow_shield, "影子盾牌"},    {eqp_shadow_shoes, "影子鞋子"},     {eqp_shadow_acc_r, "影子飾品（右）"},
        {eqp_shadow_acc_l, "影子飾品（左）"}};
    return slots;
}

std::string slot_names(std::uint32_t location) {
    std::string out;
    for (const auto* list : {&general_slots(), &costume_slots()}) {
        for (const auto& slot : *list) {
            if (location & slot.bit) out += (out.empty() ? "" : "、") + std::string(slot.name);
        }
    }
    return out;
}

std::vector<DescPiece> desc_pieces(const std::string& line, ro::Rgba base) {
    std::vector<DescPiece> out;
    ro::Rgba color = base;
    std::string run;
    for (std::size_t i = 0; i < line.size();) {
        if (line[i] == '^' && hex6(line, i + 1)) {
            if (!run.empty()) out.push_back({std::move(run), color});
            run.clear();
            const auto c = parse_rgb(line, i + 1);
            // ^000000 ends a colour in the descriptions: back to the base.
            // On this client's dark panels (a light base colour) dark codes are
            // lifted; on a light page (the book) they stay.
            color = (c[0] == 0 && c[1] == 0 && c[2] == 0) ? base
                    : text_colour::dark_panel(base)       ? text_colour::readable_on_dark(c)
                                                          : c;
            i += 7;
            continue;
        }
        if (line[i] == '\r') {
            ++i;
            continue;
        }
        const auto n = std::min(utf8_length(static_cast<unsigned char>(line[i])), line.size() - i);
        run.append(line, i, n);
        i += n;
    }
    if (!run.empty()) out.push_back({std::move(run), color});
    return out;
}

int draw_coloured(Panel& panel, const TextRenderer& text, int x, int y, int width, const std::string& line,
                  ro::Rgba base, bool draw, float size, int line_h) {
    // review client#38: measured without drawing (TextRenderer::measure gives
    // the same widths as rendering each prefix did).
    const auto measure = [&](std::string_view s) { return text.measure(s, size); };
    const auto pieces = desc_pieces(line, base);
    std::string plain; // the line without its colours: where it is broken does not depend on them
    for (const auto& piece : pieces) plain += piece.text;
    const auto starts = line_break::rows(plain, [&](std::string_view part) { return measure(part) <= width; });
    if (!draw) return int(starts.size());
    std::size_t begin = 0; // of the piece, in plain
    for (const auto& piece : pieces) {
        const std::size_t end = begin + piece.text.size();
        for (std::size_t row = 0; row < starts.size(); ++row) {
            const std::size_t row_end = row + 1 < starts.size() ? starts[row + 1] : plain.size();
            const std::size_t from = std::max(begin, starts[row]), to = std::min(end, row_end);
            if (from >= to) continue;
            const auto img = text.render(plain.substr(from, to - from), size, piece.color);
            const int left = measure(std::string_view(plain).substr(starts[row], from - starts[row]));
            text_left(panel.canvas(), img, x + left, y + int(row) * line_h + int(img.image.height));
        }
        begin = end;
    }
    return int(starts.size());
}

// --- Escape ------------------------------------------------------------------

void EscapeMenu::refresh(const TextRenderer& text, bool dead, bool siegfried) {
    const int stamp = int(dead) + 2 * int(dead && siegfried);
    if (drawn_ == stamp && panel.width()) return;
    drawn_ = stamp;
    // Escape.html: the buttons are images (esc_01a.bmp ...); these labels are
    // this client's own. Title msg 1483 "Select Option".
    std::vector<std::pair<std::string, int>> buttons;
    if (dead && siegfried) buttons.push_back({"原地復活", resurrect}); // social: CZ_STANDING_RESURRECTION
    if (dead) buttons.push_back({"回到儲存點", savepoint});
    buttons.push_back({"回到角色選擇", charselect});
    if (!dead) {
        buttons.push_back({"設定", settings});
        buttons.push_back({"快捷鍵設定", hotkeys});
    }
    buttons.push_back({"離開遊戲", exit});
    buttons.push_back({"取消", cancel});
    constexpr int w = 220, bh = 26;
    panel.begin(text, w, title_h + 8 + int(buttons.size()) * (bh + 6) + 4, "選項", "Esc");
    int y = title_h + 8;
    for (const auto& [label, action] : buttons) {
        panel.button(text, pad, y, w - 2 * pad, bh, label, action);
        y += bh + 6;
    }
}

// --- the bar under the equipment window ---------------------------------------

void EquipBar::refresh(const WindowContext& ctx) {
    const auto* data = ctx.equip_misc;
    if (!data) return;
    const int w = std::max(330, data->equip_w);
    // review client#32: redrawn only when what it shows changed.
    const std::string key = std::to_string(w) + "/" + std::to_string(int(data->show_equip.value_or(false))) + "/" +
                            std::to_string(int(data->hide_costumes.value_or(false)));
    if (key == drawn_ && panel.width()) return;
    drawn_ = key;
    // A strip without a title: begin() then paint over its title bar (its
    // close box stays clickable and is ignored by EquipMiscWindows).
    panel.begin(ctx.text, w, 34, "", "");
    fill(panel.canvas(), 0, 0, w, 34, ui::panel);
    frame(panel.canvas(), 0, 0, w, 34, border);
    const bool on = data->show_equip.value_or(false);
    // EquipmentCommon.js: the check box sends CZ_CONFIG 0 with the new value.
    panel.button(ctx.text, 6, 5, 120, 24, std::string(on ? "[v] " : "[ ] ") + "開放裝備查看", show_equip);
    // The costume box is ticked when costumes are shown (checkbox_0 when
    // _hideCostume, EquipmentCommon.js setCostumeConfig).
    const bool costumes = !data->hide_costumes.value_or(false);
    panel.button(ctx.text, 132, 5, 100, 24, std::string(costumes ? "[v] " : "[ ] ") + "顯示服裝", hide_costumes);
    panel.button(ctx.text, 238, 5, 80, 24, "裝備切換", open_switch);
}

// --- PlayerViewEquip ------------------------------------------------------------

void PlayerViewWindow::on_hot(const Hot& hot) {
    if (hot.action == tab && hot.arg != tab_) {
        tab_ = hot.arg;
        drawn_ = ~0u;
    }
}

void PlayerViewWindow::refresh(const WindowContext& ctx) {
    auto* data = ctx.equip_misc;
    if (!data || !data->viewed) return;
    if (drawn_ == data->viewed_version && drawn_tab_ == tab_ && panel.width()) return;
    drawn_ = data->viewed_version;
    drawn_tab_ = tab_;
    const auto& who = *data->viewed;
    const auto& slots = tab_ == 0 ? general_slots() : costume_slots();
    constexpr int doll_w = 110, row_h = 30, list_w = 300;
    const int w = 2 * pad + doll_w + 8 + list_w;
    const int h = title_h + 8 + 24 + 6 + int(slots.size()) * row_h + 8;
    // msg 1361 "%s's Equipment"; the wording is this client's own.
    panel.begin(ctx.text, w, h, who.name + " 的裝備", "");
    int x = pad;
    for (int t = 0; t < 2; ++t) {
        panel.button(ctx.text, x, title_h + 6, 70, 22, t == 0 ? "一般" : "造型／影子", tab, t, true, t == tab_);
        x += 74;
    }
    // The character: checkEquipLoc picks the worn item's sprite number for
    // each headgear slot and the garment, of the shown tab.
    auto look = who.look;
    look.weapon = 0;
    look.shield = 0;
    const auto sprite_at = [&](std::uint32_t bit) -> std::uint16_t {
        for (const auto& item : who.items) {
            if (item.wear & bit) return item.sprite;
        }
        return 0;
    };
    look.head_bottom = sprite_at(tab_ == 0 ? eqp_head_low : eqp_costume_head_low);
    look.head_top = sprite_at(tab_ == 0 ? eqp_head_top : eqp_costume_head_top);
    look.head_mid = sprite_at(tab_ == 0 ? eqp_head_mid : eqp_costume_head_mid);
    look.robe = sprite_at(tab_ == 0 ? eqp_garment : eqp_costume_garment);
    const int top = title_h + 6 + 28;
    auto& out = panel.canvas();
    fill(out, pad, top, doll_w, h - top - 8, field_bg);
    frame(out, pad, top, doll_w, h - top - 8, slot_edge);
    if (data->render_doll) {
        const auto doll = data->render_doll(look, 0);
        if (doll.image.width) {
            // SpriteRenderer.bind2DContext(ctx, 30, 130): the feet near the bottom.
            const int fx = pad + doll_w / 2 - doll.origin_x, fy = top + 150 - doll.origin_y;
            blit(out, doll.image, fx, fy);
        }
    }
    int y = top;
    const int lx = pad + doll_w + 8;
    for (const auto& slot : slots) {
        const ViewedItem* found = nullptr;
        for (const auto& item : who.items) {
            if (item.wear & slot.bit) found = &item;
        }
        fill(out, lx, y, list_w, row_h - 2, ro::Rgba{40, 44, 58, 255});
        panel.label(ctx.text, lx + 4, y + 7, slot.name, dim, 12);
        if (found) {
            put_icon(panel, ctx, found->item_id, lx + 92, y + 1);
            panel.item(lx, y, list_w, row_h - 2,
                       {.item_id = found->item_id, .refine = found->refine, .grade = found->grade,
                        .identified = found->identified, .cards = found->cards, .type = found->type,
                        .location = found->location});
            std::string name = refine_prefix(found->refine) + ctx.name(found->item_id);
            if (!found->identified) name += "（未鑑定）";
            panel.label(ctx.text, lx + 122, y + 1, name, found->damaged ? red : white, 12);
            std::string cards;
            for (const auto card : found->cards) {
                // Cards are item IDs above 4000 here; forged / named items use
                // card[0] 0x00ff / 0x00fe / 0xff00 (ItemCompare.js hideslots).
                if (card && card != 0x00ff && card != 0x00fe && card != 0xff00 && found->cards[0] < 0xff00 &&
                    found->cards[0] != 0x00ff && found->cards[0] != 0x00fe) {
                    cards += (cards.empty() ? "" : "、") + ctx.name(card);
                }
            }
            if (!cards.empty()) panel.label(ctx.text, lx + 122, y + 15, cards, blue, 11);
        }
        y += row_h;
    }
}

// --- SwitchEquip ---------------------------------------------------------------

void SwitchEquipWindow::refresh(const WindowContext& ctx, double now_ms) {
    auto* data = ctx.equip_misc;
    if (!data) return;
    const auto& slots = tab_ == 0 ? general_slots() : costume_slots();
    constexpr int row_h = 30, w = 330;
    const double wait = data->switch_ready_ms - now_ms;
    const bool ready = wait <= 0;
    // review client#32: redrawn only when the items, the tab or the shown
    // seconds changed.
    std::string key = std::to_string(tab_) + "/" + std::to_string(ready ? -1 : int(std::ceil(wait / 1000)));
    for (const auto& [index, position] : data->switch_items) {
        const auto* item = ctx.item_at(index);
        key += "/" + std::to_string(index) + ":" + std::to_string(position) + ":" +
               std::to_string(item ? item->item_id : 0) + ":" + std::to_string(item ? item->refine : 0);
    }
    if (key == drawn_ && panel.width()) return;
    drawn_ = key;
    const int h = title_h + 8 + 24 + 6 + int(slots.size()) * row_h + 8 + 30 + 20;
    panel.begin(ctx.text, w, h, "裝備切換", "");
    for (int t = 0; t < 2; ++t) {
        panel.button(ctx.text, pad + t * 74, title_h + 6, 70, 22, t == 0 ? "一般" : "造型／影子", tab, t, true,
                     t == tab_);
    }
    auto& out = panel.canvas();
    int y = title_h + 6 + 28;
    for (const auto& slot : slots) {
        fill(out, pad, y, w - 2 * pad, row_h - 2, ro::Rgba{40, 44, 58, 255});
        panel.label(ctx.text, pad + 4, y + 7, slot.name, dim, 12);
        for (const auto& [index, position] : data->switch_items) {
            if (!(position & slot.bit)) continue;
            const auto* item = ctx.item_at(index);
            const std::uint32_t id = item ? item->item_id : 0;
            put_icon(panel, ctx, id, pad + 104, y + 1);
            if (item) panel.item(pad, y, w - 2 * pad, row_h - 2, item_tooltip::source_of(*item));
            panel.label(ctx.text, pad + 134, y + 7,
                        item ? refine_prefix(item->refine) + ctx.name(id) : "#" + std::to_string(index), white, 12);
            // onSwitchEquipUnEquip: a double-click takes it out.
            panel.area(pad, y, w - 2 * pad, row_h - 2, row, index);
            break;
        }
        y += row_h;
    }
    panel.button(ctx.text, pad, y + 4, w - 2 * pad, 26,
                 ready ? "切換裝備" : "切換裝備（" + std::to_string(int(std::ceil(wait / 1000))) + " 秒）", do_switch, 0,
                 ready && !data->switch_items.empty());
    panel.label(ctx.text, pad, y + 34, "背包裡雙擊裝備加入，雙擊這裡的列取出", dim, 11);
}

void SwitchEquipWindow::on_hot(const Hot& hot, int clicks, const WindowContext& ctx, double now_ms) {
    auto* data = ctx.equip_misc;
    if (!data) return;
    if (hot.action == tab) tab_ = hot.arg;
    else if (hot.action == row && clicks >= 2) data->switch_remove(std::uint16_t(hot.arg));
    else if (hot.action == do_switch) data->full_switch(now_ms);
}

// --- ItemCompare -----------------------------------------------------------------

void ItemCompareWindow::refresh(const WindowContext& ctx) {
    if (!item_) return;
    // The item may have moved (worn, dropped): use the bag's copy.
    if (in_bag_) {
        const auto* now = ctx.item_at(item_->index);
        if (!now || now->item_id != item_->item_id) {
            panel.place.visible = false;
            return;
        }
        item_ = *now;
    }
    const auto& item = *item_;
    // Equipment.isInEquipList(item.location): what is worn where it goes.
    std::vector<const ro::protocol::InventoryItem*> worn;
    if (ctx.inventory) {
        for (const auto& [index, other] : *ctx.inventory) {
            if (!(in_bag_ && index == item.index) && other.wear_state && (other.wear_state & item.location)) worn.push_back(&other);
        }
    }
    // review client#32: dirty_ (show) or a change of this item or of what is
    // worn there redraws; otherwise the last drawing stays.
    const auto options_key = [](const ro::protocol::InventoryItem& it) {
        std::string out;
        for (const auto& o : it.options) out += "," + std::to_string(o.index) + "=" + std::to_string(o.value);
        return out;
    };
    const auto item_key = [&](const ro::protocol::InventoryItem& it) {
        return std::to_string(it.index) + ":" + std::to_string(it.item_id) + ":" + std::to_string(it.refine) + ":" +
               std::to_string(int(it.identified)) + ":" + std::to_string(it.location) + ":" + std::to_string(it.type) + ":" +
               std::to_string(it.cards[0]) + "," + std::to_string(it.cards[1]) + "," + std::to_string(it.cards[2]) + "," +
               std::to_string(it.cards[3]) + options_key(it);
    };
    std::string key = item_key(item) + (ctx.social ? "@" + std::to_string(ctx.social->names_version) : std::string{});
    for (const auto* other : worn) key += "/" + item_key(*other);
    if (!dirty_ && key == drawn_ && panel.width()) return;
    dirty_ = false;
    drawn_ = key;
    constexpr int col_w = 230, card_h = 92, option_h = 16;
    // Its random options come under the cards, a line each.
    const auto options_of = [&](const ro::protocol::InventoryItem& it) {
        return item_tooltip::option_lines(item_tooltip::source_of(it).options, ctx.option_text);
    };
    const auto height_of = [&](const ro::protocol::InventoryItem& it) { return card_h + option_h * int(options_of(it).size()); };
    int worn_h = worn.empty() ? card_h + 4 : 0;
    for (const auto* other : worn) worn_h += height_of(*other) + 4;
    const int w = width;
    const int h = title_h + 8 + std::max(height_of(item) + 4, worn_h) + 34;
    panel.begin(ctx.text, w, h, "物品比較", "");
    auto& out = panel.canvas();
    const auto card = [&](int x, int y, const ro::protocol::InventoryItem& it, const std::string& heading) {
        const int box_h = height_of(it);
        fill(out, x, y, col_w, box_h, ro::Rgba{40, 44, 58, 255});
        frame(out, x, y, col_w, box_h, slot_edge);
        panel.label(ctx.text, x + 6, y + 4, heading, gold, 12);
        put_icon(panel, ctx, it.item_id, x + 6, y + 22);
        panel.item(x, y, col_w, box_h, item_tooltip::source_of(it));
        std::string name = ctx.name(it.item_id);
        if (it.identified && ctx.social) name = ctx.social->name_on(it.item_id, it.cards, name);
        name = refine_prefix(it.refine) + name;
        if (!it.identified) name += "（未鑑定）";
        panel.label(ctx.text, x + 38, y + 22, name, white, 12);
        panel.label(ctx.text, x + 38, y + 40, "位置：" + slot_names(it.location), dim, 11);
        static const char* const types[] = {"", "", "", "", "防具", "武器", "", "", "", "", "彈藥", "", "影子裝備"};
        const char* type = it.type < std::size(types) ? types[it.type] : "";
        panel.label(ctx.text, x + 38, y + 58, std::string("類型：") + (*type ? type : "裝備"), dim, 11);
        std::string cards;
        for (const auto id : item_tooltip::card_ids(it.cards)) cards += (cards.empty() ? "卡片：" : "、") + ctx.name(id);
        if (!cards.empty()) panel.label(ctx.text, x + 38, y + 74, ui::Panel::wrap(ctx.text, cards, col_w - 44, 11).front(), gold, 11);
        int row = y + card_h - 2;
        for (const auto& option : options_of(it)) {
            panel.label(ctx.text, x + 38, row, ui::Panel::wrap(ctx.text, option, col_w - 44, 11).front(), white, 11);
            row += option_h;
        }
    };
    card(pad, title_h + 8, item, "這件");
    int y = title_h + 8;
    if (worn.empty()) {
        fill(out, pad + col_w + 8, y, col_w, card_h, ro::Rgba{40, 44, 58, 255});
        panel.label(ctx.text, pad + col_w + 16, y + 36, "這個位置目前沒有裝備", dim, 12);
    }
    for (const auto* other : worn) {
        card(pad + col_w + 8, y, *other, "目前裝備");
        y += height_of(*other) + 4;
    }
    // ItemInfo.js canPreviewItem: headgear or garment with a sprite.
    constexpr std::uint32_t previewable = eqp_head_low | eqp_head_mid | eqp_head_top | eqp_costume_head_low |
                                          eqp_costume_head_mid | eqp_costume_head_top | eqp_costume_garment;
    const auto view = ctx.equip_misc && ctx.equip_misc->db ? ctx.equip_misc->db->item_appearance(item.item_id)
                                                           : std::nullopt;
    const bool can = (item.location & previewable) && view && view->view_id > 0;
    panel.button(ctx.text, pad, h - 30, 100, 24, "預覽", preview, 0, can);
}

// --- ItemPreview ---------------------------------------------------------------------

void ItemPreviewWindow::on_hot(const Hot& hot) {
    if (hot.action == left) direction_ = (direction_ + 1) % 8;
    if (hot.action == right) direction_ = (direction_ + 7) % 8;
    if (hot.action == toggle) removed_ = !removed_;
}

void ItemPreviewWindow::refresh(const WindowContext& ctx) {
    auto* data = ctx.equip_misc;
    constexpr int w = 200, h = 230;
    // Drawing the doll reads sprites: only when something changed.
    std::string key = std::to_string(item_id_) + "/" + std::to_string(direction_) + "/" + std::to_string(removed_);
    if (data) {
        const auto& l = data->hero_look;
        for (const int v : {int(l.job), int(l.hair), int(l.head_top), int(l.head_mid), int(l.head_bottom), int(l.robe),
                            int(l.hair_palette), int(l.body_palette), int(l.sex)}) {
            key += "/" + std::to_string(v);
        }
    }
    if (key == drawn_ && panel.width()) return;
    drawn_ = key;
    panel.begin(ctx.text, w, h, "預覽：" + ctx.name(item_id_), "");
    auto& out = panel.canvas();
    fill(out, pad, title_h + 6, w - 2 * pad, 160, field_bg);
    frame(out, pad, title_h + 6, w - 2 * pad, 160, slot_edge);
    if (data && data->render_doll) {
        auto look = data->hero_look;
        const auto view = data->db ? data->db->item_appearance(item_id_) : std::nullopt;
        const std::uint16_t id = view ? std::uint16_t(view->view_id) : 0;
        if (!removed_ && id) {
            // applyPreviewItem: accessory = bottom, accessory3 = mid, accessory2 = top.
            if (location_ & (eqp_head_low | eqp_costume_head_low)) look.head_bottom = id;
            if (location_ & (eqp_head_mid | eqp_costume_head_mid)) look.head_mid = id;
            if (location_ & (eqp_head_top | eqp_costume_head_top)) look.head_top = id;
            if (location_ & eqp_costume_garment) look.robe = id;
        }
        const auto doll = data->render_doll(look, direction_);
        if (doll.image.width) blit(out, doll.image, w / 2 - doll.origin_x, title_h + 6 + 140 - doll.origin_y);
    }
    const int by = title_h + 6 + 166;
    panel.button(ctx.text, pad, by, 40, 24, "<", left);
    panel.button(ctx.text, w - pad - 40, by, 40, 24, ">", right);
    panel.button(ctx.text, pad + 46, by, w - 2 * pad - 92, 24, removed_ ? "戴上" : "拿掉", toggle);
}

// --- SkillDescription ------------------------------------------------------------------

void SkillDescriptionWindow::refresh(const WindowContext& ctx, int screen_w, int screen_h) {
    if (!dirty_ && panel.width()) return;
    dirty_ = false;
    const auto* data = ctx.equip_misc;
    const ro::SkillInfo* info = data && data->db ? data->db->skill(skill_) : nullptr;
    std::vector<std::string> lines;
    if (info) {
        // _resolveJobLines: a line starting with a job ID right before a
        // ^RRGGBB code belongs to that job; keep the hero's lineage's first
        // match (findLineageJob over the skill tree pages, newest first).
        std::vector<std::pair<std::string, std::string>> tagged; // job id ("" = every job), text
        std::vector<std::string> ids;
        for (const auto& raw : info->description) {
            std::size_t digits = 0;
            while (digits < raw.size() && std::isdigit(static_cast<unsigned char>(raw[digits]))) ++digits;
            if (digits > 0 && raw.size() > digits && raw[digits] == '^' && hex6(raw, digits + 1)) {
                const auto id = raw.substr(0, digits);
                // review client#38: more digits than an unsigned long holds is
                // not a job ID (std::stoul would throw out_of_range).
                const auto n = digits <= 9 ? std::stoul(id) : 1000ul;
                if (n < 1000 || n >= 4000) {
                    tagged.push_back({id, raw.substr(digits)});
                    if (std::ranges::find(ids, id) == ids.end()) ids.push_back(id);
                    continue;
                }
            }
            tagged.push_back({"", raw});
        }
        std::string kept;
        if (!ids.empty() && data->db) {
            const auto pages = data->db->skill_tree_pages(data->job);
            for (auto it = pages.rbegin(); it != pages.rend() && kept.empty(); ++it) {
                const auto id = std::to_string((*it)->job);
                if (std::ranges::find(ids, id) != ids.end()) kept = id;
            }
        }
        for (auto& [id, text] : tagged) {
            if (id.empty() || id == kept) lines.push_back(std::move(text));
        }
    } else {
        lines.push_back(fallback_names::skill(skill_));
    }
    constexpr int w = 340, text_w = w - 2 * pad, line_h = 17;
    int count = 0;
    Panel measure;
    for (const auto& line : lines) count += draw_coloured(measure, ctx.text, 0, 0, text_w, line, white, false);
    const int h = title_h + 8 + count * line_h + 8;
    panel.begin(ctx.text, w, h, info ? info->name : "技能說明", "");
    int y = title_h + 6;
    for (const auto& line : lines) y += line_h * draw_coloured(panel, ctx.text, pad, y, text_w, line, white);
    // SkillDescription.setSkill: at the mouse + 10, kept on screen.
    panel.place.x = std::min(at_x_ + 10, float(std::max(0, screen_w - w)));
    panel.place.y = std::min(at_y_ + 10, float(std::max(0, screen_h - h)));
}

// --- ChatBoxSettings ----------------------------------------------------------------------

void ChatSettingsWindow::refresh(const TextRenderer& text, const ChatTabs& tabs) {
    if (drawn_ == tabs.version() && panel.width()) return;
    drawn_ = tabs.version();
    constexpr int columns = 3, bw = 110, bh = 24;
    const int rows = (chat_filter::count + columns - 1) / columns;
    const int w = 2 * pad + columns * (bw + 4) - 4;
    const int h = title_h + 8 + rows * (bh + 4) + 36;
    // ChatBoxSettings.html: "<tab name> message log settings".
    panel.begin(text, w, h, tabs.current().name + " 訊息設定", "");
    for (int f = 0; f < chat_filter::count; ++f) {
        const int x = pad + (f % columns) * (bw + 4), y = title_h + 8 + (f / columns) * (bh + 4);
        const bool on = tabs.current().filters.contains(f);
        panel.button(text, x, y, bw, bh, std::string(on ? "● " : "○ ") + std::string(chat_filter::name(f)), filter, f);
    }
    const int y = h - 30;
    panel.button(text, pad, y, 110, 24, std::string(tabs.all_on() ? "[v] " : "[ ] ") + "全部開啟", all_on);
    panel.button(text, w - pad - 110, y, 110, 24, "刪除這個分頁", remove_tab, 0, tabs.tabs().size() > 1);
}

void ChatSettingsWindow::on_hot(const Hot& hot, ChatTabs& tabs) {
    if (hot.action == filter) tabs.toggle(hot.arg);
    else if (hot.action == all_on) tabs.toggle_all();
    else if (hot.action == remove_tab) tabs.remove_active();
}

// --- MakeArrowSelection / MakeItemSelection -------------------------------------------------

void MakeSelectionWindow::refresh(const WindowContext& ctx) {
    auto* data = ctx.equip_misc;
    if (!data || data->make.items.empty()) return;
    const auto& list = data->make.items;
    if (std::ranges::find(list, selected_) == list.end()) selected_ = list.front();
    constexpr int w = 280, row_h = 28, shown = 8;
    first_ = std::clamp(first_, 0, std::max(0, int(list.size()) - shown));
    // review client#32: drawn_ was kept but never checked.
    const std::string key = std::to_string(data->make_version) + "/" + std::to_string(selected_) + "/" +
                            std::to_string(first_);
    if (key == drawn_ && panel.width()) return;
    drawn_ = key;
    const int rows = std::min<int>(shown, int(list.size()));
    const int h = title_h + 8 + rows * row_h + 8 + 30 + (int(list.size()) > shown ? 26 : 0);
    // Skill.js onMakingarrowList sets the title "LIST" (msg 658 commented
    // out); Item.js uses msg 425. The words are this client's own.
    const char* title = data->make.kind == MakeList::Kind::arrow ? "選擇要製作的物品（材料）" : "選擇要製作的物品";
    panel.begin(ctx.text, w, h, title, "");
    auto& out = panel.canvas();
    int y = title_h + 8;
    for (int i = first_; i < first_ + rows; ++i) {
        const auto id = list[std::size_t(i)];
        const bool on = id == selected_;
        fill(out, pad, y, w - 2 * pad, row_h - 2, on ? row_on : ro::Rgba{40, 44, 58, 255});
        put_icon(panel, ctx, id, pad + 2, y);
        panel.item(pad, y, w - 2 * pad, row_h - 2, {.item_id = id});
        panel.label(ctx.text, pad + 34, y + 6, ctx.name(id), white, 12);
        panel.area(pad, y, w - 2 * pad, row_h - 2, row, int(id));
        y += row_h;
    }
    if (int(list.size()) > shown) {
        panel.button(ctx.text, pad, y + 2, 60, 22, "上", page, -1, first_ > 0);
        panel.button(ctx.text, pad + 64, y + 2, 60, 22, "下", page, 1, first_ + shown < int(list.size()));
        y += 26;
    }
    panel.button(ctx.text, w - pad - 140, y + 6, 66, 24, "確定", ok);
    panel.button(ctx.text, w - pad - 70, y + 6, 70, 24, "取消", cancel);
}

void MakeSelectionWindow::pick(EquipMiscData& data) {
    // MakeItemSelection.advance (ui-partials): forging goes on to the
    // material step, which answers instead of this list.
    if (data.make.kind == MakeList::Kind::produce && data.produce_step && data.produce_step(selected_)) {
        panel.place.visible = false;
        return;
    }
    data.answer_make(selected_);
}

void MakeSelectionWindow::on_hot(const Hot& hot, int clicks, const WindowContext& ctx) {
    auto* data = ctx.equip_misc;
    if (!data) return;
    switch (hot.action) {
    case row:
        selected_ = std::uint32_t(hot.arg);
        // MakeArrowSelection: a double-click on an item selects it.
        if (clicks >= 2) pick(*data);
        break;
    case ok: pick(*data); break;
    case cancel: data->answer_make(0xffffffffu); break;
    case page: first_ += hot.arg * 8; break;
    default: break;
    }
}

// --- MakeReadBook -------------------------------------------------------------------------------

bool BookWindow::has_book(const ro::Vfs& files, std::uint32_t item_id) {
    static std::map<std::uint32_t, bool> known;
    const auto found = known.find(item_id);
    if (found != known.end()) return found->second;
    return known[item_id] = files.read(book_path(item_id)).has_value();
}

bool BookWindow::open(const ro::Vfs& files, std::uint32_t item_id, const std::string& title) {
    const auto bytes = files.read(book_path(item_id));
    if (!bytes) return false;
    if (item_ && item_ != item_id) bookmarks_[item_] = page_;
    const std::string text = from_big5({reinterpret_cast<const char*>(bytes->data()), bytes->size()});
    // MakeReadBook.startBook: "%RRGGBB" first (the page colour), then the text.
    std::size_t start = 0;
    paper_ = {250, 240, 230, 255};
    if (text.size() >= 7 && text[0] == '%' && hex6(text, 1)) {
        paper_ = parse_rgb(text, 1);
        start = 7;
    }
    raw_lines_.clear();
    std::size_t at = start;
    while (at <= text.size()) {
        const auto end = text.find('\n', at);
        auto line = text.substr(at, end == std::string::npos ? std::string::npos : end - at);
        if (!line.empty() && line.back() == '\r') line.pop_back();
        raw_lines_.push_back(std::move(line));
        if (end == std::string::npos) break;
        at = end + 1;
    }
    while (!raw_lines_.empty() && raw_lines_.front().empty()) raw_lines_.erase(raw_lines_.begin());
    item_ = item_id;
    title_ = title;
    pages_.clear();
    // validNewBookOpen: the same book opens where it was left.
    page_ = bookmarks_.contains(item_id) ? bookmarks_[item_id] : 0;
    dirty_ = true;
    panel.place.visible = true;
    return true;
}

void BookWindow::on_hot(const Hot& hot) {
    if (hot.action == prev && page_ > 0) --page_;
    if (hot.action == next && page_ + 1 < int(pages_.size())) ++page_;
    if (hot.action == bookmark) bookmarks_[item_] = page_;
    dirty_ = true;
}

void BookWindow::refresh(const TextRenderer& text) {
    constexpr int w = 380, h = 440, text_w = w - 4 * pad, line_h = 18;
    const int body_top = title_h + 10, body_h = h - body_top - 44;
    const int lines_per_page = body_h / line_h;
    if (pages_.empty()) {
        // Pages by what fits (roBrowserLegacy cuts every 15 source lines or
        // 460 characters; this window is a different size).
        Panel measure;
        std::vector<std::string> page;
        int used = 0;
        for (const auto& line : raw_lines_) {
            const int n = line.empty() ? 1 : draw_coloured(measure, text, 0, 0, text_w, line, paper_, false);
            if (used + n > lines_per_page && !page.empty()) {
                pages_.push_back(std::move(page));
                page.clear();
                used = 0;
            }
            page.push_back(line);
            used += n;
        }
        if (!page.empty()) pages_.push_back(std::move(page));
        if (pages_.empty()) pages_.emplace_back();
        page_ = std::clamp(page_, 0, int(pages_.size()) - 1);
    }
    if (!dirty_ && panel.width()) return;
    dirty_ = false;
    panel.begin(text, w, h, title_, "");
    auto& out = panel.canvas();
    // The labels have a dark outline (text.hpp), so the page is dark and the
    // book's "%RRGGBB" page colour (MakeReadBook.js: the background there)
    // becomes the text colour and the page edge here.
    fill(out, pad, body_top - 2, w - 2 * pad, body_h + 4, ro::Rgba{44, 40, 36, 255});
    frame(out, pad, body_top - 2, w - 2 * pad, body_h + 4, paper_);
    int y = body_top;
    for (const auto& line : pages_[std::size_t(page_)]) {
        y += line_h * (line.empty() ? 1 : draw_coloured(panel, text, 2 * pad, y, text_w, line, paper_, true, 13, line_h));
    }
    const int by = h - 34;
    panel.button(text, pad, by, 70, 26, "上一頁", prev, 0, page_ > 0);
    panel.button(text, w - pad - 70, by, 70, 26, "下一頁", next, 0, page_ + 1 < int(pages_.size()));
    panel.button(text, w / 2 - 50, by, 100, 26, "夾書籤", bookmark);
    panel.label_right(text, w / 2 - 56, by + 6,
                      std::to_string(page_ + 1) + " / " + std::to_string(pages_.size()), dim, 12);
}
