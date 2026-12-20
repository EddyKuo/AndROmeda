#include "windows/equip_window.hpp"

#include "ro/protocol.hpp"

#include <algorithm>
#include <cctype>

using namespace ui;

namespace {

namespace eq = ro::protocol::equip;

// rathena equip_pos bits (common/mmo.hpp) beyond protocol.hpp's: shadow gear.
constexpr std::uint32_t shadow_armor = 0x10000, shadow_weapon = 0x20000, shadow_shield = 0x40000,
                        shadow_shoes = 0x80000, shadow_acc_r = 0x100000, shadow_acc_l = 0x200000;

struct Slot {
    std::uint32_t mask;
    const char* label;
};
// The original window's two pages (roBrowserLegacy EquipmentV4.html #general /
// #costume): five rows a side, the character between them. Left: head top,
// head low, weapon, garment, accessory 1 (EQP_ACC_R 0x8); right: head mid,
// armour, shield, shoes, accessory 2 (EQP_ACC_L 0x80). The labels are ours.
constexpr int side_rows = 5;
constexpr Slot left_slots[2][side_rows]{
    {{eq::head_top, "頭上"}, {eq::head_low, "頭下"}, {eq::hand_r, "武器"}, {eq::garment, "披肩"}, {eq::acc_r, "飾品"}},
    {{eq::costume_head_top, "造型 頭上"}, {eq::costume_head_low, "造型 頭下"}, {shadow_weapon, "影子 武器"},
     {eq::costume_garment, "造型 披肩"}, {shadow_acc_r, "影子 飾品"}},
};
constexpr Slot right_slots[2][side_rows]{
    {{eq::head_mid, "頭中"}, {eq::armor, "鎧甲"}, {eq::hand_l, "盾牌"}, {eq::shoes, "鞋子"}, {eq::acc_l, "飾品"}},
    {{eq::costume_head_mid, "造型 頭中"}, {shadow_armor, "影子 鎧甲"}, {shadow_shield, "影子 盾牌"},
     {shadow_shoes, "影子 鞋子"}, {shadow_acc_l, "影子 飾品"}},
};
constexpr const char* tab_names[2]{"一般裝備", "特殊裝備"};
constexpr int icon = 24;
constexpr int col_w = 150, doll_w = 124, row_h = 40;
constexpr int window_w = 2 * pad + 2 * col_w + doll_w;
constexpr int tab_h = 22, tabs_top = title_h + 4, rows_top = tabs_top + tab_h + 6;
constexpr int ammo_h = 34; // under the character, general page
constexpr int window_h = rows_top + side_rows * row_h + pad;
constexpr int doll_x = pad + col_w, tab_w = 80;
// entity-fx: the off button, left of the Alt+Q hint (and the close box).
constexpr int off_w = 40, off_h = title_h - 6, off_x = window_w - pad - 72 - off_w, off_y = 3;

// The cell of a slot: x, y, w, h (window pixels); side 0 left, 1 right.
std::array<int, 4> cell(int side, int row) {
    return {side == 0 ? pad : pad + col_w + doll_w, rows_top + row * row_h, col_w, row_h};
}
std::array<int, 4> ammo_cell() { return {doll_x + 4, rows_top + side_rows * row_h - ammo_h, doll_w - 8, ammo_h - 2}; }

// Splits a UTF-8 name into at most two lines of `width` pixels; the second
// ends in "…" when it still does not fit.
std::vector<std::string> wrap(const TextRenderer& text, const std::string& name, int size, int width) {
    std::vector<std::string> chars;
    for (std::size_t i = 0; i < name.size();) {
        const auto c = static_cast<unsigned char>(name[i]);
        const std::size_t n = c < 0x80 ? 1 : c < 0xE0 ? 2 : c < 0xF0 ? 3 : 4;
        chars.push_back(name.substr(i, n));
        i += n;
    }
    const auto fits = [&](const std::string& s) { return int(text.render(s, size, white).image.width) <= width; };
    std::vector<std::string> lines(1);
    for (std::size_t i = 0; i < chars.size(); ++i) {
        if (fits(lines.back() + chars[i])) {
            lines.back() += chars[i];
            continue;
        }
        if (lines.size() == 2) {
            while (!lines.back().empty() && !fits(lines.back() + "…")) {
                auto& last = lines.back();
                std::size_t cut = last.size() - 1;
                while (cut > 0 && (static_cast<unsigned char>(last[cut]) & 0xC0) == 0x80) --cut;
                last.erase(cut);
            }
            lines.back() += "…";
            return lines;
        }
        lines.emplace_back(chars[i]);
    }
    return lines;
}

} // namespace

