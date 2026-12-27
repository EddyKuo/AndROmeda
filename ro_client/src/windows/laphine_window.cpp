#include "windows/laphine_window.hpp"

#include "windows/shop_ui_common.hpp"

#include <algorithm>

using namespace ui;
using namespace shop_ui;

namespace {
bool is_gear(const ro::protocol::InventoryItem& item) {
    using namespace ro::protocol;
    return item.type == it_weapon || item.type == it_armor || item.type == it_shadowgear;
}
} // namespace

// --- synthesis ----------------------------------------------------------------

std::vector<LaphineSysWindow::Candidate> LaphineSysWindow::candidates(const WindowContext& ctx) const {
    std::vector<Candidate> out;
    if (!ctx.shop || !ctx.inventory) return out;
    const auto* box = ctx.shop->db.synthesis(ctx.shop->ui.synthesis_box);
    if (!box) return out;
    // LaphineSys.js updateAvailableList: SourceItems in the bag; equipment
    // within NeedRefineMin..Max counts 1, other items need the listed count.
    for (const auto& [index, it] : *ctx.inventory) {
        if (it.wear_state) continue;
        const auto src = std::find_if(box->items.begin(), box->items.end(), [&](const ItemCount& s) { return s.item == it.item_id; });
        if (src == box->items.end()) continue;
        if (std::any_of(submitted_.begin(), submitted_.end(), [&](const Candidate& c) { return c.index == index; })) continue;
        if (is_gear(it)) {
            if (refine_of(ctx, index) < box->refine_min || refine_of(ctx, index) > box->refine_max) continue;
            out.push_back({index, 1});
        } else if (it.amount >= src->count) {
            out.push_back({index, std::uint16_t(src->count)});
        }
    }
    return out;
}

void LaphineSysWindow::submit(std::uint16_t index, const WindowContext& ctx) {
    const auto* box = ctx.shop ? ctx.shop->db.synthesis(ctx.shop->ui.synthesis_box) : nullptr;
    const auto* it = ctx.item_at(index);
    if (!box || !it) return;
    if (int(submitted_.size()) >= box->need_count) return; // Submit disabled when full
    for (const auto& c : candidates(ctx)) {
        if (c.index == index) {
            submitted_.push_back(c);
            message_.clear();
            return;
        }
    }
    // Why it is not offered (LaphineSys.js 473-487): 3644 refine above
    // the maximum, 2899 below the minimum, 2898 not enough (%d).
    const auto src = std::find_if(box->items.begin(), box->items.end(), [&](const ItemCount& s) { return s.item == it->item_id; });
    if (src == box->items.end()) message_ = "這個合成不需要這件物品";
    else if (is_gear(*it) && refine_of(ctx, index) > box->refine_max) message_ = ShopEnchantData::msg(3644, "精煉值太高，不能當材料");
    else if (is_gear(*it) && refine_of(ctx, index) < box->refine_min) message_ = ShopEnchantData::msg(2899, "精煉值不足，不能當材料");
    else message_ = ShopEnchantData::msg(2898, "數量不足，需要 " + std::to_string(src->count) + " 個");
    message_color_ = shop_ui::red;
}

bool LaphineSysWindow::offer(std::uint16_t index, const WindowContext& ctx) {
    if (!panel.place.visible || waiting_) return panel.place.visible;
    submit(index, ctx);
    ++state_;
    return true;
}

void LaphineSysWindow::close(const WindowContext& ctx) {
    if (ctx.shop) ctx.shop->synthesis_close(); // CZ_RANDOM_COMBINE_ITEM_UI_CLOSE
    panel.place.visible = false;
}

void LaphineSysWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    auto& st = ctx.shop->ui;
    if (seen_ != ctx.shop->ui_version) {
        seen_ = ctx.shop->ui_version;
        if (st.synthesis_open && !panel.place.visible) submitted_.clear(), waiting_ = false, message_.clear();
        if (st.synthesis_result && waiting_) {
            waiting_ = false;
            if (*st.synthesis_result != 0) {
                message_ = *st.synthesis_result == 5 ? "材料數量不對" : "材料不符合條件";
                message_color_ = shop_ui::red;
            }
        }
        panel.place.visible = st.synthesis_open;
        ++state_;
    }
    if (!panel.place.visible) return;
    // Submitted items that left the bag drop out.
    std::erase_if(submitted_, [&](const Candidate& c) { return !ctx.item_at(c.index); });
    std::uint64_t sig = state_ * 1000003ull + submitted_.size();
    if (ctx.inventory) for (const auto& [i, it] : *ctx.inventory) sig = sig * 31 + it.amount + it.item_id;
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    const auto* box = ctx.shop->db.synthesis(st.synthesis_box);
    constexpr int w = 480, half = 226;
    const int h = 380;
    auto& out = panel.begin(ctx.text, w, h, "拉菲因合成", ctx.name(st.synthesis_box));
    int y = title_h + 6;
    if (!box) {
        panel.label(ctx.text, pad, y, "客戶端資料沒有這個合成箱（shop_enchant_db.tsv）", shop_ui::red);
        return;
    }
    for (const auto& line : Panel::wrap(ctx.text, "需要：" + box->text, w - 2 * pad, 12)) {
        panel.label(ctx.text, pad, y, line, white, 12);
        y += 16;
    }
    panel.label(ctx.text, pad, y, "已放入 " + std::to_string(submitted_.size()) + " / " + std::to_string(box->need_count), gold, 12);
    y += 22;
    // Left: submitted (.mat_submitted); right: available (.mat_available).
    panel.label(ctx.text, pad, y, "已放入（點一下取回）", dim, 11);
    panel.label(ctx.text, pad + half + 12, y, "背包裡可用的（點一下放入）", dim, 11);
    y += 16;
    const int top = y;
    for (std::size_t i = 0; i < submitted_.size(); ++i) {
        const auto* it = ctx.item_at(submitted_[i].index);
        if (!it) continue;
        const int ry = top + int(i) * 32;
        fill(out, pad, ry, half, 30, slot_bg);
        icon_box(panel, ctx, it->item_id, pad + 1, ry + 1);
        bag_item(panel, ctx, submitted_[i].index, pad, ry, half, 30);
        panel.label(ctx.text, pad + 32, ry + 7,
                    fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, submitted_[i].index)) + " x" + std::to_string(submitted_[i].count), half - 34, 12),
                    white, 12);
        if (!waiting_) panel.area(pad, ry, half, 30, submitted_row, int(i));
    }
    const auto list = candidates(ctx);
    int ry = top;
    for (const auto& c : list) {
        const auto* it = ctx.item_at(c.index);
        if (!it || ry > h - 70) break;
        fill(out, pad + half + 12, ry, half, 30, slot_bg);
        icon_box(panel, ctx, it->item_id, pad + half + 13, ry + 1);
        bag_item(panel, ctx, c.index, pad + half + 12, ry, half, 30);
        panel.label(ctx.text, pad + half + 44, ry + 7,
                    fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, c.index)) + " x" + std::to_string(c.count), half - 34, 12), dim, 12);
        if (!waiting_ && int(submitted_.size()) < box->need_count) panel.area(pad + half + 12, ry, half, 30, offer_row, c.index);
        ry += 32;
    }
    if (list.empty()) panel.label(ctx.text, pad + half + 12, top, "沒有", dim, 12);
    if (!message_.empty()) panel.label(ctx.text, pad, h - 26, message_, message_color_);
    panel.button(ctx.text, w - pad - 90, h - 34, 90, 24, waiting_ ? "合成中…" : "合成", make, 0,
                 int(submitted_.size()) == box->need_count && !waiting_);
}

void LaphineSysWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.shop) return;
    switch (hot.action) {
    case offer_row: submit(std::uint16_t(hot.arg), ctx); break;
    case submitted_row:
        if (std::size_t(hot.arg) < submitted_.size()) submitted_.erase(submitted_.begin() + hot.arg);
        break;
    case make: {
        // onClickMake: only with exactly NeedCount entries.
        std::vector<std::pair<std::uint16_t, std::uint16_t>> items;
        for (const auto& c : submitted_) items.push_back({c.index, c.count});
        ctx.shop->synthesis(items);
        waiting_ = true;
        message_.clear();
        break;
    }
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}

// --- upgrade ------------------------------------------------------------------

std::vector<std::uint16_t> LaphineUpgWindow::candidates(const WindowContext& ctx) const {
    std::vector<std::uint16_t> out;
    if (!ctx.shop || !ctx.inventory) return out;
    const auto* box = ctx.shop->db.upgrade(ctx.shop->ui.upgrade_box);
    if (!box) return out;
    // LaphineUpg.js: TargetItems in the bag, refine within range (equipment),
    // at least NeedOptionNumMin random options.
    for (const auto& [index, it] : *ctx.inventory) {
        if (it.wear_state) continue;
        if (std::none_of(box->items.begin(), box->items.end(), [&](const ItemCount& t) { return t.item == it.item_id; })) continue;
        if (is_gear(it) && (refine_of(ctx, index) < box->refine_min || refine_of(ctx, index) > box->refine_max)) continue;
        if (ctx.shop->extra(index).options < box->option_min) continue;
        out.push_back(index);
    }
    return out;
}

