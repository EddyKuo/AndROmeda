#include "windows/partials_ui.hpp"
#include "windows/social_data.hpp"

#include "windows/misc_windows.hpp"
#include "windows/item_source.hpp"
#include "windows/item_tooltip.hpp" // strip_links, option_lines

#include <algorithm>
#include <ctime>

using namespace ui;

namespace {

constexpr const char* interface_path = "data/texture/유저인터페이스/";

// An empty canvas of this size (transparent) for drawing off to the side.
void blank(Panel& p, int w, int h) {
    auto& c = p.canvas();
    ui::canvas(c, std::max(1, w), std::max(1, h), ro::Rgba{0, 0, 0, 0}); // dpi-scale
}

// Copies rows [from, from + h) of src to (x, y) of dst.
void blit_rows(ro::TextureImage& dst, const ro::TextureImage& src, int x, int y, int from, int h) {
    // dpi-scale: blit_part also copies the sharper copy.
    ui::blit_part(dst, src, x, y + std::max(0, -from), 0, std::max(from, 0), int(src.width), h - std::max(0, -from));
}

std::vector<std::string> split_lines(const std::string& text) {
    std::vector<std::string> out;
    std::size_t at = 0;
    while (at <= text.size()) {
        const auto end = text.find('\n', at);
        out.push_back(text.substr(at, end == std::string::npos ? std::string::npos : end - at));
        if (end == std::string::npos) break;
        at = end + 1;
    }
    return out;
}

std::size_t utf8_count(const std::string& s) {
    std::size_t n = 0;
    for (const char c : s) n += (static_cast<unsigned char>(c) & 0xc0) != 0x80;
    return n;
}

void pop_utf8(std::string& s) {
    while (!s.empty()) {
        const bool lead = (static_cast<unsigned char>(s.back()) & 0xc0) != 0x80;
        s.pop_back();
        if (lead) break;
    }
}

} // namespace

// --- ItemInfo ---------------------------------------------------------------------------------

bool ItemInfoWindow::toggle(const ro::protocol::InventoryItem& item, bool in_bag) {
    // Own choice: a second one of the same kind is another item (other cards, refine), so it opens instead of closing.
    if (shows(item, in_bag)) {
        panel.place.visible = false;
        return false;
    }
    show(item, in_bag);
    return true;
}

void ItemInfoWindow::show(const ro::protocol::InventoryItem& item, bool in_bag) {
    item_ = item;
    in_bag_ = in_bag;
    first_line_ = 0;
    dirty_ = true;
    panel.place.visible = true;
}

const ro::TextureImage* ItemInfoWindow::picture(const WindowContext& ctx, const std::string& resource) {
    if (resource.empty() || !ctx.read_file) return nullptr;
    auto found = pictures_.find(resource);
    if (found == pictures_.end()) {
        ro::TextureImage image;
        // ItemInfo.setItem: DB.INTERFACE_PATH + 'collection/' + resource + '.bmp'.
        if (const auto bytes = ctx.read_file(std::string(interface_path) + "collection/" + resource + ".bmp")) {
            try {
                image = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
            } catch (const std::exception&) {
            }
        }
        found = pictures_.emplace(resource, std::move(image)).first;
    }
    return found->second.width ? &found->second : nullptr;
}

