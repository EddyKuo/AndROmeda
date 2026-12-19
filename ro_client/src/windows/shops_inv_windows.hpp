#pragma once

#include "windows/item_tooltip.hpp"
#include "windows/shops_inv_data.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <vector>

// shops-inv: the market / barter / point shop window (roBrowserLegacy
// NpcStore.js), the inventory expansion question (InventoryCommon.js
// onRequestInventoryExpandResult's prompt) and the material list
// (ItemListWindowSelection.js + ConvertItems.js). The server state lives in
// ShopsInvData; GameWindows forwards events here (lines marked "shops_inv").
// The look is this project's own.
class ShopsInvWindows {
public:
    // The server state (main.cpp sets it every frame; null offline).
    ShopsInvData* data = nullptr;

    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    bool wheel(float x, float y, float dy);
    [[nodiscard]] bool contains(float x, float y) const;
    // shoptip56: the item under a screen point in the top window there (a
    // store row, one of its materials, a purchase result row, a material
    // list row), for the item tooltip; nothing over buttons and blank parts.
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const;
    void draw(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);

    // --ui-test: names "store", "expand", "materials" (click NAME ACTION [ARG]).
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;

    // Store buttons: minus / plus / plus10 take the row as arg.
    enum StoreAction { minus = 1, plus, plus10, buy, close_store, result_ok };
    enum ExpandAction { expand_yes = 1, expand_no };
    // Materials: bag_row / material_row take the bag index as arg.
    enum MaterialAction { bag_row = 1, material_row, materials_ok, materials_cancel };

private:
    enum Id { store_id, expand_id, materials_id, count };
    ui::Panel& panel(int id);
    [[nodiscard]] const ui::Panel& panel(int id) const { return const_cast<ShopsInvWindows*>(this)->panel(id); }
    void raise(int id);
    void close(int id);
    void on_hot(int id, const ui::Hot& hot);
    void follow_server();
    void draw_store(const WindowContext& ctx);
    void draw_expand(const WindowContext& ctx);
    void draw_materials(const WindowContext& ctx);
    void centre(ui::Panel& p, int w, int h);

    ui::Panel store_, expand_, materials_;
    item_tooltip::Spots store_spots_, materials_spots_; // shoptip56: window coordinates
    std::vector<int> order_{materials_id, store_id, expand_id};
    unsigned store_seen_ = ~0u, expand_seen_ = ~0u, materials_seen_ = ~0u;
    bool dirty_ = true;
    int store_scroll_ = 0, bag_scroll_ = 0;
    std::map<std::uint16_t, std::uint16_t> chosen_; // bag index -> amount (ConvertItems.material)
    unsigned bag_seen_ = ~0u;
    int screen_w_ = 1280, screen_h_ = 800;
};
