// GameWindows members added by ui-polish (game_windows.hpp, "ui-polish").
#include "ui/game_windows.hpp"
#include "windows/partials_data.hpp"

#include <cmath>
#include <iostream>

bool GameWindows::bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx) {
    // The windows on top first, as GameWindows::draw stacks them
    // (refactor stage C: module_order().bag_drop: partials, shop_enchant,
    // equip_misc, mail_refine).
    for (const auto* module : client::module_order().bag_drop) {
        if (module->bag_drop(*this, index, x, y, ctx)) return true;
    }
    return contains(x, y);
}

std::vector<ui_polish::ShownWindow> GameWindows::shown_windows() {
    std::vector<ui_polish::ShownWindow> out;
    for (const auto& [name, place] : placements()) {
        // The shortcut settings are a dialog: they start closed.
        if (name != "ShortCutOption") out.push_back({name, &place->visible});
    }
    return out;
}

bool GameWindows::polish_mouse_down(float x, float y, const WindowContext& ctx) {
    if (!basic_menu.panel.contains(x, y)) return false;
    const auto hot = basic_menu.panel.hot_at(x, y);
    if (!hot) return true;
    if (hot->action == BasicInfoMenu::fold) {
        basic_menu.open = !basic_menu.open;
        ++settings.version; // main.cpp saves the preferences
        return true;
    }
    if (hot->action != BasicInfoMenu::press) return true;
    const int button = hot->arg;
    std::cerr << "basic info menu: " << BasicInfoMenu::label(button) << '\n';
    // BasicInfoCommon.js dispatchButton. The windows main.cpp owns toggle
    // through their shortcut (the current binding, so it survives
    // KeyBindings::translate); the others open here.
    if (const std::string control = BasicInfoMenu::control(button); !control.empty()) {
        if (const auto combo = bindings.current(std::string_view(control))) {
            // review full U7: a binding cleared to N/A has no key to push;
            // BasicInfoCommon.js dispatchButton toggles the window anyway,
            // so press its initial combination past KeyBindings::translate.
            if (combo->key) ui_polish::push_key(*combo);
            else if (const auto i = KeyBindings::find(control)) ui_polish::push_untranslated_key(KeyBindings::defs()[*i].init);
        }
        return true;
    }
    switch (button) {
    case BasicInfoMenu::quest: toggle(quest_id, ctx.data); break;
    case BasicInfoMenu::map: world_info.open("worldmap"); break;
    case BasicInfoMenu::navigation: world_info.open("navi"); break;
    case BasicInfoMenu::option: equip_misc.toggle_escape(); break; // Escape.ui.toggle()
    case BasicInfoMenu::bank: world_info.open("bank"); break;
    case BasicInfoMenu::mail: mail_refine.command("/mail"); break; // Rodex.toggle()
    case BasicInfoMenu::achievement: world_info.open("achievement"); break;
    case BasicInfoMenu::attendance: world_info.open("attendance"); break;
    case BasicInfoMenu::repute: world_info.open("reputation"); break;
    default: break;
    }
    return true;
}

void GameWindows::polish_after_click(const WindowContext& ctx) {
    auto& info = partials.item_info();
    const auto request = info.take_request();
    if (request == ItemInfoWindow::Request::preview) {
        // ItemInfo.js toggleItemPreview: ItemPreview beside the information.
        equip_misc.toggle_preview(info.item(), info.panel.place.x + float(info.panel.width()) + 4, info.panel.place.y);
    } else if (request == ItemInfoWindow::Request::read) {
        equip_misc.open_book(info.item().item_id, ctx);
    }
}

void GameWindows::polish_draw(const WindowContext& ctx,
                              const std::function<void(const ro::RasterImage&, float, float)>& put) {
    if (!hint_filter_installed_) {
        // Window title hints follow custom shortcuts (ui_polish::translate_hint).
        ui_polish::install_hint_filter(&bindings);
        hint_filter_installed_ = true;
    }
    auto& info = partials.item_info();
    if (!info.can_preview) {
        info.can_preview = [this](const ro::protocol::InventoryItem& item) {
            return last_ctx_ && EquipMiscWindows::can_preview(item, *last_ctx_);
        };
        info.has_book = [this](const ro::protocol::InventoryItem& item) {
            return last_ctx_ && last_ctx_->equip_misc && last_ctx_->equip_misc->files &&
                   item.type == ro::protocol::it_etc && BookWindow::has_book(*last_ctx_->equip_misc->files, item.item_id);
        };
    }
    if (!partials.play_sound) {
        partials.play_sound = [this](const std::string& name) {
            if (play_sound) play_sound(name);
        };
    }
    if (ctx.partials) {
        // WhisperBox.preferences (settings window, ui-polish).
        ctx.partials->open_stranger = settings.open1to1_stranger;
        ctx.partials->open_friend = settings.open1to1_friend;
        ctx.partials->alarm = settings.alarm1to1;
    }
    if (basic_info_box.w > 0 && ctx.data) {
        basic_menu.refresh(ctx.text, float(basic_info_box.x), float(basic_info_box.y), basic_info_box.w, basic_info_box.h);
        put(basic_menu.panel.image(), std::round(basic_menu.panel.place.x), std::round(basic_menu.panel.place.y));
    } else {
        basic_menu.panel.place.visible = false;
    }
}
