#include "windows/shops_inv_windows.hpp"

#include "windows/item_source.hpp"

#include <algorithm>

using namespace ui;
using shops_inv::Store;

namespace {

constexpr int store_w = 470, store_row_h = 38, store_rows = 8;
constexpr int expand_w = 360;
constexpr int materials_w = 420, material_row_h = 28, bag_rows = 8, chosen_rows = 5;

std::string with_commas(std::int64_t v) {
    std::string digits = std::to_string(v < 0 ? -v : v), out;
    for (std::size_t i = 0; i < digits.size(); ++i) {
        if (i && (digits.size() - i) % 3 == 0) out += ',';
        out += digits[i];
    }
    return (v < 0 ? "-" : "") + out;
}

std::string title_of(Store::Kind kind) {
    switch (kind) {
    case Store::Kind::market: return "NPC 市場";
    case Store::Kind::barter: return "以物易物";
    case Store::Kind::barter_ext: return "以物易物（擴充）";
    case Store::Kind::cash: return "點數商店";
    case Store::Kind::none: break;
    }
    return {};
}

// A hash of the bag, to redraw the material list when it changes.
unsigned bag_hash(const WindowContext& ctx) {
    unsigned h = 0;
    if (!ctx.inventory) return h;
    for (const auto& [index, item] : *ctx.inventory) h = h * 31 + index * 7 + item.amount + (item.wear_state ? 1 : 0);
    return h;
}

} // namespace

ui::Panel& ShopsInvWindows::panel(int id) {
    switch (id) {
    case expand_id: return expand_;
    case materials_id: return materials_;
    default: return store_;
    }
}

void ShopsInvWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
}

void ShopsInvWindows::centre(ui::Panel& p, int w, int h) {
    p.place.x = float(std::max(0, (screen_w_ - w) / 2));
    p.place.y = float(std::max(0, (screen_h_ - h) / 3));
}

void ShopsInvWindows::close(int id) {
    if (!data) {
        panel(id).place.visible = false;
        return;
    }
    switch (id) {
    case store_id: data->close_store(); break;      // NpcStore.onRemove
    case expand_id: data->answer_expansion(false); break; // InventoryExpandCancel
    case materials_id:                               // ConvertItems onClose
        data->send_materials(false, {});
        chosen_.clear();
        break;
    default: break;
    }
    panel(id).place.visible = false;
    dirty_ = true;
}

bool ShopsInvWindows::key(SDL_Keycode key, SDL_Keymod, const WindowContext&) {
    if (key != SDLK_ESCAPE) return false;
    // NpcStore.onKeyDown: Escape closes (the top of these windows).
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (!panel(*it).place.visible) continue;
        close(*it);
        return true;
    }
    return false;
}

bool ShopsInvWindows::contains(float x, float y) const {
    return std::ranges::any_of(order_, [&](int id) { return panel(id).contains(x, y); });
}

std::optional<item_tooltip::Source> ShopsInvWindows::item_at(float x, float y) const {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const auto& p = panel(*it);
        if (!p.contains(x, y)) continue;
        if (*it == store_id) return store_spots_.at(x - p.place.x, y - p.place.y);
        if (*it == materials_id) return materials_spots_.at(x - p.place.x, y - p.place.y);
        return std::nullopt;
    }
    return std::nullopt;
}

bool ShopsInvWindows::mouse_down(float x, float y, int, const WindowContext&) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto& p = panel(id);
        if (!p.contains(x, y)) continue;
        raise(id);
        if (const auto hot = p.hot_at(x, y)) on_hot(id, *hot);
        else p.place.start_drag(x, y, p.width());
        return true;
    }
    return false;
}

