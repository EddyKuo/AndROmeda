#include "windows/shop_enchant_windows.hpp"

#include <algorithm>
#include <cmath>
#include <map>

namespace {
const std::map<std::string, int>& names() {
    static const std::map<std::string, int> out{
        {"shopicons", 0}, {"cashshop", 1},   {"roulette", 2},   {"enchant", 3},    {"grade", 4},     {"reform", 5},
        {"laphine", 6},   {"laphineupg", 7}, {"changecart", 8}, {"cartdeco", 9},   {"vendreport", 10}, {"guildcomp", 11}};
    return out;
}
} // namespace

ui::Panel& ShopEnchantWindows::panel(int id) {
    switch (id) {
    case icons_id: return icons_.panel;
    case cash_id: return cash_.panel;
    case roulette_id: return roulette_.panel;
    case enchant_id: return enchant_.panel;
    case grade_id: return grade_.panel;
    case reform_id: return reform_.panel;
    case synthesis_id: return synthesis_.panel;
    case upgrade_id: return upgrade_.panel;
    case change_cart_id: return change_cart_.panel;
    case cart_deco_id: return cart_deco_.panel;
    case vend_report_id: return vend_report_.panel;
    default: return guild_.panel;
    }
}

void ShopEnchantWindows::raise(int id) {
    std::erase(order_, id);
    order_.push_back(id);
}

bool ShopEnchantWindows::command(const std::string& line) {
    auto* data = last_ctx_ ? last_ctx_->shop : nullptr;
    if (line == "/cashshop") {
        // CashShopIcon onClick: close when shown, else ask the server.
        if (data && data->cash.open && last_ctx_) cash_.close(*last_ctx_);
        else if (data) data->cash_open(0);
        return true;
    }
    if (line == "/roulette") {
        if (data && data->roulette.open && last_ctx_) roulette_.close(*last_ctx_);
        else if (data) data->roulette_open();
        return true;
    }
    if (line == "/changecart") {
        want_change_cart_ = true; // opened on the next draw (needs the context)
        return true;
    }
    if (line == "/vendreport") {
        vend_report_.toggle();
        if (vend_report_.panel.place.visible) raise(vend_report_id);
        return true;
    }
    if (line == "/guildcreate" || line == "/guildbreak") {
        guild_.open(line == "/guildbreak" ? GuildCompanionWindow::Mode::disband : GuildCompanionWindow::Mode::companion);
        raise(guild_id);
        return true;
    }
    return false;
}

void ShopEnchantWindows::close(int id, const WindowContext& ctx) {
    switch (id) {
    case cash_id: cash_.close(ctx); break;
    case roulette_id: roulette_.close(ctx); break;
    case enchant_id: enchant_.close(ctx); break;
    case grade_id: grade_.close(ctx); break;
    case reform_id: reform_.close(ctx); break;
    case synthesis_id: synthesis_.close(ctx); break;
    case upgrade_id: upgrade_.close(ctx); break;
    case change_cart_id: change_cart_.on_hot({{}, ui::Panel::close, 0}, ctx); break;
    case cart_deco_id: cart_deco_.on_hot({{}, ui::Panel::close, 0}, ctx); break;
    case vend_report_id: vend_report_.on_hot({{}, ui::Panel::close, 0}, ctx); break;
    case guild_id: guild_.on_hot({{}, ui::Panel::close, 0}, ctx); break;
    default: break;
    }
}

bool ShopEnchantWindows::key(SDL_Keycode key, SDL_Keymod, const WindowContext& ctx) {
    if (typing()) {
        if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
            if (cash_.typing()) cash_.enter(ctx);
            else guild_.enter(ctx);
        } else if (key == SDLK_ESCAPE) {
            cash_.stop_typing();
            guild_.stop_typing();
        } else if (key == SDLK_BACKSPACE) {
            if (cash_.typing()) cash_.backspace();
            else guild_.backspace();
        }
        return true;
    }
    if (key == SDLK_ESCAPE) {
        // Esc closes the top window of these (CashShop.js, Enchant.js onKeyDown).
        for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
            if (*it == icons_id || !panel(*it).place.visible) continue;
            close(*it, ctx);
            return true;
        }
    }
    return false;
}

void ShopEnchantWindows::text_input(const std::string& utf8) {
    if (cash_.typing()) cash_.type(utf8);
    else if (guild_.typing()) guild_.type(utf8);
}

bool ShopEnchantWindows::contains(float x, float y) const {
    for (int id = 0; id < count; ++id) {
        if (id != icons_id && panel(id).contains(x, y)) return true; // icons: icons_contain
    }
    return false;
}

void ShopEnchantWindows::on_hot(int id, const ui::Hot& hot, const WindowContext& ctx) {
    switch (id) {
    case icons_id:
        command(hot.action == ShopIcons::cash ? "/cashshop" : "/roulette");
        break;
    case cash_id: cash_.on_hot(hot, ctx); break;
    case roulette_id: roulette_.on_hot(hot, ctx); break;
    case enchant_id: enchant_.on_hot(hot, ctx); break;
    case grade_id: grade_.on_hot(hot, ctx); break;
    case reform_id: reform_.on_hot(hot, ctx); break;
    case synthesis_id: synthesis_.on_hot(hot, ctx); break;
    case upgrade_id: upgrade_.on_hot(hot, ctx); break;
    case change_cart_id: change_cart_.on_hot(hot, ctx); break;
    case cart_deco_id: cart_deco_.on_hot(hot, ctx); break;
    case vend_report_id: vend_report_.on_hot(hot, ctx); break;
    case guild_id: guild_.on_hot(hot, ctx); break;
    default: break;
    }
}

