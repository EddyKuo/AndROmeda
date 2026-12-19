#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/item_tooltip.hpp"

#include <chrono>
#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// The cash shop the server opens with ZC_SE_CASHSHOP_OPEN, after
// roBrowserLegacy src/UI/Components/CashShop/CashShop.js: nine tabs of the
// list the server sent (ZC_ACK_SCHEDULER_CASHITEM), 9 items a page, a name
// search over every tab, a cart of at most 8 lines of 1..99 each, the free
// (Kafra) points to spend, and one CZ_SE_PC_BUY_CASHITEM_LIST for the cart.
// The look is this project's own (no banner, no item pictures).
class CashShopWindow {
public:
    enum Action {
        tab = 1, add, page_first, page_prev, page_next, page_last, search_field, search_go, minus, plus, remove,
        kafra_field, buy, confirm, cancel
    };
    ui::Panel panel;
    CashShopWindow() { panel.place = {false, 120, 80}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    void close(const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return typing_ != 0; }
    void stop_typing() { typing_ = 0, ++state_; }
    void type(const std::string& utf8);
    void backspace();
    void enter(const WindowContext& ctx);
    // shoptip56: the item card or cart line under a screen point, for the
    // item tooltip (not its buttons).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const {
        if (!panel.contains(x, y)) return std::nullopt;
        return spots_.at(x - panel.place.x, y - panel.place.y);
    }

private:
    struct Entry {
        std::uint32_t item = 0, price = 0;
        std::uint16_t tab = 0;
    };
    struct Line {
        std::uint32_t item = 0, price = 0, amount = 0;
        std::uint16_t tab = 0;
    };
    [[nodiscard]] std::vector<Entry> shown(const WindowContext& ctx) const;
    void say(const std::string& text, ro::Rgba color);

    int tab_ = 0;          // 0..8, 9 = search results
    int page_ = 0;
    std::string search_, kafra_text_;
    int typing_ = 0;       // 1 search, 2 kafra points
    std::vector<Line> cart_;
    bool confirming_ = false;
    bool waiting_ = false; // purchase sent, no result yet
    std::size_t results_seen_ = 0;
    std::string message_;
    ro::Rgba message_color_{};
    unsigned state_ = 0, seen_ = ~0u;
    std::uint64_t drawn_ = ~0ull;
    bool was_open_ = false;
    item_tooltip::Spots spots_; // shoptip56: window coordinates
};

// The roulette (rathena clif_roulette_*; roBrowserLegacy
// src/UI/Components/Roulette/Roulette.js draws N slots on a circle and never
// asks for the item list): the 7 rows of ZC_ACK_ROULETTE_INFO (row i holds
// 9 - i items), the coins, spin (CZ_REQ_GENERATE_ROULETTE), and take the
// prize (CZ_RECV_ROULETTE_ITEM). A highlight runs along the row while the
// server's wait after a spin lasts (rathena: max(1, 6 - row) seconds).
class RouletteWindow {
public:
    enum Action { spin = 1, claim };
    ui::Panel panel;
    RouletteWindow() { panel.place = {false, 260, 120}; }
    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    void close(const WindowContext& ctx);

private:
    using Clock = std::chrono::steady_clock;
    [[nodiscard]] bool spinning() const { return spin_until_ && Clock::now() < *spin_until_; }
    unsigned seen_ = ~0u, spin_seen_ = 0;
    std::optional<Clock::time_point> spin_until_;
    std::uint64_t drawn_ = ~0ull;
};

// The two buttons at the top right that open the cash shop
// (CashShopIcon.js) and the roulette (Roulette.js icon).
class ShopIcons {
public:
    enum Action { cash = 1, roulette };
    ui::Panel panel;
    ShopIcons() { panel.place = {false, 0, 0}; }
    void refresh(const WindowContext& ctx, int screen_w);

private:
    bool drawn_ = false;
};