void ItemInfoWindow::refresh(const WindowContext& ctx, const PartialsDb& db) {
    if (ctx.social && ctx.social->names_version != names_seen_) names_seen_ = ctx.social->names_version, dirty_ = true;
    // A bag item that changes while the window is open: a card put in, refined, identified.
    if (const auto* now = in_bag_ && item_.index ? ctx.item_at(item_.index) : nullptr;
        now && now->item_id == item_.item_id &&
        (now->cards != item_.cards || now->refine != item_.refine || now->identified != item_.identified)) {
        item_ = *now;
        dirty_ = true;
    }
    if (!dirty_ && panel.width()) return;
    dirty_ = false;
    using namespace ro::protocol;
    const auto* info = db.item(item_.item_id);
    const bool known = item_.identified;
    std::string name = info ? (known ? info->name : info->unid_name) : std::string{};
    if (name.empty()) name = ctx.name(item_.item_id);
    // DB.getItemName: "+refine name [slots]" for identified equipment.
    const bool equip = item_.type == it_weapon || item_.type == it_armor || item_.type == it_shadowgear;
    if (known && item_.refine) name = "+" + std::to_string(item_.refine) + " " + name;
    // social: no slots for forged / made / pet items (ItemDatabase.js showslots = false).
    const bool made = item_.cards[0] == 0x00ff || item_.cards[0] == 0x00fe || item_.cards[0] == 0xff00;
    if (known && info && info->slots && equip && !made) name += " [" + std::to_string(info->slots) + "]";
    // social: a forged weapon (card1 0x00ff), ItemDatabase.js getItemName:
    // "<very> <maker><element> name", very by card2 (>= 3840 msg 461,
    // >= 2560 460, >= 1024 459), element card2 % 10 (1 ice 452, 2 earth 454,
    // 3 fire 451, 4 wind 453, else 450), the maker's char ID
    // (card4 << 16) + card3 resolved with CZ_REQNAME_BYGID2.
    if (known && item_.cards[0] == 0x00ff && ctx.social) {
        const auto strength = item_.cards[1];
        const std::size_t very_id = strength >= 3840 ? 461 : strength >= 2560 ? 460 : strength >= 1024 ? 459 : 0;
        static constexpr std::size_t elements[]{450, 452, 454, 451, 453};
        const auto element = std::size_t(strength % 10);
        const std::size_t elem_id = element < 5 ? elements[element] : 450;
        const std::uint32_t maker = std::uint32_t(item_.cards[3]) << 16 | item_.cards[2];
        std::string owner = ctx.social->char_name(maker);
        if (owner.empty()) owner = "不明";
        name = (very_id ? ctx.social->msg(very_id, "") : std::string{}) + " " + owner + ctx.social->msg(elem_id, "") + " " + name;
    }
    std::string description = info ? (known ? info->description : info->unid_description) : std::string{};
    // item tooltip: <NAVI>/<URL> link markup shown as its label (item_tooltip.hpp).
    description = item_tooltip::strip_links(description);
    if (description.empty()) description = "（沒有說明）";
    // The cards and enchants with what they do, above the item's own text: a
    // long description would push them out of sight below it.
    if (known && equip) {
        std::string sockets;
        for (const auto& socket : item_tooltip::sockets(item_.cards, info ? info->slots : 0, ctx.item_name,
                                                        [&](std::uint32_t id) {
                                                            const auto* card = db.item(id);
                                                            return card ? card->description : std::string{};
                                                        })) {
            sockets += "^ffd070" + item_tooltip::socket_title(socket) + "^000000\n";
            for (const auto& effect : socket.effects) sockets += effect + "\n";
            sockets += "\n";
        }
        // Its random options after the cards, as in the hover box.
        const auto options = item_tooltip::option_lines(item_tooltip::source_of(item_).options, [&](int id) { return db.option(id); });
        if (!options.empty()) {
            sockets += "^ffd070" + std::string(item_tooltip::options_title) + "^000000\n";
            for (const auto& option : options) sockets += option + "\n";
            sockets += "\n";
        }
        description = sockets + description;
    }
    // HireExpireDate: msg 1255 ("%s" the end time) above the description.
    if (item_.expire_time > 0) {
        const std::time_t t = std::time_t(item_.expire_time);
        char when[64]{};
        if (const auto* tm = std::localtime(&t)) std::strftime(when, sizeof when, "%Y-%m-%d %H:%M", tm);
        description = "^ff0000使用期限：" + std::string(when) + "^000000\n" + description;
    }

    // The description, drawn off to the side then cut to the visible rows.
    // review client#38: drawn once per text (and interface scale); scrolling
    // only cuts other rows out of it.
    constexpr int w = 280, desc_x = 100, desc_w = 170, line_h = 17;
    auto& scratch = desc_;
    if (description != desc_text_ || !scratch.width()) {
        blank(scratch, desc_w, 4000);
        int rows = 0;
        for (const auto& line : split_lines(description)) {
            rows += draw_coloured(scratch, ctx.text, 0, rows * line_h, desc_w - 8, line, ro::Rgba{230, 232, 240, 255}, true,
                                  12, line_h);
            if (rows * line_h > 3900) break;
        }
        desc_text_ = description;
        desc_rows_ = rows;
    }
    const int rows = desc_rows_;
    const int content_h = rows * line_h;
    // resize(): container 140..448 px, description = container - 45.
    const int container = std::clamp(content_h + 45, 140, 448);
    const int desc_h = container - 45;
    const int max_first = std::max(0, (content_h - desc_h + line_h - 1) / line_h);
    first_line_ = std::min(first_line_, max_first);

    // Card slots (setItem: weapons, armour, shadow gear; not forged / made /
    // pet items: card1 0x00ff / 0x00fe / 0xff00, card4 1; not unidentified).
    const bool hide_slots = item_.cards[0] == 0x00ff || item_.cards[0] == 0x00fe || item_.cards[0] == 0xff00 ||
                            item_.cards[3] == 1;
    const bool card_row = equip && known && !hide_slots;
    int card_lines = 0;
    if (card_row) {
        for (const auto card : item_.cards) card_lines += card ? 1 : 0;
    }
    const int cards_h = card_row ? 8 + 30 + card_lines * 16 + 6 : 0;
    const int h = title_h + container - 8 + cards_h;

    auto& out = panel.begin(ctx.text, w, h, name, "");
    // Picture (75 x 100 at 10, 11 below the title).
    const int top = title_h + 4;
    fill(out, 10, top, 80, 104, field_bg);
    frame(out, 10, top, 80, 104, slot_edge);
    const std::string resource = info ? (known ? info->resource : info->unid_resource) : std::string{};
    if (const auto* pic = picture(ctx, resource)) {
        blit(out, *pic, 10 + (80 - int(pic->width)) / 2, top + (104 - int(pic->height)) / 2);
    } else if (const auto* icon = ctx.item_icon ? ctx.item_icon(item_.item_id) : nullptr) {
        blit(out, *icon, 10 + (80 - int(icon->width)) / 2, top + (104 - int(icon->height)) / 2);
    }
    // ui-polish: preview (headgear / garment) and read (books) under the picture.
    if (can_preview && can_preview(item_)) panel.button(ctx.text, 10, top + 108, 38, 18, "預覽", preview);
    if (has_book && has_book(item_)) panel.button(ctx.text, 52, top + 108, 38, 18, "閱讀", read);
    // Description.
    fill(out, desc_x - 4, top, desc_w + 6, desc_h, ro::Rgba{26, 29, 40, 255});
    blit_rows(out, scratch.canvas(), desc_x, top + 2, first_line_ * line_h, desc_h - 4);
    if (max_first > 0) {
        // Scroll marks (the wheel also scrolls).
        panel.button(ctx.text, w - 18, top, 14, 14, "^", scroll_up, 0, first_line_ > 0);
        panel.button(ctx.text, w - 18, top + desc_h - 14, 14, 14, "v", scroll_down, 0, first_line_ < max_first);
    }
    // Cards.
    if (card_row) {
        int y = title_h + container - 8 + 4;
        fill(out, pad, y, w - 2 * pad, cards_h - 8, ro::Rgba{26, 29, 40, 255});
        frame(out, pad, y, w - 2 * pad, cards_h - 8, slot_edge);
        const int slots = info ? info->slots : 0;
        for (int i = 0; i < 4; ++i) {
            const int x = pad + 6 + i * 32;
            const auto card = item_.cards[std::size_t(i)];
            // addCard: the card's icon, an empty slot below slotCount, else a disabled slot.
            fill(out, x, y + 4, 26, 26, card ? slot_bg : i < slots ? ro::Rgba{70, 78, 98, 255} : ro::Rgba{30, 30, 34, 255});
            frame(out, x, y + 4, 26, 26, i < slots || card ? slot_edge : ro::Rgba{50, 50, 56, 255});
            if (card) {
                if (const auto* icon = ctx.item_icon ? ctx.item_icon(card) : nullptr) blit(out, *icon, x + 1, y + 5);
                panel.area(x, y + 4, 26, 26, ItemInfoWindow::card, int(card));
                panel.item(x, y + 4, 26, 26, {.item_id = card});
            } else if (i >= slots) {
                fill(out, x + 6, y + 16, 14, 2, ro::Rgba{70, 70, 76, 255});
            }
        }
        panel.label(ctx.text, pad + 6 + 4 * 32 + 4, y + 9, std::to_string(slots) + " 個插槽", dim, 12);
        int ly = y + 34;
        for (const auto card : item_.cards) {
            if (!card) continue;
            panel.label(ctx.text, pad + 8, ly, ctx.name(card), gold, 12);
            panel.area(pad + 4, ly, w - 2 * pad - 8, 16, ItemInfoWindow::card, int(card));
            ly += 16;
        }
    }
}