void ShopsInvWindows::on_hot(int id, const ui::Hot& hot) {
    if (hot.action == Panel::close) return close(id);
    if (!data) return;
    dirty_ = true;
    switch (id) {
    case store_id:
        switch (hot.action) {
        case minus: data->add(std::size_t(hot.arg), -1); break;
        case plus: data->add(std::size_t(hot.arg), 1); break;
        case plus10: data->add(std::size_t(hot.arg), 10); break;
        case buy: data->submit(); break;
        case close_store: close(store_id); break;
        case result_ok: close(store_id); break; // NpcStore '.btn.ok' -> closeStore
        default: break;
        }
        break;
    case expand_id:
        data->answer_expansion(hot.action == expand_yes);
        expand_.place.visible = false;
        break;
    case materials_id:
        switch (hot.action) {
        case bag_row: { // ItemListWindowSelection -> ConvertItems (one at a time)
            const auto index = std::uint16_t(hot.arg);
            const auto* bag = data->inventory;
            if (!bag || !bag->contains(index)) break;
            auto& chosen = chosen_[index];
            if (chosen < bag->at(index).amount) ++chosen;
            break;
        }
        case material_row: { // back to the list
            const auto found = chosen_.find(std::uint16_t(hot.arg));
            if (found != chosen_.end() && --found->second == 0) chosen_.erase(found);
            break;
        }
        case materials_ok: {
            std::vector<std::pair<std::uint16_t, std::uint16_t>> items(chosen_.begin(), chosen_.end());
            data->send_materials(true, items);
            chosen_.clear();
            materials_.place.visible = false;
            break;
        }
        case materials_cancel: close(materials_id); break;
        default: break;
        }
        break;
    default: break;
    }
}

void ShopsInvWindows::mouse_up() {
    for (const int id : order_) panel(id).place.dragging = false;
}

void ShopsInvWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w, screen_h_ = screen_h;
    for (const int id : order_) {
        auto& p = panel(id);
        p.place.drag_to(x, y, p.width(), p.height(), screen_w, screen_h);
    }
}

bool ShopsInvWindows::wheel(float x, float y, float dy) {
    if (store_.contains(x, y)) {
        const int rows = data ? int(data->store.items.size()) : 0;
        store_scroll_ = std::clamp(store_scroll_ + (dy > 0 ? -1 : 1), 0, std::max(0, rows - store_rows));
        dirty_ = true;
        return true;
    }
    if (materials_.contains(x, y)) {
        bag_scroll_ = std::max(0, bag_scroll_ + (dy > 0 ? -1 : 1));
        dirty_ = true;
        return true;
    }
    return false;
}

bool ShopsInvWindows::knows(const std::string& name) const {
    return name == "store" || name == "expand" || name == "materials";
}

std::optional<std::array<float, 2>> ShopsInvWindows::centre_of(const std::string& name, int action, int arg) const {
    const ui::Panel& p = name == "store" ? store_ : name == "expand" ? expand_ : materials_;
    if (!p.place.visible) return std::nullopt;
    return p.centre_of(action, arg);
}

void ShopsInvWindows::follow_server() {
    if (!data) {
        for (const int id : order_) panel(id).place.visible = false;
        return;
    }
    if (store_seen_ != data->store_version) {
        store_seen_ = data->store_version;
        const bool open = data->store.kind != Store::Kind::none;
        if (open && !store_.place.visible) {
            centre(store_, store_w, 120 + store_rows * store_row_h);
            store_scroll_ = 0;
            raise(store_id);
        }
        store_.place.visible = open;
        dirty_ = true;
    }
    if (expand_seen_ != data->expand_version) {
        expand_seen_ = data->expand_version;
        if (data->expand_ask && !expand_.place.visible) {
            centre(expand_, expand_w, 150);
            raise(expand_id);
        }
        expand_.place.visible = data->expand_ask.has_value();
        dirty_ = true;
    }
    if (materials_seen_ != data->materials_version) {
        materials_seen_ = data->materials_version;
        if (data->materials_type && !materials_.place.visible) {
            // ItemListWindowSelection.init: centred.
            centre(materials_, materials_w, 420);
            chosen_.clear();
            bag_scroll_ = 0;
            raise(materials_id);
        }
        materials_.place.visible = data->materials_type.has_value();
        dirty_ = true;
    }
}

void ShopsInvWindows::draw(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put) {
    follow_server();
    if (!data) return;
    if (materials_.place.visible) {
        const auto h = bag_hash(ctx);
        if (h != bag_seen_) bag_seen_ = h, dirty_ = true;
    }
    if (dirty_) {
        dirty_ = false;
        if (store_.place.visible) draw_store(ctx);
        if (expand_.place.visible) draw_expand(ctx);
        if (materials_.place.visible) draw_materials(ctx);
    }
    for (const int id : order_) {
        const auto& p = panel(id);
        if (p.place.visible && p.width()) put(p.image(), p.place.x, p.place.y);
    }
}

