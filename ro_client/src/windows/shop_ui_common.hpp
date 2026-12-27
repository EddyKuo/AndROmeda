#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/item_source.hpp"

#include <cstdint>
#include <string>

// Small helpers shared by the cash shop, enchant, Laphine and cart windows.
namespace shop_ui {

inline std::string grouped(long long value) {
    const bool minus = value < 0;
    std::string digits = std::to_string(minus ? -value : value), out;
    for (std::size_t i = 0; i < digits.size(); ++i) {
        if (i && (digits.size() - i) % 3 == 0) out += ',';
        out += digits[i];
    }
    return minus ? "-" + out : out;
}

// Unworn bag items with this ID.
inline std::uint32_t bag_count(const WindowContext& ctx, std::uint32_t item_id) {
    std::uint32_t n = 0;
    if (!ctx.inventory) return 0;
    for (const auto& [index, item] : *ctx.inventory) {
        if (item.item_id == item_id && !item.wear_state) n += item.amount;
    }
    return n;
}

// The first line of value that fits in w pixels.
inline std::string fit(const TextRenderer& text, const std::string& value, int w, float size = 13) {
    const auto lines = ui::Panel::wrap(text, value, w, size);
    if (lines.empty()) return {};
    return lines.size() > 1 ? lines[0] + "…" : lines[0];
}

// An item icon in a framed 28x28 box (blank when the icon is unknown).
inline void icon_box(ui::Panel& panel, const WindowContext& ctx, std::uint32_t item, int x, int y,
                     ro::Rgba edge = ui::slot_edge) {
    auto& out = panel.canvas();
    ui::fill(out, x, y, 28, 28, ui::field_bg);
    ui::frame(out, x, y, 28, 28, edge);
    if (const auto* icon = item && ctx.item_icon ? ctx.item_icon(item) : nullptr) ui::blit(out, *icon, x + 2, y + 2);
    panel.item(x, y, 28, 28, {.item_id = item});
}

// Item name with "+N" for a refine level.
inline std::string item_label(const WindowContext& ctx, std::uint32_t item, int refine) {
    return (refine > 0 ? "+" + std::to_string(refine) + " " : std::string{}) + ctx.name(item);
}

// The refine level of a bag item (ShopEnchantData::ItemExtra knows it when
// the bag list does not).
inline int refine_of(const WindowContext& ctx, std::uint16_t index) {
    const auto* item = ctx.item_at(index);
    if (ctx.shop) {
        const auto e = ctx.shop->extra(index);
        if (e.refine >= 0) return e.refine;
    }
    return item ? item->refine : 0;
}

// The hover box and information of a bag item's row, with the refine level,
// cards and grade ShopEnchantData knows of it (as the row shows them).
inline void bag_item(ui::Panel& panel, const WindowContext& ctx, std::uint16_t index, int x, int y, int w, int h) {
    const auto* item = ctx.item_at(index);
    if (!item) return;
    auto source = item_tooltip::source_of(*item);
    source.refine = refine_of(ctx, index);
    if (ctx.shop) {
        const auto e = ctx.shop->extra(index);
        if (e.cards != decltype(e.cards){}) source.cards = e.cards;
        if (e.grade) source.grade = e.grade;
    }
    panel.item(x, y, w, h, source);
}

inline const ro::Rgba red{255, 110, 110, 255}, blue{140, 190, 255, 255};

} // namespace shop_ui