void ItemInfoWindow::on_hot(const Hot& hot) {
    switch (hot.action) {
    case card: {
        // ItemInfo.js addCard: { ITID, IsIdentified: true, type: 6 } (a card).
        ro::protocol::InventoryItem shown;
        shown.item_id = std::uint32_t(hot.arg);
        shown.type = ro::protocol::it_card;
        shown.identified = true;
        show(shown);
        break;
    }
    case scroll_up: scroll(-3); break;
    case scroll_down: scroll(3); break;
    case preview: request_ = Request::preview; break; // ui-polish
    case read: request_ = Request::read; break;       // ui-polish
    default: break;
    }
}

// --- WhisperBox -----------------------------------------------------------------------------

void WhisperBox::add(std::string text, ro::Rgba color) {
    lines.emplace_back(std::move(text), color);
    while (lines.size() > 100) lines.pop_front(); // addText keeps 100 children
    scroll = 0;
    ++version;
}

void WhisperBox::refresh(const TextRenderer& text) {
    if (drawn == version && panel.width()) return;
    drawn = version;
    constexpr int w = 280, h = 156, line_h = 15, input_h = 20;
    // WhisperBox.js: title "With <name>" (" (Friend)" for friends).
    auto& out = panel.begin(text, w, h, "與 " + with + " 的悄悄話", "");
    const int body_top = title_h + 2, body_bottom = h - input_h - 8;
    fill(out, 2, body_top, w - 4, body_bottom - body_top, ro::Rgba{16, 18, 26, 200});
    // Wrapped lines, newest at the bottom.
    std::vector<std::pair<std::string, ro::Rgba>> wrapped;
    for (const auto& [line, color] : lines) {
        for (auto& piece : Panel::wrap(text, line, w - 14, 12)) wrapped.emplace_back(std::move(piece), color);
    }
    const int visible = (body_bottom - body_top - 4) / line_h;
    scroll = std::clamp(scroll, 0, std::max(0, int(wrapped.size()) - visible));
    const int last = int(wrapped.size()) - scroll;
    const int first = std::max(0, last - visible);
    int y = body_top + 2;
    for (int i = first; i < last; ++i) {
        panel.label(text, 6, y, wrapped[std::size_t(i)].first, wrapped[std::size_t(i)].second, 12);
        y += line_h;
    }
    panel.field(text, 4, h - input_h - 4, w - 8, typed, focused, input);
}