bool LaphineUpgWindow::offer(std::uint16_t index, const WindowContext& ctx) {
    if (!panel.place.visible || waiting_) return panel.place.visible;
    const auto list = candidates(ctx);
    if (std::find(list.begin(), list.end(), index) == list.end()) {
        message_ = "這個升級不能用這件物品";
        message_color_ = shop_ui::red;
    } else {
        on_hot({{}, pick, index}, ctx);
    }
    ++state_;
    return true;
}

void LaphineUpgWindow::close(const WindowContext& ctx) {
    if (ctx.shop) ctx.shop->upgrade_close(); // CZ_RANDOM_UPGRADE_ITEM_UI_CLOSE
    panel.place.visible = false;
}

void LaphineUpgWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    auto& st = ctx.shop->ui;
    if (seen_ != ctx.shop->ui_version) {
        seen_ = ctx.shop->ui_version;
        if (st.upgrade_open && !panel.place.visible) chosen_.reset(), waiting_ = false, message_.clear();
        if (st.upgrade_result && waiting_) {
            waiting_ = false;
            if (*st.upgrade_result != 0) message_ = "升級失敗", message_color_ = shop_ui::red;
        }
        panel.place.visible = st.upgrade_open;
        ++state_;
    }
    if (!panel.place.visible) return;
    if (chosen_ && !ctx.item_at(*chosen_)) chosen_.reset();
    std::uint64_t sig = state_ * 1000003ull;
    if (ctx.inventory) for (const auto& [i, it] : *ctx.inventory) sig = sig * 31 + it.amount + it.item_id;
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    const auto* box = ctx.shop->db.upgrade(st.upgrade_box);
    constexpr int w = 380;
    const int h = 340;
    auto& out = panel.begin(ctx.text, w, h, "拉菲因升級", ctx.name(st.upgrade_box));
    int y = title_h + 6;
    if (!box) {
        panel.label(ctx.text, pad, y, "客戶端資料沒有這個升級箱（shop_enchant_db.tsv）", shop_ui::red);
        return;
    }
    for (const auto& line : Panel::wrap(ctx.text, "對象：" + box->text, w - 2 * pad, 12)) {
        panel.label(ctx.text, pad, y, line, white, 12);
        y += 16;
    }
    panel.label(ctx.text, pad, y,
                "精煉 " + std::to_string(box->refine_min) + "～" + std::to_string(box->refine_max) +
                    (box->option_min ? "　隨機選項至少 " + std::to_string(box->option_min) + " 個" : "") +
                    (box->no_cards ? "　不能插卡" : ""),
                dim, 11);
    y += 20;
    const auto list = candidates(ctx);
    if (list.empty()) panel.label(ctx.text, pad, y, "背包裡沒有可以升級的物品", dim, 12);
    for (const auto index : list) {
        const auto* it = ctx.item_at(index);
        if (!it || y > h - 70) break;
        const bool on = chosen_ && *chosen_ == index;
        fill(out, pad, y, w - 2 * pad, 30, on ? row_on : slot_bg);
        icon_box(panel, ctx, it->item_id, pad + 1, y + 1);
        bag_item(panel, ctx, index, pad, y, w - 2 * pad, 30);
        panel.label(ctx.text, pad + 32, y + 7, fit(ctx.text, item_label(ctx, it->item_id, refine_of(ctx, index)), w - 60, 12),
                    on ? white : dim, 12);
        if (!waiting_) panel.area(pad, y, w - 2 * pad, 30, pick, index);
        y += 32;
    }
    if (!message_.empty()) panel.label(ctx.text, pad, h - 26, message_, message_color_);
    panel.button(ctx.text, w - pad - 90, h - 34, 90, 24, waiting_ ? "升級中…" : "升級", make, 0, chosen_.has_value() && !waiting_);
}

void LaphineUpgWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.shop) return;
    const auto* box = ctx.shop->db.upgrade(ctx.shop->ui.upgrade_box);
    switch (hot.action) {
    case pick: {
        const auto index = std::uint16_t(hot.arg);
        // NotSocketEnchantItem: msg 3646 when the item has cards.
        const auto e = ctx.shop->extra(index);
        if (box && box->no_cards && std::any_of(e.cards.begin(), e.cards.end(), [](auto c) { return c != 0; })) {
            message_ = ShopEnchantData::msg(3646, "插了卡片的物品不能升級");
            message_color_ = shop_ui::red;
            break;
        }
        chosen_ = index;
        message_.clear();
        break;
    }
    case make:
        if (!chosen_) break;
        ctx.shop->upgrade(*chosen_); // CZ_REQ_RANDOM_UPGRADE_ITEM
        waiting_ = true;
        break;
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}