void EquipWindow::set_entries(const std::vector<InventoryWindow::Entry>& entries) {
    worn_.clear();
    for (const auto& entry : entries) {
        if (entry.item.wear_state) worn_.push_back(entry);
    }
    dirty_ = true;
}

void EquipWindow::set_doll(ro::RasterImage doll) {
    doll_ = std::move(doll);
    dirty_ = true;
}

void EquipWindow::set_tab(int tab) {
    tab = std::clamp(tab, 0, 1);
    if (tab == tab_) return;
    tab_ = tab;
    dirty_ = true;
}

std::optional<int> EquipWindow::tab_at(float mx, float my) const {
    if (!contains(mx, my)) return std::nullopt;
    const int lx = int(mx - place.x), ly = int(my - place.y);
    if (ly < tabs_top || ly >= tabs_top + tab_h || lx < pad || lx >= pad + 2 * tab_w) return std::nullopt;
    return (lx - pad) / tab_w;
}

int EquipWindow::width() const { return window_w; }
int EquipWindow::height() const { return window_h; }

bool EquipWindow::contains(float mx, float my) const {
    return place.visible && mx >= place.x && my >= place.y && mx < place.x + window_w && my < place.y + window_h;
}

bool EquipWindow::on_title(float mx, float my) const { return contains(mx, my) && my < place.y + title_h; }

const InventoryWindow::Entry* EquipWindow::worn(std::uint32_t mask) const {
    for (const auto& entry : worn_) {
        if (entry.item.wear_state & mask) return &entry;
    }
    return nullptr;
}

std::optional<std::uint16_t> EquipWindow::item_at(float mx, float my) const {
    if (!contains(mx, my)) return std::nullopt;
    const int lx = int(mx - place.x), ly = int(my - place.y);
    const auto inside = [&](const std::array<int, 4>& c) {
        return lx >= c[0] && ly >= c[1] && lx < c[0] + c[2] && ly < c[1] + c[3];
    };
    for (int row = 0; row < side_rows; ++row) {
        for (int side = 0; side < 2; ++side) {
            if (!inside(cell(side, row))) continue;
            const auto& slot = side == 0 ? left_slots[tab_][row] : right_slots[tab_][row];
            if (const auto* entry = worn(slot.mask)) return entry->item.index;
            return std::nullopt;
        }
    }
    if (tab_ == 0 && inside(ammo_cell())) {
        if (const auto* entry = worn(eq::ammo)) return entry->item.index;
    }
    return std::nullopt;
}

std::optional<std::array<float, 2>> EquipWindow::row_centre(std::uint16_t index) const {
    const auto centre = [&](const std::array<int, 4>& c) {
        return std::array<float, 2>{place.x + float(c[0] + c[2] / 2), place.y + float(c[1] + c[3] / 2)};
    };
    for (int row = 0; row < side_rows; ++row) {
        for (int side = 0; side < 2; ++side) {
            const auto& slot = side == 0 ? left_slots[tab_][row] : right_slots[tab_][row];
            if (const auto* entry = worn(slot.mask); entry && entry->item.index == index) return centre(cell(side, row));
        }
    }
    if (const auto* entry = worn(eq::ammo); tab_ == 0 && entry && entry->item.index == index) return centre(ammo_cell());
    return std::nullopt;
}