// --- PrivateAirship ---------------------------------------------------------------------------

void AirshipWindow::refresh(const WindowContext& ctx, const std::vector<std::uint32_t>& items) {
    if (drawn_ && panel.width()) return;
    drawn_ = true;
    // Rows 26 px apart from y = 26; rows past two grow the window (buildItems).
    std::vector<std::pair<std::uint32_t, std::string>> rows;
    for (const auto id : items) {
        auto name = ctx.item_name ? ctx.item_name(id) : std::string{};
        if (!name.empty()) rows.emplace_back(id, std::move(name)); // unknown items are left out
    }
    const int extra = std::max(0, int(rows.size()) - 2) * 26;
    const int w = 208 + 40, h = 110 + extra + 10;
    panel.begin(ctx.text, w, h, "付款", "");
    int y = title_h + 6;
    for (const auto& [id, name] : rows) {
        // msg 3329 "Use %s".
        panel.button(ctx.text, 8, y, w - 16, 20, "使用 " + name, pay, int(id), enabled);
        y += 26;
    }
    if (rows.empty()) {
        panel.label(ctx.text, 8, y, "沒有可用的付款道具", warn, 12);
        y += 26;
    }
    panel.label(ctx.text, 8, y + 2, "目的地：" + target, dim, 12);
    if (!notice.empty()) {
        for (const auto& line : Panel::wrap(ctx.text, notice, w - 16, 12)) {
            y += 16;
            panel.label(ctx.text, 8, y + 2, line, warn, 12);
        }
    }
}

// --- WinPrompt / WinPopup ---------------------------------------------------------------------

void PromptWindow::ask(std::string text, std::function<void()> on_yes, bool two_buttons) {
    text_ = std::move(text);
    on_yes_ = std::move(on_yes);
    two_ = two_buttons;
    drawn_ = false;
    panel.place.visible = true;
}

