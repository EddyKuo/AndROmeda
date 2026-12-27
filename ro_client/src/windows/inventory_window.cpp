#include "windows/inventory_window.hpp"

#include "ui/ui.hpp"

#include <algorithm>
#include <array>

namespace {

using ro::protocol::ItemType;
using namespace ui;

constexpr int columns = 7, rows_shown = 6;
constexpr int cell = 34, icon = 24;
constexpr int tabs_h = 22, footer_h = 22;
constexpr int grid_top = title_h + tabs_h + 4;

constexpr ro::Rgba worn = gold;

constexpr std::array<const char*, 4> tab_names{"道具", "裝備", "其他", "最愛"};

} // namespace

InventoryWindow::Tab InventoryWindow::tab_of(const ro::protocol::InventoryItem& item) {
    switch (item.type) {
    case ItemType::it_healing:
    case ItemType::it_usable:
    case ItemType::it_delayconsume:
    case ItemType::it_cash: return Tab::usable;
    case ItemType::it_weapon:
    case ItemType::it_armor:
    case ItemType::it_shadowgear:
    case ItemType::it_petegg:
    case ItemType::it_petarmor: return Tab::equip;
    default: return Tab::etc;
    }
}

void InventoryWindow::set_entries(std::vector<Entry> entries) {
    entries_ = std::move(entries);
    std::ranges::sort(entries_, {}, [](const Entry& entry) { return entry.item.index; });
    scroll_ = std::clamp(scroll_, 0, std::max(0, rows_total() - rows_shown));
    dirty_ = true;
}

void InventoryWindow::set_weight(std::int64_t weight, std::int64_t max_weight) {
    if (weight == weight_ && max_weight == max_weight_) return;
    weight_ = weight;
    max_weight_ = max_weight;
    dirty_ = true;
}

void InventoryWindow::set_heavy_percent(int percent) {
    if (percent <= 0 || percent == heavy_percent_) return;
    heavy_percent_ = percent;
    dirty_ = true;
}

void InventoryWindow::set_footer(std::string footer) {
    if (footer == footer_) return;
    footer_ = std::move(footer);
    dirty_ = true;
}

void InventoryWindow::set_capacity(int count, int limit) {
    if (count == count_ && limit == limit_) return;
    count_ = count;
    limit_ = limit;
    dirty_ = true;
}

void InventoryWindow::set_tab(Tab tab) {
    if (tab == tab_) return;
    tab_ = tab;
    scroll_ = 0;
    dirty_ = true;
}

void InventoryWindow::scroll(int rows) {
    const int next = std::clamp(scroll_ - rows, 0, std::max(0, rows_total() - rows_shown));
    if (next == scroll_) return;
    scroll_ = next;
    dirty_ = true;
}

ui::ScrollBar InventoryWindow::scroll_bar() const {
    // The 2 px line at the right edge, in the pad beside the grid.
    return ui::ScrollBar::make(width() - 4, grid_top, 2, rows_shown * cell, rows_total(), rows_shown, scroll_, 12);
}

void InventoryWindow::scroll_to(int first_row) { scroll(scroll_ - first_row); }

int InventoryWindow::width() const { return pad * 2 + columns * cell; }
int InventoryWindow::height() const { return grid_top + rows_shown * cell + 4 + footer_h; }

std::vector<const InventoryWindow::Entry*> InventoryWindow::shown() const {
    std::vector<const Entry*> result;
    for (const auto& entry : entries_) {
        // shops-inv: InventoryCommon.js addItemSub puts PlaceETCTab items in TAB.FAV.
        const Tab tab = favorites && entry.item.place_etc_tab ? Tab::favorite : tab_of(entry.item);
        if (tab == tab_) result.push_back(&entry);
    }
    return result;
}

int InventoryWindow::rows_total() const { return (int(shown().size()) + columns - 1) / columns; }

const InventoryWindow::Entry* InventoryWindow::entry(std::uint16_t index) const {
    for (const auto& entry : entries_) {
        if (entry.item.index == index) return &entry;
    }
    return nullptr;
}

InventoryWindow::Pick InventoryWindow::pick(float mx, float my) const {
    Pick result;
    if (!visible) return result;
    const int px = int(mx - x), py = int(my - y);
    if (px < 0 || py < 0 || px >= width() || py >= height()) return result;
    result.part = Pick::Part::frame;
    if (py < title_h) {
        result.part = Pick::Part::title;
        return result;
    }
    if (py < title_h + tabs_h) {
        const int tabs = favorites ? 4 : 3; // shops-inv
        const int tab_w = (width() - pad * 2) / tabs;
        const int which = (px - pad) / tab_w;
        if (px >= pad && which >= 0 && which < tabs) {
            result.part = Pick::Part::tab;
            result.tab = Tab(which);
        }
        return result;
    }
    if (limit_ > 0 && footer_.empty() && py >= height() - footer_h && px >= width() - pad - 40) { // shops-inv
        result.part = Pick::Part::expand;
        return result;
    }
    const int gx = px - pad, gy = py - grid_top;
    if (gx < 0 || gy < 0 || gx >= columns * cell || gy >= rows_shown * cell) return result;
    const auto items = shown();
    const auto slot = std::size_t((gy / cell + scroll_) * columns + gx / cell);
    if (slot < items.size()) {
        result.part = Pick::Part::slot;
        result.tab = tab_;
        result.index = items[slot]->item.index;
    }
    return result;
}