void EquipWindow::set_off_button(bool shown) {
    if (shown == off_button_) return;
    off_button_ = shown;
    dirty_ = true;
}

bool EquipWindow::on_off_button(float mx, float my) const {
    return off_button_ && contains(mx, my) && mx >= place.x + off_x && mx < place.x + off_x + off_w &&
           my >= place.y + off_y && my < place.y + off_y + off_h;
}

std::optional<std::array<float, 2>> EquipWindow::off_button_centre() const {
    if (!off_button_ || !place.visible) return std::nullopt;
    return std::array<float, 2>{place.x + off_x + off_w / 2.f, place.y + off_y + off_h / 2.f};
}

const ro::RasterImage& EquipWindow::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    image_ = window(text, window_w, window_h, "裝備", "Alt+Q");
    auto& out = image_.image;
    if (off_button_) { // entity-fx
        fill(out, off_x, off_y, off_w, off_h, button);
        frame(out, off_x, off_y, off_w, off_h, border);
        text_at(out, text.render("卸下", 12, white), off_x + off_w / 2, off_y + off_h - 4);
    }
    for (int i = 0; i < 2; ++i) {
        const int x = pad + i * tab_w;
        fill(out, x, tabs_top, tab_w - 2, tab_h, i == tab_ ? button : slot_bg);
        text_at(out, text.render(tab_names[i], 12, i == tab_ ? white : dim), x + tab_w / 2 - 1, tabs_top + 16);
    }
    // The character in the middle: the hero as drawn in the world (costumes
    // over gear), standing, facing the viewer.
    const int doll_bottom = rows_top + side_rows * row_h - (tab_ == 0 ? ammo_h + 4 : 4);
    fill(out, doll_x + 4, rows_top, doll_w - 8, doll_bottom - rows_top, ro::Rgba{18, 20, 28, 255});
    frame(out, doll_x + 4, rows_top, doll_w - 8, doll_bottom - rows_top, slot_edge);
    if (doll_.image.width) {
        // Drawn into the frame only: a wide costume (a doll, wings) is cut at
        // its edges instead of covering the slots beside it.
        const int bw = doll_w - 10, bh = doll_bottom - rows_top - 2;
        ro::TextureImage box{unsigned(bw), unsigned(bh), std::vector<ro::Rgba>(std::size_t(bw) * bh, ro::Rgba{0, 0, 0, 0}), {}};
        blit(box, doll_.image, bw / 2 - doll_.origin_x, bh - 14 - doll_.origin_y);
        blit(out, box, doll_x + 5, rows_top + 1);
    }
    const auto draw_slot = [&](const std::array<int, 4>& c, const Slot& slot, bool right) {
        fill(out, c[0] + 1, c[1] + 1, c[2] - 2, c[3] - 2, slot_bg);
        const int ix = right ? c[0] + c[2] - 4 - icon : c[0] + 4, iy = c[1] + (c[3] - icon) / 2;
        const auto* entry = worn(slot.mask);
        if (!entry) {
            frame(out, ix, iy, icon, icon, slot_edge);
            const auto label = text.render(slot.label, 11, dim);
            if (right) text_right(out, label, ix - 6, c[1] + c[3] / 2 + 5);
            else text_left(out, label, ix + icon + 6, c[1] + c[3] / 2 + 5);
            return;
        }
        if (entry->icon) blit(out, *entry->icon, ix + (icon - int(entry->icon->width)) / 2, iy + (icon - int(entry->icon->height)) / 2);
        else frame(out, ix, iy, icon, icon, slot_edge);
        auto name = (entry->item.refine ? "+" + std::to_string(entry->item.refine) + " " : std::string{}) + entry->name;
        if (slot.mask == eq::ammo && entry->item.amount > 1) name += " x" + std::to_string(entry->item.amount);
        const auto lines = wrap(text, name, 11, c[2] - icon - 14);
        const int top = c[1] + c[3] / 2 + (lines.size() == 1 ? 5 : -2);
        for (std::size_t i = 0; i < lines.size(); ++i) {
            const auto line = text.render(lines[i], 11, white);
            if (right) text_right(out, line, ix - 6, top + int(i) * 14);
            else text_left(out, line, ix + icon + 6, top + int(i) * 14);
        }
    };
    for (int row = 0; row < side_rows; ++row) {
        draw_slot(cell(0, row), left_slots[tab_][row], false);
        draw_slot(cell(1, row), right_slots[tab_][row], true);
    }
    if (tab_ == 0) draw_slot(ammo_cell(), {eq::ammo, "箭矢"}, false);
    return image_;
}