void ShopsInvWindows::draw_store(const WindowContext& ctx) {
    const auto& store = data->store;
    store_spots_.clear();
    if (store.result) {
        // NpcStore.onMarketShopResultUI: what was bought, then OK closes.
        const auto& rows = *store.result;
        const int shown = std::min<int>(int(rows.size()), store_rows);
        const int h = title_h + 34 + std::max(1, shown) * 30 + 44;
        auto& out = store_.begin(ctx.text, store_w, h, title_of(store.kind) + "：購買結果", {});
        int y = title_h + 8;
        store_.label(ctx.text, pad, y, rows.empty() ? "沒有買到任何物品" : "買到下列物品", dim);
        y += 24;
        for (int i = 0; i < shown; ++i, y += 30) {
            const auto& r = rows[std::size_t(i)];
            fill(out, pad - 2, y, store_w - 2 * pad + 4, 28, slot_bg);
            if (const auto* icon = ctx.item_icon ? ctx.item_icon(r.item_id) : nullptr) blit(out, *icon, pad + 1, y + 2);
            store_.label(ctx.text, pad + 32, y + 6, ctx.name(r.item_id) + " x" + std::to_string(r.amount), white);
            store_.label_right(ctx.text, store_w - pad - 4, y + 6, with_commas(std::int64_t(r.price) * r.amount) + " z", gold);
            item_tooltip::Source bought;
            bought.item_id = r.item_id;
            bought.amount = r.amount;
            store_spots_.add(pad - 2, y, store_w - 2 * pad + 4, 28, bought);
        }
        store_.button(ctx.text, store_w - pad - 80, h - 32, 76, 24, "確定", result_ok);
        return;
    }
    const auto& items = store.items;
    store_scroll_ = std::clamp(store_scroll_, 0, std::max(0, int(items.size()) - store_rows));
    const int shown = std::min<int>(int(items.size()) - store_scroll_, store_rows);
    const int box_rows = std::clamp(int(items.size()), 3, store_rows); // the list's height
    const int h = title_h + 30 + box_rows * store_row_h + (int(items.size()) > store_rows ? 88 : 70);
    auto& out = store_.begin(ctx.text, store_w, h, title_of(store.kind), "Esc");
    int y = title_h + 6;
    // Header: who buys and with what (NpcStore .cashuser / zeny).
    if (store.kind == Store::Kind::cash) {
        store_.label(ctx.text, pad, y, "購買者：" + data->hero_name, dim);
        store_.label_right(ctx.text, store_w - pad, y, "點數 " + with_commas(store.points), gold);
    } else {
        store_.label(ctx.text, pad, y, store.kind == Store::Kind::barter ? "用物品交換" : "持有 Zeny", dim);
        if (store.kind != Store::Kind::barter) store_.label_right(ctx.text, store_w - pad, y, with_commas(data->zeny) + " z", gold);
    }
    y += 24;
    for (int i = 0; i < shown; ++i, y += store_row_h) {
        const std::size_t row = std::size_t(store_scroll_ + i);
        const auto& item = items[row];
        fill(out, pad - 2, y, store_w - 2 * pad + 4, store_row_h - 3, item.count ? row_on : slot_bg);
        if (const auto* icon = ctx.item_icon ? ctx.item_icon(item.item_id) : nullptr) blit(out, *icon, pad + 1, y + 6);
        else fill(out, pad + 1, y + 6, 24, 24, slot_edge);
        std::string name = ctx.name(item.item_id);
        if (item.refine) name = "+" + std::to_string(item.refine) + " " + name;
        store_.label(ctx.text, pad + 32, y + 2, name, white);
        // Second line: what it costs.
        std::string cost;
        if (store.kind == Store::Kind::market) {
            cost = with_commas(item.price) + " z";
        } else if (store.kind == Store::Kind::cash) {
            cost = with_commas(item.unit_price()) + " 點";
            if (item.discount && item.discount != item.price) cost = with_commas(item.price) + " -> " + cost;
        } else {
            for (const auto& c : item.currencies) {
                if (!cost.empty()) cost += "、";
                cost += (c.refine ? "+" + std::to_string(c.refine) + " " : "") + ctx.name(c.item_id) + " x" +
                        std::to_string(c.amount);
            }
            if (item.price) cost += (cost.empty() ? "" : " + ") + with_commas(item.price) + " z";
        }
        store_.label(ctx.text, pad + 32, y + 19, cost, store.kind == Store::Kind::cash || store.kind == Store::Kind::market ? gold : dim, 12);
        // Right: stock, then - count + +10.
        const int bx = store_w - pad - 128;
        // shoptip56: the row left of the buttons shows the item sold, each
        // material on the second line its own (NpcStore.js only opens
        // ItemInfo on a right click, lines 174-180 and onItemInfo 1092; the
        // hover box is this client's, as in the bag).
        item_tooltip::Source sold;
        sold.item_id = item.item_id;
        sold.refine = int(item.refine);
        store_spots_.add(pad - 2, y, bx - 6 - (pad - 2), store_row_h - 3, sold);
        if (store.kind == Store::Kind::barter || store.kind == Store::Kind::barter_ext) {
            int cx = pad + 32;
            for (std::size_t c = 0; c < item.currencies.size(); ++c) {
                const auto& cur = item.currencies[c];
                if (c) cx += ctx.text.measure("、", 12);
                const auto part = (cur.refine ? "+" + std::to_string(cur.refine) + " " : "") + ctx.name(cur.item_id) +
                                  " x" + std::to_string(cur.amount);
                const int w = ctx.text.measure(part, 12);
                item_tooltip::Source material;
                material.item_id = cur.item_id;
                material.refine = cur.refine;
                material.amount = int(cur.amount);
                store_spots_.add(cx, y + 19, std::min(w, bx - 6 - cx), 15, material);
                cx += w;
            }
        }
        if (item.stock != shops_inv::unlimited) store_.label_right(ctx.text, bx - 6, y + 19, "庫存 " + with_commas(item.stock), dim, 12);
        store_.button(ctx.text, bx, y + 7, 24, 22, "-", minus, int(row), item.count > 0);
        store_.label_right(ctx.text, bx + 70, y + 10, std::to_string(item.count), item.count ? white : dim);
        store_.button(ctx.text, bx + 76, y + 7, 24, 22, "+", plus, int(row));
        store_.button(ctx.text, bx + 102, y + 7, 26, 22, "+10", plus10, int(row));
    }
    if (items.size() > std::size_t(store_rows)) {
        store_.label(ctx.text, pad, title_h + 30 + box_rows * store_row_h,
                     std::to_string(store_scroll_ + 1) + "-" + std::to_string(store_scroll_ + shown) + " / " +
                         std::to_string(items.size()) + "（滾輪捲動）",
                     dim, 12);
    }
    // Footer: total (NpcStore.calculateCost; barter hides it) and weight.
    const int fy = h - 58;
    std::string total;
    if (store.kind == Store::Kind::market || (store.kind == Store::Kind::barter_ext && data->total_price() > 0)) {
        total = "合計 " + with_commas(data->total_price()) + " z";
    }
    else if (store.kind == Store::Kind::cash) total = "合計 " + with_commas(data->total_price()) + " 點";
    if (store.kind == Store::Kind::barter || store.kind == Store::Kind::barter_ext) {
        std::map<std::uint32_t, std::int64_t> need; // currency totals
        for (const auto& item : items) {
            for (const auto& c : item.currencies) need[c.item_id] += std::int64_t(c.amount) * item.count;
        }
        std::string line;
        for (const auto& [id, amount] : need) {
            if (!amount) continue;
            if (!line.empty()) line += "、";
            line += ctx.name(id) + " x" + with_commas(amount);
        }
        if (!line.empty()) total = "需要 " + line + (total.empty() ? "" : "；" + total);
    }
    store_.label(ctx.text, pad, fy, total.empty() ? "還沒選擇物品" : total, total.empty() ? dim : white);
    store_.label(ctx.text, pad, fy + 20,
                 "重量 " + with_commas((data->weight + data->total_weight()) / 10) + " / " + with_commas(data->max_weight / 10),
                 data->max_weight && data->weight + data->total_weight() > data->max_weight ? warn : dim, 12);
    store_.button(ctx.text, store_w - pad - 160, h - 32, 76, 24, store.kind == Store::Kind::market || store.kind == Store::Kind::cash ? "購買" : "交換",
                  buy, 0, data->total_price() > 0 || std::ranges::any_of(items, [](const auto& i) { return i.count > 0; }));
    store_.button(ctx.text, store_w - pad - 80, h - 32, 76, 24, "關閉", close_store);
}