void PromptWindow::refresh(const TextRenderer& text, int screen_w, int screen_h) {
    if (drawn_ && panel.width()) return;
    const bool first = !drawn_;
    drawn_ = true;
    constexpr int w = 280;
    const auto lines = Panel::wrap(text, text_, w - 2 * pad - 8, 13);
    const int h = title_h + 12 + int(lines.size()) * 18 + 44;
    panel.begin(text, w, h, two_ ? "確認" : "訊息", "");
    int y = title_h + 10;
    for (const auto& line : lines) {
        panel.label(text, pad + 4, y, line, white);
        y += 18;
    }
    if (two_) {
        panel.button(text, w - pad - 132, h - 34, 62, 24, "確定", yes);
        panel.button(text, w - pad - 64, h - 34, 62, 24, "取消", no);
    } else {
        panel.button(text, w - pad - 64, h - 34, 62, 24, "確定", yes);
    }
    if (first) {
        // UIManager _popupPosition / WinPopup.init.
        panel.place.x = float(std::max(0, (screen_w - w) / 2));
        panel.place.y = float(std::max(0, int((screen_h - 120) / 1.5 - 120)));
    }
}

void PromptWindow::answer(bool yes) {
    panel.place.visible = false;
    auto callback = std::exchange(on_yes_, {});
    if (yes && callback) callback();
}

// --- MakeItemSelection: materials -------------------------------------------------------------

void ForgeWindow::open(std::uint32_t item_id) {
    item = item_id;
    materials.clear();
    drawn_ = false;
    panel.place.visible = true;
}

bool ForgeWindow::add(const ro::protocol::InventoryItem& bag_item) {
    constexpr std::uint32_t star_crumb = 1000;
    const auto id = bag_item.item_id;
    const bool single = id >= 994 && id <= 997; // flame heart, mystic frozen, rough wind, great nature
    if (materials.size() >= 3 || (id != star_crumb && !single)) return false;
    if (single && std::ranges::any_of(materials, [](std::uint32_t m) { return m >= 994 && m <= 997; })) return false;
    // Inventory.removeItem(index, 1) there: no more than the bag holds.
    const auto used = std::size_t(std::ranges::count(materials, id));
    if (used >= bag_item.amount) return false;
    materials.push_back(id);
    drawn_ = false;
    return true;
}

void ForgeWindow::refresh(const WindowContext& ctx, const PartialsDb& db) {
    if (drawn_ && panel.width()) return;
    drawn_ = true;
    constexpr int w = 300;
    const std::string name = ctx.name(item);
    std::vector<std::string> notes;
    if (const auto* list = db.process(item)) notes = split_lines(*list);
    const int h = title_h + 10 + 18 + int(notes.size()) * 17 + 14 + 40 + 20 + 40;
    // advance(): title "<name> msg 426", text "<name> - msg 427" and the list.
    panel.begin(ctx.text, w, h, name + " 製作", "");
    int y = title_h + 8;
    panel.label(ctx.text, pad, y, name + " - 所需材料", gold, 13);
    y += 20;
    for (const auto& line : notes) {
        panel.label(ctx.text, pad + 8, y, line, white, 12);
        y += 17;
    }
    y += 8;
    panel.label(ctx.text, pad, y, "附加材料（在背包雙擊星星角或屬性石，最多 3 個）", dim, 12);
    y += 18;
    for (int i = 0; i < 3; ++i) {
        const int x = pad + i * 40;
        fill(panel.canvas(), x, y, 34, 34, slot_bg);
        frame(panel.canvas(), x, y, 34, 34, slot_edge);
        if (i < int(materials.size())) {
            const auto id = materials[std::size_t(i)];
            if (const auto* icon = ctx.item_icon ? ctx.item_icon(id) : nullptr) blit(panel.canvas(), *icon, x + 5, y + 5);
            panel.item(x, y, 34, 34, {.item_id = id});
            panel.area(x, y, 34, 34, remove, i);
        }
    }
    std::string summary;
    const auto stars = std::ranges::count(materials, 1000u);
    if (stars) summary += "星星角 x" + std::to_string(stars);
    for (const auto m : materials) {
        if (m >= 994 && m <= 997) summary += (summary.empty() ? "" : "、") + ctx.name(m);
    }
    panel.label(ctx.text, pad + 128, y + 10, summary.empty() ? "（不加）" : summary, white, 12);
    panel.button(ctx.text, w - pad - 140, h - 34, 66, 24, "確定", ok);
    panel.button(ctx.text, w - pad - 70, h - 34, 70, 24, "取消", cancel);
}

// --- typing helpers used by PartialsWindows -----------------------------------------------------

namespace partials_text {
std::size_t count(const std::string& s) { return utf8_count(s); }
void pop(std::string& s) { pop_utf8(s); }
} // namespace partials_text