bool ShopEnchantWindows::mouse_down(float x, float y, int, const WindowContext& ctx) {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        auto& p = panel(id);
        if (id == icons_id || !p.contains(x, y)) continue; // icons: icons_mouse_down
        raise(id);
        const auto hot = p.hot_at(x, y);
        if (id != cash_id) cash_.stop_typing();
        if (id != guild_id) guild_.stop_typing();
        if (!hot) {
            cash_.stop_typing();
            guild_.stop_typing();
            if (id != icons_id) p.place.start_drag(x, y, p.width());
            return true;
        }
        on_hot(id, *hot, ctx);
        return true;
    }
    return false;
}

void ShopEnchantWindows::mouse_up() {
    for (int id = 0; id < count; ++id) panel(id).place.dragging = false;
}

void ShopEnchantWindows::mouse_move(float x, float y, int screen_w, int screen_h) {
    screen_w_ = screen_w;
    for (int id = 0; id < count; ++id) {
        auto& p = panel(id);
        p.place.drag_to(x, y, p.width(), p.height(), screen_w, screen_h);
    }
}

bool ShopEnchantWindows::bag_double_click(std::uint16_t index, const WindowContext& ctx) {
    if (!ctx.shop) return false;
    // InventoryCommon.js: Refine, then EnchantGrade, then Enchant; this
    // client also routes to the reform and Laphine windows when open.
    // The top one of them takes it.
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        const int id = *it;
        if (!panel(id).place.visible) continue;
        bool taken = false;
        switch (id) {
        case grade_id: taken = grade_.offer(index, ctx); break;
        case enchant_id: taken = enchant_.offer(index, ctx); break;
        case reform_id: taken = reform_.offer(index, ctx); break;
        case synthesis_id: taken = synthesis_.offer(index, ctx); break;
        case upgrade_id: taken = upgrade_.offer(index, ctx); break;
        default: continue;
        }
        if (taken) {
            raise(id);
            return true;
        }
    }
    return false;
}

std::optional<item_tooltip::Source> ShopEnchantWindows::item_at(float x, float y) const {
    for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
        if (*it == icons_id || !panel(*it).contains(x, y)) continue;
        return *it == cash_id ? cash_.item_at(x, y) : panel(*it).item_at(x, y);
    }
    return std::nullopt;
}

void ShopEnchantWindows::draw(const WindowContext& ctx,
                              const std::function<void(const ro::RasterImage&, float, float)>& put) {
    last_ctx_.reset();
    last_ctx_.emplace(ctx);
    if (!ctx.shop) return;
    if (want_change_cart_) {
        want_change_cart_ = false;
        change_cart_.open(ctx);
    }
    if (bag_test_ && ctx.inventory) {
        for (const auto& [index, item] : *ctx.inventory) {
            if (item.item_id == bag_test_ && !item.wear_state) {
                bag_double_click(index, ctx);
                break;
            }
        }
        bag_test_ = 0;
    }
    cash_.refresh(ctx);
    roulette_.refresh(ctx);
    enchant_.refresh(ctx);
    grade_.refresh(ctx);
    reform_.refresh(ctx);
    synthesis_.refresh(ctx);
    upgrade_.refresh(ctx);
    change_cart_.refresh(ctx);
    cart_deco_.refresh(ctx);
    vend_report_.refresh(ctx);
    guild_.refresh(ctx);
    for (int id = 0; id < count; ++id) {
        const bool visible = panel(id).place.visible;
        if (visible && !was_visible_[std::size_t(id)] && id != icons_id) raise(id);
        was_visible_[std::size_t(id)] = visible;
    }
    for (const int id : order_) {
        auto& p = panel(id);
        if (id == icons_id || !p.place.visible || !p.width()) continue; // icons: draw_icons
        put(p.image(), std::round(p.place.x), std::round(p.place.y));
    }
}

void ShopEnchantWindows::draw_icons(const WindowContext& ctx,
                                    const std::function<void(const ro::RasterImage&, float, float)>& put) {
    if (!ctx.shop) return;
    icons_.refresh(ctx, screen_w_);
    auto& p = panel(icons_id);
    if (p.place.visible && p.width()) put(p.image(), std::round(p.place.x), std::round(p.place.y));
}

bool ShopEnchantWindows::icons_mouse_down(float x, float y, const WindowContext& ctx) {
    auto& p = panel(icons_id);
    if (!p.contains(x, y)) return false;
    if (const auto hot = p.hot_at(x, y)) on_hot(icons_id, *hot, ctx);
    return true;
}

bool ShopEnchantWindows::knows(const std::string& name) const { return names().contains(name); }

std::optional<std::array<float, 2>> ShopEnchantWindows::centre_of(const std::string& name, int action, int arg) const {
    const auto found = names().find(name);
    if (found == names().end()) return std::nullopt;
    const auto& p = panel(found->second);
    if (!p.place.visible) return std::nullopt;
    return p.centre_of(action, arg);
}

void ShopEnchantWindows::enter() {
    if (!last_ctx_) return;
    if (cash_.typing()) cash_.enter(*last_ctx_);
    else if (guild_.typing()) guild_.enter(*last_ctx_);
}

void ShopEnchantWindows::backspace() {
    if (cash_.typing()) cash_.backspace();
    else if (guild_.typing()) guild_.backspace();
}
