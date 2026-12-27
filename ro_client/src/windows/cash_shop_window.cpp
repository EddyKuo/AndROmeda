#include "windows/cash_shop_window.hpp"
#include "ui/minimap_column.hpp"

#include "windows/shop_ui_common.hpp"

#include <algorithm>
#include <cctype>

using namespace ui;
using namespace shop_ui;

namespace {
constexpr int window_w = 720, grid_w = 516, card_w = 168, card_h = 62, per_page = 9;
constexpr int max_lines = 8, max_amount = 99; // CashShop.js: 8 cart lines, 1..99 each
// CashShop.html tab tooltips (data-index 0..8), rathena CASHSHOP_TAB_* order.
// Tab 8: CashShop.html says "Account Limited", rathena calls it CASHSHOP_TAB_SALE
// (rathena/src/map/cashshop.hpp) and puts the sale items there; the user chose
// the rathena name.
constexpr const char* tab_names[]{"新品", "熱門", "限時", "租借", "永久", "卷軸", "消耗品", "其他", "特賣"};

std::string lower(std::string s) {
    for (auto& c : s) c = char(std::tolower(static_cast<unsigned char>(c)));
    return s;
}
} // namespace

std::vector<CashShopWindow::Entry> CashShopWindow::shown(const WindowContext& ctx) const {
    std::vector<Entry> out;
    if (!ctx.shop) return out;
    const auto& tabs = ctx.shop->cash.tabs;
    if (tab_ < 9) {
        for (const auto& it : tabs[std::size_t(tab_)]) out.push_back({it.item, it.price, std::uint16_t(tab_)});
        return out;
    }
    // CashShop.js search: case-insensitive substring of the name, all tabs.
    const auto key = lower(search_);
    for (std::size_t t = 0; t < tabs.size(); ++t) {
        for (const auto& it : tabs[t]) {
            if (!key.empty() && lower(ctx.name(it.item)).find(key) != std::string::npos) {
                out.push_back({it.item, it.price, std::uint16_t(t)});
            }
        }
    }
    return out;
}

void CashShopWindow::say(const std::string& text, ro::Rgba color) {
    message_ = text;
    message_color_ = color;
    ++state_;
}

void CashShopWindow::close(const WindowContext& ctx) {
    // CashShop onClose / Esc: CZ_CASH_SHOP_CLOSE, no answer expected.
    if (ctx.shop && ctx.shop->cash.open) ctx.shop->cash_close();
    panel.place.visible = false;
    typing_ = 0;
    confirming_ = false;
}

void CashShopWindow::type(const std::string& utf8) {
    if (typing_ == 1) {
        if (search_.size() < 40) search_ += utf8;
    } else if (typing_ == 2) {
        confirming_ = false; // review client#39: the points changed, ask again
        for (const char c : utf8) {
            if (std::isdigit(static_cast<unsigned char>(c)) && kafra_text_.size() < 9) kafra_text_ += c;
        }
    }
    ++state_;
}

void CashShopWindow::backspace() {
    if (typing_ == 2) confirming_ = false; // review client#39
    auto& s = typing_ == 1 ? search_ : kafra_text_;
    while (!s.empty() && (static_cast<unsigned char>(s.back()) & 0xc0) == 0x80) s.pop_back();
    if (!s.empty()) s.pop_back();
    ++state_;
}

void CashShopWindow::enter(const WindowContext& ctx) {
    const int was = typing_;
    typing_ = 0;
    if (was == 1) on_hot({{}, search_go, 0}, ctx);
    ++state_;
}

void CashShopWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    auto& cash = ctx.shop->cash;
    if (seen_ != ctx.shop->cash_version) {
        seen_ = ctx.shop->cash_version;
        if (cash.open && !was_open_) {
            // A fresh window (CashShop.append): first tab, empty message.
            tab_ = 0, page_ = 0, message_.clear(), confirming_ = false, waiting_ = false;
            results_seen_ = 0;
        }
        was_open_ = cash.open;
        panel.place.visible = cash.open;
        if (cash.results.size() > results_seen_) {
            // setSuccessCashShopUpdate: 0 success, 2 not enough points,
            // 4 overweight, others failed (rathena CASHSHOP_RESULT_*).
            const auto& r = cash.results.back();
            results_seen_ = cash.results.size();
            waiting_ = false;
            if (r.code == 0) {
                if (!cart_.empty()) say("購買成功", good);
                cart_.clear();
                kafra_text_.clear();
            } else {
                static constexpr const char* why[]{"",           "系統錯誤",       "點數不足",     "沒有這個商品",
                                                   "超過負重",   "背包已滿",       "交易中無法購買", "超過可購買總數",
                                                   "部分商品購買失敗", "符文數量已滿", "超過單項可購買數量", "未知錯誤",
                                                   "伺服器忙碌中"};
                say(std::string("購買失敗：") + (r.code < 13 ? why[r.code] : "未知錯誤"), shop_ui::red);
            }
        }
        if (cash.results.empty()) results_seen_ = 0;
        ++state_;
    }
    if (!cash.open) {
        panel.place.visible = false;
        return;
    }
    // review client#38: the cache check first; the search over every tab
    // (shown) only runs for a drawing. Tab, page, search text and the
    // server's lists all bump state_.
    std::uint64_t sig = state_ * 1000003ull + cash.cash * 31ull + cash.kafra;
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;
    spots_.clear();
    const auto list = shown(ctx);
    const int pages = std::max<int>(1, int((list.size() + per_page - 1) / per_page));
    page_ = std::clamp(page_, 0, pages - 1);

    // Footer below the cart's 8 lines and total.
    const int h = title_h + 8 + 26 + 28 + 3 * (card_h + 6) + 28 + 94;
    auto& out = panel.begin(ctx.text, window_w, h, "現金商城", "Esc 關閉");
    int y = title_h + 6;
    // Tabs (CashShop.html .tab buttons).
    const int tw = (grid_w - pad) / 9;
    for (int t = 0; t < 9; ++t) {
        panel.button(ctx.text, pad + t * tw, y, tw - 2, 22, tab_names[t], tab, t, true, tab_ == t);
    }
    y += 26;
    // Search (CashShop.js onSearch).
    panel.field(ctx.text, pad, y, 180, search_, typing_ == 1, search_field);
    panel.button(ctx.text, pad + 186, y, 56, 20, "搜尋", search_go);
    if (tab_ == 9) panel.label(ctx.text, pad + 250, y + 2, "搜尋結果 " + std::to_string(list.size()) + " 項", gold, 12);
    y += 28;
    // Items, 3 x 3 (renderItems: name, price, add).
    const int top = y;
    if (list.empty()) {
        panel.label(ctx.text, pad + 8, y + 8,
                    tab_ == 9 ? "沒有符合的商品" : "這個分頁沒有商品（伺服器 item_cash.yml 沒有設定）", dim);
    }
    for (int i = 0; i < per_page; ++i) {
        const std::size_t at = std::size_t(page_ * per_page + i);
        if (at >= list.size()) break;
        const auto& e = list[at];
        const int cx = pad + (i % 3) * (card_w + 6), cy = top + (i / 3) * (card_h + 6);
        fill(out, cx, cy, card_w, card_h, slot_bg);
        frame(out, cx, cy, card_w, card_h, slot_edge);
        icon_box(panel, ctx, e.item, cx + 4, cy + 4);
        panel.label(ctx.text, cx + 36, cy + 4, fit(ctx.text, ctx.name(e.item), card_w - 40, 12), white, 12);
        std::string price = grouped(e.price) + " 點";
        if (const auto sale = ctx.shop->cash.sales.find(e.item); sale != ctx.shop->cash.sales.end() && e.tab == 8) {
            price += "（剩 " + std::to_string(sale->second.amount) + "）";
        }
        panel.label(ctx.text, cx + 36, cy + 22, price, gold, 12);
        panel.button(ctx.text, cx + card_w - 50, cy + card_h - 24, 46, 20, "加入", add, int(at));
        // shoptip56: the card left of its button shows the item's tooltip
        // (CashShop.js only hovers the tabs, lines 227-246; this client's own, as in the bag).
        item_tooltip::Source item;
        item.item_id = e.item;
        spots_.add(cx, cy, card_w - 54, card_h, item);
    }
    y = top + 3 * (card_h + 6);
    // Pages (first / prev / cur/total / next / last).
    panel.button(ctx.text, pad, y, 30, 20, "|<", page_first, 0, page_ > 0);
    panel.button(ctx.text, pad + 34, y, 30, 20, "<", page_prev, 0, page_ > 0);
    panel.label(ctx.text, pad + 74, y + 3, std::to_string(page_ + 1) + " / " + std::to_string(pages), dim, 12);
    panel.button(ctx.text, pad + 120, y, 30, 20, ">", page_next, 0, page_ + 1 < pages);
    panel.button(ctx.text, pad + 154, y, 30, 20, ">|", page_last, 0, page_ + 1 < pages);

    // Cart (CashShop.js cart: +/-, delete, total).
    const int cx = grid_w + pad, cw = window_w - cx - pad;
    int cy = title_h + 6;
    panel.label(ctx.text, cx, cy, "購物車（" + std::to_string(cart_.size()) + " / 8）", white);
    cy += 22;
    long long total = 0;
    for (std::size_t i = 0; i < cart_.size(); ++i, cy += 34) {
        const auto& l = cart_[i];
        total += (long long)l.price * l.amount;
        fill(out, cx, cy, cw, 32, slot_bg);
        panel.label(ctx.text, cx + 4, cy + 2, fit(ctx.text, ctx.name(l.item), cw - 30, 12), white, 12);
        item_tooltip::Source line;
        line.item_id = l.item;
        line.amount = int(l.amount);
        spots_.add(cx, cy, cw - 24, 15, line); // the name line, left of "x"
        panel.button(ctx.text, cx + cw - 20, cy + 2, 16, 14, "x", remove, int(i));
        panel.button(ctx.text, cx + 4, cy + 16, 16, 14, "-", minus, int(i), l.amount > 1);
        panel.label(ctx.text, cx + 24, cy + 16, std::to_string(l.amount), white, 12);
        panel.button(ctx.text, cx + 44, cy + 16, 16, 14, "+", plus, int(i), l.amount < max_amount);
        panel.label_right(ctx.text, cx + cw - 4, cy + 17, grouped((long long)l.price * l.amount) + " 點", gold, 11);
    }
    cy = title_h + 6 + 22 + max_lines * 34 + 4;
    panel.label(ctx.text, cx, cy, "合計 " + grouped(total) + " 點", gold);
    // Points and the free points to use (.free_points input).
    y = h - 54;
    panel.label(ctx.text, pad, y + 2, "現金點數 " + grouped(ctx.shop->cash.cash), white);
    panel.label(ctx.text, pad + 170, y + 2, "免費點數 " + grouped(ctx.shop->cash.kafra), white);
    panel.label(ctx.text, pad + 340, y + 2, "使用免費點數", dim, 12);
    panel.field(ctx.text, pad + 420, y, 90, kafra_text_, typing_ == 2, kafra_field);
    if (confirming_) {
        panel.label(ctx.text, cx, y + 2, "確定購買？", gold, 12);
        panel.button(ctx.text, cx + 70, y, 50, 22, "確定", confirm);
        panel.button(ctx.text, cx + 126, y, 50, 22, "取消", cancel);
    } else {
        panel.button(ctx.text, window_w - pad - 90, y, 90, 22, waiting_ ? "購買中…" : "購買", buy, 0,
                     !cart_.empty() && !waiting_);
    }
    if (!message_.empty()) panel.label(ctx.text, pad, h - 26, message_, message_color_);
}

void CashShopWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    auto* data = ctx.shop;
    if (!data) return;
    if (hot.action != search_field && hot.action != kafra_field) typing_ = 0;
    switch (hot.action) {
    case tab:
        tab_ = hot.arg, page_ = 0;
        break;
    case page_first: page_ = 0; break;
    case page_prev: --page_; break;
    case page_next: ++page_; break;
    case page_last: page_ = 1 << 20; break;
    case search_field: typing_ = 1; break;
    case kafra_field: typing_ = 2; break;
    case search_go:
        if (!search_.empty()) tab_ = 9, page_ = 0;
        break;
    case add: {
        // addToCart: same item again adds one; at most 8 lines.
        const auto list = shown(ctx);
        if (std::size_t(hot.arg) >= list.size()) break;
        const auto& e = list[std::size_t(hot.arg)];
        auto found = std::find_if(cart_.begin(), cart_.end(),
                                  [&](const Line& l) { return l.item == e.item && l.tab == e.tab; });
        if (found != cart_.end()) {
            if (found->amount < max_amount) ++found->amount;
        } else if (cart_.size() >= max_lines) {
            say("購物車最多 8 項", shop_ui::red);
            break;
        } else {
            cart_.push_back({e.item, e.price, 1, e.tab});
        }
        message_.clear();
        confirming_ = false; // review client#39: the cart changed, ask again
        break;
    }
    case minus:
        if (std::size_t(hot.arg) < cart_.size() && cart_[std::size_t(hot.arg)].amount > 1) --cart_[std::size_t(hot.arg)].amount;
        confirming_ = false; // review client#39
        break;
    case plus:
        if (std::size_t(hot.arg) < cart_.size() && cart_[std::size_t(hot.arg)].amount < max_amount) {
            ++cart_[std::size_t(hot.arg)].amount;
        }
        confirming_ = false; // review client#39
        break;
    case remove:
        if (std::size_t(hot.arg) < cart_.size()) cart_.erase(cart_.begin() + hot.arg);
        confirming_ = false;
        break;
    case buy: {
        // onBuy: the free points must be 0..kafra points (CashShop.js 988);
        // this client also checks the total before asking.
        long long total = 0;
        for (const auto& l : cart_) total += (long long)l.price * l.amount;
        const long long kafra = kafra_text_.empty() ? 0 : std::stoll(kafra_text_);
        if (kafra > data->cash.kafra) {
            say("免費點數不夠", shop_ui::red);
            break;
        }
        if (kafra > total) {
            say("使用的免費點數超過合計", shop_ui::red);
            break;
        }
        if (total - kafra > data->cash.cash) {
            say("現金點數不足", shop_ui::red);
            break;
        }
        confirming_ = true;
        break;
    }
    case confirm: {
        std::vector<ShopEnchantData::BuyLine> lines;
        for (const auto& l : cart_) lines.push_back({l.item, l.amount, l.tab});
        const auto kafra = std::uint32_t(kafra_text_.empty() ? 0 : std::stoul(kafra_text_));
        data->cash_buy(lines, kafra);
        results_seen_ = 0;
        confirming_ = false;
        waiting_ = true;
        message_.clear();
        break;
    }
    case cancel: confirming_ = false; break;
    case Panel::close: close(ctx); break;
    default: break;
    }
    ++state_;
}