void ShopsInvWindows::draw_expand(const WindowContext& ctx) {
    const auto& ask = *data->expand_ask;
    // msgstringtable 3561 (own wording): use %s to raise the limit from %d to %d.
    const auto text = "要使用「" + ctx.name(ask.item_id) + "」擴充背包嗎？背包上限會從 " + std::to_string(ask.from) +
                      " 增加到 " + std::to_string(ask.to) + "。用掉的道具無法退回。";
    const auto lines = Panel::wrap(ctx.text, text, expand_w - 2 * pad);
    const int h = title_h + 14 + int(lines.size()) * 18 + 44;
    expand_.begin(ctx.text, expand_w, h, "背包擴充", {});
    int y = title_h + 8;
    for (const auto& line : lines) {
        expand_.label(ctx.text, pad, y, line, white);
        y += 18;
    }
    expand_.button(ctx.text, expand_w - pad - 160, h - 32, 76, 24, "確定", expand_yes);
    expand_.button(ctx.text, expand_w - pad - 80, h - 32, 76, 24, "取消", expand_no);
}

void ShopsInvWindows::draw_materials(const WindowContext& ctx) {
    materials_spots_.clear();
    // The bag (ItemListWindowSelection: Inventory.list; worn equipment is not in it).
    std::vector<std::pair<std::uint16_t, const ro::protocol::InventoryItem*>> bag;
    if (ctx.inventory) {
        for (const auto& [index, item] : *ctx.inventory) {
            if (item.wear_state) continue;
            const auto chosen = chosen_.contains(index) ? chosen_.at(index) : 0;
            if (item.amount > chosen) bag.push_back({index, &item});
        }
    }
    // Drop picks for items that left the bag.
    std::erase_if(chosen_, [&](const auto& m) { return !ctx.inventory || !ctx.inventory->contains(m.first); });
    bag_scroll_ = std::clamp(bag_scroll_, 0, std::max(0, int(bag.size()) - bag_rows));
    const int h = title_h + 24 + bag_rows * material_row_h + 28 + chosen_rows * material_row_h + 48;
    std::string title = "選擇材料";
    if (data->materials_type && *data->materials_type != 0) title = "四元素分析：選擇材料"; // SO_EL_ANALYSIS (type 1, 2)
    auto& out = materials_.begin(ctx.text, materials_w, h, title, "Esc");
    int y = title_h + 4;
    materials_.label(ctx.text, pad, y, "背包（點一下放入一個）", dim, 12);
    y += 20;
    for (int i = 0; i < bag_rows; ++i, y += material_row_h) {
        const std::size_t at = std::size_t(bag_scroll_ + i);
        fill(out, pad - 2, y, materials_w - 2 * pad + 4, material_row_h - 2, slot_bg);
        if (at >= bag.size()) continue;
        const auto [index, item] = bag[at];
        if (const auto* icon = ctx.item_icon ? ctx.item_icon(item->item_id) : nullptr) blit(out, *icon, pad + 1, y + 1);
        const auto chosen = chosen_.contains(index) ? chosen_.at(index) : 0;
        std::string name = ctx.name(item->item_id);
        if (item->refine) name = "+" + std::to_string(item->refine) + " " + name;
        materials_.label(ctx.text, pad + 32, y + 6, name, white);
        materials_.label_right(ctx.text, materials_w - pad - 4, y + 6, std::to_string(item->amount - chosen), dim);
        materials_.area(pad - 2, y, materials_w - 2 * pad + 4, material_row_h - 2, bag_row, index);
        materials_spots_.add(pad - 2, y, materials_w - 2 * pad + 4, material_row_h - 2, item_tooltip::source_of(*item));
    }
    y += 6;
    materials_.label(ctx.text, pad, y, "材料（點一下取回一個）", dim, 12);
    y += 20;
    int i = 0;
    for (const auto& [index, amount] : chosen_) {
        if (i++ >= chosen_rows) break;
        fill(out, pad - 2, y, materials_w - 2 * pad + 4, material_row_h - 2, row_on);
        const auto* item = ctx.item_at(index);
        if (item) {
            if (const auto* icon = ctx.item_icon ? ctx.item_icon(item->item_id) : nullptr) blit(out, *icon, pad + 1, y + 1);
            materials_.label(ctx.text, pad + 32, y + 6, ctx.name(item->item_id), white);
            materials_spots_.add(pad - 2, y, materials_w - 2 * pad + 4, material_row_h - 2,
                                 item_tooltip::source_of(*item));
        }
        materials_.label_right(ctx.text, materials_w - pad - 4, y + 6, "x" + std::to_string(amount), white);
        materials_.area(pad - 2, y, materials_w - 2 * pad + 4, material_row_h - 2, material_row, index);
        y += material_row_h;
    }
    materials_.button(ctx.text, materials_w - pad - 160, h - 32, 76, 24, "確定", materials_ok, 0, !chosen_.empty());
    materials_.button(ctx.text, materials_w - pad - 80, h - 32, 76, 24, "取消", materials_cancel);
}