const InventoryWindow::Entry* InventoryWindow::item_at(float mx, float my) const {
    const auto under = pick(mx, my);
    return under.part == Pick::Part::slot ? entry(under.index) : nullptr;
}

std::optional<std::array<float, 2>> InventoryWindow::slot_centre(std::uint16_t index) const {
    const auto items = shown();
    for (std::size_t i = 0; i < items.size(); ++i) {
        if (items[i]->item.index != index) continue;
        const int row = int(i) / columns - scroll_, col = int(i) % columns;
        if (row < 0 || row >= rows_shown) return std::nullopt;
        return std::array<float, 2>{x + float(pad + col * cell + cell / 2), y + float(grid_top + row * cell + cell / 2)};
    }
    return std::nullopt;
}

ro::RasterImage InventoryWindow::tooltip(const TextRenderer& text, const std::vector<std::string>& lines) {
    return ui::tooltip(text, lines);
}

const ro::RasterImage& InventoryWindow::image(const TextRenderer& text) {
    if (!dirty_ && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    auto& out = image_.image;
    ui::canvas(out, width(), height(), panel); // dpi-scale
    image_.origin_x = image_.origin_y = 0;

    // Title bar.
    fill(out, 0, 0, width(), title_h, title_bar);
    text_left(out, text.render(title, 14, white), pad, title_h - 5);
    text_right(out, text.render(filter_hint(hint), 12, dim), width() - pad - 20, title_h - 6); // ui-polish: custom shortcuts; window-chrome: left of the close box

    // Tabs, each with its item count.
    const int tabs = favorites ? 4 : 3; // shops-inv
    const int tab_w = (width() - pad * 2) / tabs;
    for (int i = 0; i < tabs; ++i) {
        const auto tab = Tab(i);
        std::size_t count = 0;
        for (const auto& entry : entries_) {
            count += (favorites && entry.item.place_etc_tab ? Tab::favorite : tab_of(entry.item)) == tab;
        }
        const int tx = pad + i * tab_w;
        fill(out, tx + 1, title_h + 2, tab_w - 2, tabs_h - 3, tab == tab_ ? tab_on : tab_off);
        const auto label = std::string(tab_names[std::size_t(i)]) + " " + std::to_string(count);
        text_at(out, text.render(label, 13, tab == tab_ ? white : dim), tx + tab_w / 2, title_h + tabs_h - 5);
    }

    // Grid.
    const auto items = shown();
    for (int row = 0; row < rows_shown; ++row) {
        for (int col = 0; col < columns; ++col) {
            const int cx = pad + col * cell, cy = grid_top + row * cell;
            fill(out, cx + 1, cy + 1, cell - 2, cell - 2, slot_bg);
            frame(out, cx + 1, cy + 1, cell - 2, cell - 2, slot_edge);
            const auto slot = std::size_t((row + scroll_) * columns + col);
            if (slot >= items.size()) continue;
            const auto& entry = *items[slot];
            const int ix = cx + (cell - icon) / 2, iy = cy + (cell - icon) / 2;
            if (entry.icon && entry.icon->width) {
                blit(out, *entry.icon, ix + (icon - int(entry.icon->width)) / 2, iy + (icon - int(entry.icon->height)) / 2);
                if (const auto passed = cooldown_ ? cooldown_(entry.item.item_id) : std::nullopt) {
                    cooldown_fan(out, ix, iy, icon, icon, *passed);
                }
            } else {
                // No icon in the archives: the first character of the name.
                fill(out, ix + 2, iy + 2, icon - 4, icon - 4, slot_edge);
                const auto first = entry.name.empty() ? std::string("?") : entry.name.substr(0, 3);
                text_at(out, text.render(first, 12, white), ix + icon / 2, iy + icon - 5);
            }
            if (!entry.item.equipment || entry.item.amount > 1) {
                text_right(out, text.render(std::to_string(entry.item.amount), 11, white), cx + cell - 2, cy + cell - 1);
            }
            if (entry.item.wear_state) text_left(out, text.render("E", 11, worn), cx + 3, cy + 13);
        }
    }
    // Scroll position, when there is more than one page.
    if (const auto bar = scroll_bar(); bar.active()) fill(out, bar.x, bar.y + bar.thumb_top(), bar.w, bar.thumb_h(), dim);

    // Weight (sent in tenths), or the caller's footer.
    if (!footer_.empty()) {
        text_left(out, text.render(footer_, 12, dim), pad, height() - 6);
    } else {
        const auto weight = "重量 " + std::to_string(weight_ / 10) + " / " + std::to_string(max_weight_ / 10);
        const bool heavy = max_weight_ > 0 && weight_ * 100 >= max_weight_ * heavy_percent_; // entity-fx
        text_left(out, text.render(weight, 12, heavy ? worn : dim), pad, height() - 6);
        if (limit_ > 0) { // shops-inv: item count / limit and the expansion button
            const int bx = width() - pad - 40, by = height() - footer_h + 2;
            fill(out, bx, by, 40, footer_h - 5, button);
            frame(out, bx, by, 40, footer_h - 5, slot_edge);
            text_at(out, text.render("擴充", 12, white), bx + 20, by + footer_h - 9);
            const auto slots = std::to_string(count_) + " / " + std::to_string(limit_);
            text_right(out, text.render(slots, 12, count_ >= limit_ ? worn : dim), bx - 6, height() - 6);
        }
    }
    frame(out, 0, 0, width(), height(), border);
    return image_;
}
