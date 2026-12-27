#include "windows/item_pick_window.hpp"

#include "windows/item_source.hpp"

#include <algorithm>

using namespace ui;

namespace {
constexpr int window_w = 300, row_h = 28, max_rows = 10;

std::string title_of(const WindowData& data, const WindowContext& ctx) {
    // Titles: roBrowserLegacy DB.getMessage 599 (Pet.js onPetList), 521
    // (Skill.js onIdentifyList), 522 + card name (Item.js
    // onItemCompositionList), 910 (onRefineList), 812 (onRepairList).
    switch (data.pick_list.kind) {
    case ItemPick::Kind::egg: return data.msg(599, "選擇要孵化的寵物蛋");
    case ItemPick::Kind::identify: return data.msg(521, "選擇要鑑定的物品");
    case ItemPick::Kind::card: {
        const auto* card = ctx.item_at(data.pick_list.card_index);
        return data.msg(522, "選擇要插卡的裝備") + (card ? "（" + ctx.name(card->item_id) + "）" : "");
    }
    case ItemPick::Kind::refine: return data.msg(910, "選擇要精煉的武器");
    case ItemPick::Kind::repair: return data.msg(812, "選擇要修理的物品");
    case ItemPick::Kind::none: break;
    }
    return {};
}
} // namespace

void ItemPickWindow::refresh(const WindowContext& ctx) {
    const auto* data = ctx.data;
    if (!data || data->pick_list.kind == ItemPick::Kind::none) {
        panel.place.visible = false;
        return;
    }
    if (version_ != data->pick_version) {
        // A new list: show it centred near the top, nothing selected yet.
        version_ = data->pick_version;
        selected_.reset();
        if (!panel.place.visible) panel.place.x = 360, panel.place.y = 140;
        panel.place.visible = true;
        ++state_;
    }
    if (drawn_ == state_ && panel.width()) return;
    drawn_ = state_;
    const auto& rows = data->pick_list.rows;
    const int shown = std::min<int>(int(rows.size()), max_rows);
    const int h = title_h + 8 + shown * row_h + 40;
    auto& out = panel.begin(ctx.text, window_w, h, title_of(*data, ctx), {});
    int y = title_h + 6;
    for (int i = 0; i < shown; ++i, y += row_h) {
        const auto& r = rows[std::size_t(i)];
        const bool on = selected_ && *selected_ == std::size_t(i);
        fill(out, pad - 2, y, window_w - 2 * pad + 4, row_h - 2, on ? row_on : slot_bg);
        // Lists with only an index name the item through the bag.
        std::uint32_t item_id = r.item_id;
        std::uint8_t refine = r.refine;
        bool identified = true;
        // The row's hover box and information (Panel::item).
        item_tooltip::Source source{.item_id = r.item_id, .refine = r.refine, .grade = r.grade, .cards = r.cards};
        if (!item_id) {
            if (const auto* item = ctx.item_at(r.index)) {
                source = item_tooltip::source_of(*item);
                item_id = item->item_id, refine = item->refine, identified = item->identified;
            }
        }
        if (const auto* icon = item_id && ctx.item_icon ? ctx.item_icon(item_id) : nullptr) {
            blit(out, *icon, pad + 1, y + 1);
        } else {
            fill(out, pad + 1, y + 1, 24, 24, slot_edge);
        }
        std::string name = item_id ? ctx.name(item_id) : "#" + std::to_string(r.index);
        if (refine) name = "+" + std::to_string(refine) + " " + name;
        if (!identified) name += "（未鑑定）";
        panel.label(ctx.text, pad + 32, y + 5, name, on ? white : dim);
        panel.area(pad - 2, y, window_w - 2 * pad + 4, row_h - 2, row, i);
        panel.item(pad - 2, y, window_w - 2 * pad + 4, row_h - 2, source);
    }
    if (int(rows.size()) > shown) panel.label(ctx.text, pad, y, "…還有 " + std::to_string(rows.size() - shown) + " 個", dim);
    panel.button(ctx.text, window_w - pad - 150, h - 30, 70, 22, "確定", ok, 0, selected_.has_value());
    panel.button(ctx.text, window_w - pad - 74, h - 30, 70, 22, "取消", cancel);
}

void ItemPickWindow::on_hot(const Hot& hot, const WindowContext& ctx, int clicks) {
    if (!ctx.data) return;
    switch (hot.action) {
    case row:
        selected_ = std::size_t(hot.arg);
        // A double click picks at once (ItemSelection.js dblclick).
        if (clicks >= 2) ctx.data->pick(selected_);
        break;
    case ok:
        if (selected_) ctx.data->pick(selected_);
        break;
    case cancel:
    case Panel::close: cancel_pick(ctx); break;
    default: break;
    }
    ++state_;
}

void ItemPickWindow::cancel_pick(const WindowContext& ctx) {
    if (ctx.data && ctx.data->pick_list.kind != ItemPick::Kind::none) ctx.data->pick(std::nullopt);
    panel.place.visible = false;
}