// --- roulette ------------------------------------------------------------------

void RouletteWindow::close(const WindowContext& ctx) {
    // Roulette.onClose: CZ_REQ_CLOSE_ROULETTE (rathena sends no answer).
    if (ctx.shop && ctx.shop->roulette.open) ctx.shop->roulette_close();
    panel.place.visible = false;
}

void RouletteWindow::refresh(const WindowContext& ctx) {
    if (!ctx.shop) return;
    const auto& r = ctx.shop->roulette;
    if (seen_ != ctx.shop->roulette_version) {
        seen_ = ctx.shop->roulette_version;
        panel.place.visible = r.open;
        if (r.spin && r.spin->serial != spin_seen_) {
            spin_seen_ = r.spin->serial;
            if (r.spin->result == 0 || r.spin->result == 3) {
                // rathena clif_parse_roulette_generate: roulette.tick =
                // now + max(1, 9 - stage - 3) s; earlier requests are dropped.
                const int wait = std::max(1, 6 - int(r.spin->step));
                spin_until_ = Clock::now() + std::chrono::milliseconds(wait * 1000 + 200);
            }
        }
        drawn_ = ~0ull;
    }
    if (!r.open) {
        panel.place.visible = false;
        return;
    }
    const bool rolling = spinning();
    const auto now_ms =
        std::chrono::duration_cast<std::chrono::milliseconds>(Clock::now().time_since_epoch()).count();
    const std::uint64_t sig = rolling ? std::uint64_t(now_ms / 120) : 1;
    if (drawn_ == sig && panel.width()) return;
    drawn_ = sig;

    constexpr int cell = 40, rows = 7, cols = 9;
    const int w = cols * (cell + 4) + 2 * pad, h = title_h + 8 + 40 + rows * (cell + 6) + 70;
    auto& out = panel.begin(ctx.text, w, h, "幸運輪盤", {});
    int y = title_h + 6;
    // Coins (gold / silver / bronze) and the bonus item.
    panel.label(ctx.text, pad, y, "金幣 " + std::to_string(r.gold) + "　銀幣 " + std::to_string(r.silver) + "　銅幣 " +
                                      std::to_string(r.bronze),
                white);
    if (r.bonus) panel.label(ctx.text, pad, y + 18, "加碼物品：" + ctx.name(r.bonus) + "（抽中數量加倍）", gold, 12);
    y += 40;
    if (r.grid.empty()) panel.label(ctx.text, pad, y, "讀取獎品中…", dim);
    for (const auto& s : r.grid) {
        if (s.row >= rows || s.pos >= cols) continue;
        const int n = cols - s.row; // row i holds 9 - i items (rathena MAX_ROULETTE_COLUMNS - i)
        const int x = pad + (cols - n) * (cell + 4) / 2 + s.pos * (cell + 4), cy = y + s.row * (cell + 6);
        bool on = false;
        if (r.spin && (r.spin->result == 0 || r.spin->result == 3) && s.row == r.spin->step) {
            on = rolling ? (now_ms / 120) % n == s.pos : s.pos == r.spin->idx;
        }
        const bool row_now = s.row == r.step;
        fill(out, x, cy, cell, cell, on ? row_on : slot_bg);
        frame(out, x, cy, cell, cell, on ? gold : row_now ? border : slot_edge);
        if (const auto* icon = ctx.item_icon ? ctx.item_icon(s.item) : nullptr) blit(out, *icon, x + 8, y + s.row * (cell + 6) + 4);
        panel.label_right(ctx.text, x + cell - 2, cy + cell - 14, std::to_string(s.count), white, 10);
        panel.item(x, cy, cell, cell, {.item_id = s.item});
    }
    y += rows * (cell + 6) + 4;
    std::string status;
    if (rolling) {
        status = "轉動中…";
    } else if (r.spin && r.spin->result == 0 && !r.claimed) {
        status = "抽中 " + ctx.name([&] {
            for (const auto& s : r.grid) {
                if (s.row == r.spin->step && s.pos == r.spin->idx) return s.item;
            }
            return std::uint32_t(0);
        }()) + "！可以領獎，或繼續轉下一排";
    } else if (r.spin && r.spin->result == 3 && !r.claimed) {
        status = "沒抽中（銘謝惠顧），請領取安慰獎";
    } else {
        status = "第 1 排用銅幣 1、第 3 排用銀幣 10、第 5 排用金幣 10 開始";
    }
    panel.label(ctx.text, pad, y, status, rolling ? gold : dim, 12);
    y += 22;
    const bool pending = r.spin && (r.spin->result == 0 || r.spin->result == 3) && !r.claimed;
    const bool losing = pending && r.spin->result == 3;
    panel.button(ctx.text, w / 2 - 110, y, 100, 24, "轉動", spin, 0, !rolling && !losing);
    panel.button(ctx.text, w / 2 + 10, y, 100, 24, "領獎", claim, 0, !rolling && pending);
}