namespace {
constexpr int prompt_w = 240, prompt_h = title_h + 74;
constexpr int button_w = 80, button_h = 22;
} // namespace

void AmountPrompt::open(std::uint16_t index, int max, std::string title, float at_x, float at_y, int purpose,
                        int start) {
    visible = true;
    ++serial_;
    purpose_ = purpose;
    index_ = index;
    max_ = std::max(1, max);
    title_ = std::move(title);
    input_ = std::to_string(start > 0 ? std::min(start, max_) : max_);
    selected_ = true;
    x = at_x;
    y = at_y;
    dirty_ = true;
}

int AmountPrompt::value() const {
    int v = 0;
    for (const char c : input_) v = std::min(v * 10 + (c - '0'), 1000000);
    return std::clamp(v, 1, max_);
}

void AmountPrompt::type(std::string_view utf8) {
    for (const char c : utf8) {
        if (!std::isdigit(static_cast<unsigned char>(c))) return;
        if (selected_) input_.clear(), selected_ = false;
        if (input_.size() >= 7) return;
        input_ += c;
    }
    dirty_ = true;
}

void AmountPrompt::backspace() {
    if (selected_) input_.clear(), selected_ = false;
    if (!input_.empty()) input_.pop_back();
    dirty_ = true;
}

AmountPrompt::Part AmountPrompt::pick(float mx, float my) const {
    if (!visible || mx < x || my < y || mx >= x + prompt_w || my >= y + prompt_h) return Part::none;
    const int lx = int(mx - x), ly = int(my - y);
    const int by = prompt_h - pad - button_h;
    if (ly >= by && ly < by + button_h) {
        if (lx >= prompt_w - pad - 2 * button_w - 6 && lx < prompt_w - pad - button_w - 6) return Part::ok;
        if (lx >= prompt_w - pad - button_w) return Part::cancel;
    }
    return Part::frame;
}

std::array<float, 2> AmountPrompt::ok_centre() const {
    return {x + float(prompt_w - pad - button_w - 6 - button_w / 2), y + float(prompt_h - pad - button_h / 2)};
}

const ro::RasterImage& AmountPrompt::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    image_ = window(text, prompt_w, prompt_h, title_, "");
    auto& out = image_.image;
    const int iy = title_h + 8;
    fill(out, pad, iy, prompt_w - 2 * pad, 22, slot_bg);
    frame(out, pad, iy, prompt_w - 2 * pad, 22, slot_edge);
    const auto typed = text.render(selected_ ? input_ : input_ + "|", 14, white);
    if (selected_) fill(out, 2 * pad - 2, iy + 3, int(typed.image.width) + 4, 16, button);
    text_left(out, typed, 2 * pad, iy + 17);
    text_right(out, text.render("最多 " + std::to_string(max_), 12, dim), prompt_w - 2 * pad, iy + 16);
    const int by = prompt_h - pad - button_h;
    const auto button_at = [&](int bx, const char* label) {
        fill(out, bx, by, button_w, button_h, button);
        frame(out, bx, by, button_w, button_h, slot_edge);
        text_at(out, text.render(label, 13, white), bx + button_w / 2, by + button_h - 5);
    };
    button_at(prompt_w - pad - 2 * button_w - 6, "確定");
    button_at(prompt_w - pad - button_w, "取消");
    return image_;
}
