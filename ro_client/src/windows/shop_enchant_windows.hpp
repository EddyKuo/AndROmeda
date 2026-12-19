#pragma once

#include "windows/cart_windows.hpp"
#include "windows/cash_shop_window.hpp"
#include "windows/enchant_window.hpp"
#include "windows/laphine_window.hpp"
#include "ui/window_context.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <string>
#include <vector>

// The cash shop, roulette, enchant, enchant grade, item reform, Laphine,
// cart and guild dialog windows, kept apart from GameWindows so that class
// only forwards to this one (game_windows.cpp, lines marked "shop_enchant").
class ShopEnchantWindows {
public:
    // "/cashshop", "/roulette", "/changecart", "/vendreport", "/guildcreate",
    // "/guildbreak" (this client's own commands).
    bool command(const std::string& line);
    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return cash_.typing() || guild_.typing(); }
    void text_input(const std::string& utf8);
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    // bugfix 3: the window width in logical pixels, every frame (render_windows.cpp).
    void set_screen_width(int screen_w) { screen_w_ = screen_w; }
    [[nodiscard]] bool contains(float x, float y) const;
    // shoptip56: the item under a screen point when the cash shop is the top
    // of these windows there, for the item tooltip.
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const;
    void draw(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);
    // The cash shop / roulette buttons (ShopIcons), drawn and clicked apart
    // from the windows: under main.cpp's windows and last for clicks
    // (game_windows.cpp draw_under; ui-partials).
    void draw_icons(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);
    bool icons_mouse_down(float x, float y, const WindowContext& ctx);
    [[nodiscard]] bool icons_contain(float x, float y) const { return panel(icons_id).contains(x, y); }
    // A double-click on a bag item while one of the item windows is open.
    bool bag_double_click(std::uint16_t index, const WindowContext& ctx);

    // --ui-test helpers: window names "cashshop", "shopicons", "roulette",
    // "enchant", "grade", "reform", "laphine", "laphineupg", "changecart",
    // "cartdeco", "vendreport", "guildcomp".
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;
    void open(const std::string& name) { command("/" + name); }
    void enter();
    void backspace();
    void bag_item(std::uint32_t item_id) { bag_test_ = item_id; }

private:
    enum Id {
        icons_id, cash_id, roulette_id, enchant_id, grade_id, reform_id, synthesis_id, upgrade_id, change_cart_id,
        cart_deco_id, vend_report_id, guild_id, count
    };
    ui::Panel& panel(int id);
    [[nodiscard]] const ui::Panel& panel(int id) const { return const_cast<ShopEnchantWindows*>(this)->panel(id); }
    void raise(int id);
    void close(int id, const WindowContext& ctx);
    void on_hot(int id, const ui::Hot& hot, const WindowContext& ctx);

    ShopIcons icons_;
    CashShopWindow cash_;
    RouletteWindow roulette_;
    EnchantWindow enchant_;
    EnchantGradeWindow grade_;
    ItemReformWindow reform_;
    LaphineSysWindow synthesis_;
    LaphineUpgWindow upgrade_;
    ChangeCartWindow change_cart_;
    CartDecorationWindow cart_deco_;
    VendingReportWindow vend_report_;
    GuildCompanionWindow guild_;
    std::vector<int> order_{icons_id,     cash_id,        roulette_id,  enchant_id,     grade_id, reform_id,
                            synthesis_id, upgrade_id,     change_cart_id, cart_deco_id, vend_report_id, guild_id};
    std::array<bool, count> was_visible_{};
    std::optional<WindowContext> last_ctx_;
    int screen_w_ = 1024;
    std::uint32_t bag_test_ = 0;
    bool want_change_cart_ = false;
};