void RouletteWindow::on_hot(const Hot& hot, const WindowContext& ctx) {
    if (!ctx.shop) return;
    switch (hot.action) {
    case spin:
        if (!spinning()) ctx.shop->roulette_spin();
        break;
    case claim:
        if (!spinning() && ctx.shop->roulette.spin) ctx.shop->roulette_claim(ctx.shop->roulette.spin->result == 3);
        break;
    case Panel::close: close(ctx); break;
    default: break;
    }
    drawn_ = ~0ull;
}

// --- icons -------------------------------------------------------------------

void ShopIcons::refresh(const WindowContext& ctx, int screen_w) {
    if (!ctx.shop) {
        panel.place.visible = false;
        return;
    }
    // CashShopIcon.css: top 17px, right 145px; the roulette icon sits below
    // (Roulette.css top 74px). This client puts both in the small button
    // column left of the minimap (gps: minimap_column.hpp), the GPS button
    // under them.
    namespace mc = minimap_column;
    const int second = mc::slot_y(mc::roulette_slot) - mc::slot_y(mc::cash_slot);
    panel.place.x = float(std::max(0, mc::left(screen_w)));
    panel.place.y = float(mc::slot_y(mc::cash_slot));
    panel.place.visible = true;
    mc::note("cash", panel.place.x, panel.place.y, false);
    mc::note("roulette", panel.place.x, panel.place.y + float(second), false);
    if (drawn_ && panel.width()) return;
    drawn_ = true;
    const int h = second + mc::button_h;
    auto& img = panel.begin(ctx.text, mc::button_w, h, {}, {});
    fill(img, 0, 0, mc::button_w, h, ro::Rgba{0, 0, 0, 0});
    mc::button(panel, ctx.text, 0, 0, "商城", cash);
    mc::button(panel, ctx.text, 0, second, "輪盤", roulette);
}
