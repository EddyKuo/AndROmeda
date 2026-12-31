// ClientApp::handle_events(): SDL keyboard, mouse and window events.
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/camera_tilt.hpp"
#include "app/client_app.hpp"
#include "app/client_game_api.hpp"
#include "plugins/plugin_keys.hpp"
#include "ui/window_stack.hpp" // ui-finish
#include "world/look_to.hpp" // sit-turn

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

void ClientApp::handle_events() {
    const auto& altitude = world.map->altitude; // as bound in the frame before the events

    // review client#10 / full A3: the NPC dialog waits for typed text or a number.
    const auto npc_input = [&] {
        return npc_window.place.visible &&
               (npc_window.wait() == NpcWindow::Wait::number || npc_window.wait() == NpcWindow::Wait::text);
    };
    // review client#23 / refactor-review P2: one owner for text and editing
    // keys (hotkeys::text_focus, the order text input always had).
    const auto focus = [&] {
        return hotkeys::text_focus(game_windows.typing(), chat.typing, amount_prompt.visible, npc_input());
    };
    // review client#23: stop the IME / text input only when no other box
    // still waits for text.
    const auto stop_text_input_if_idle = [&] {
        if (focus() == hotkeys::TextFocus::none) SDL_StopTextInput(window);
    };

    const auto type_text = [&](const char* utf8) {
        switch (focus()) {
        case hotkeys::TextFocus::game_windows: game_windows.text_input(utf8); break;
        case hotkeys::TextFocus::chat: chat.type(utf8); break;
        case hotkeys::TextFocus::amount: amount_prompt.type(utf8); break;
        case hotkeys::TextFocus::npc: npc_window.type(utf8); break;
        case hotkeys::TextFocus::none: break;
        }
    };
    // Ctrl+V into any box that waits for text; Ctrl+C / Ctrl+X take the whole chat line (the other boxes may hold a
    // password, so nothing is copied out of them).
    const auto clipboard = [&](const SDL_KeyboardEvent& key) {
        if (focus() == hotkeys::TextFocus::none) return false;
        const auto what = hotkeys::clipboard_key(key.key, key.mod);
        if (what == hotkeys::ClipboardKey::none) return false;
        if (key.repeat) return true;
        if (what == hotkeys::ClipboardKey::paste) {
            char* held = SDL_GetClipboardText();
            if (!held) return true;
            for (const auto& one : hotkeys::pasted_characters(held)) type_text(one.c_str());
            SDL_free(held);
        } else if (focus() == hotkeys::TextFocus::chat && !chat.input().empty()) {
            if (SDL_SetClipboardText(chat.input().c_str()) && what == hotkeys::ClipboardKey::cut) chat.set_input({});
        }
        return true;
    };

    SDL_Event event;
    while (SDL_PollEvent(&event)) {
        ui_scale::to_logical(event, window); // dpi-scale: mouse in logical pixels
        cursor_rt.event(event, double(SDL_GetTicks())); // cursor: enter / leave, buttons
        // control input `mods` (control/mouse_plan.hpp): hold Shift / Ctrl /
        // Alt for the events between the two steps, then put the real state back.
        if (control_mods_event && event.type == control_mods_event) {
            if (event.user.code == 1) {
                control_saved_mods = SDL_GetModState();
                const auto held = unsigned(reinterpret_cast<std::uintptr_t>(event.user.data1));
                SDL_Keymod mod = SDL_KMOD_NONE;
                if (held & 1) mod |= SDL_KMOD_LSHIFT;
                if (held & 2) mod |= SDL_KMOD_LCTRL;
                if (held & 4) mod |= SDL_KMOD_LALT;
                SDL_SetModState(mod);
            } else {
                SDL_SetModState(SDL_Keymod(control_saved_mods));
            }
            continue;
        }
        // What a program clicks through --control must not give a plugin rights or money (plugin_ui_window.hpp).
        const bool scripted = event.common.reserved == control_mark && !options.control_may_grant;
        game_windows.plugin_ui.set_scripted(scripted);
        // An input method takes the keys for itself and reports only what it is composing.
        if (event.type == SDL_EVENT_KEY_DOWN || event.type == SDL_EVENT_TEXT_INPUT || event.type == SDL_EVENT_TEXT_EDITING) {
            typed_ms = double(SDL_GetTicks());
        }
        switch (event.type) {
        case SDL_EVENT_QUIT: running = false; break;
        case SDL_EVENT_TEXT_INPUT:
            type_text(event.text.text);
            break;
        case SDL_EVENT_KEY_DOWN:
            // plugins: the emergency stop, and the keys a plugin registered.
            if (game_api && plugins::handle_key(&game_api->host(), game_windows.bindings, event.key.key, event.key.mod,
                                                focus() != hotkeys::TextFocus::none, !scripted)) {
                break;
            }
            // review client#23: a box of GameWindows took the focus after the
            // chat line (both typing): the chat line loses it, keeping its text.
            if (chat.typing && focus() == hotkeys::TextFocus::game_windows) chat.typing = false;
            if (clipboard(event.key)) break;
            // While typing, keys go to the chat line only, except the
            // shortcuts ChatBox.js onKeyDown still hands to BattleMode with
            // the input focused (hotkeys::chat_passes_shortcut).
            if (chat.typing && !hotkeys::chat_passes_shortcut(event.key.key, event.key.mod)) {
                if (event.key.key == SDLK_RETURN || event.key.key == SDLK_KP_ENTER) {
                    auto line = chat.take_input();
                    if (!line.empty()) chat.history.push(line); // hotkeys: ChatBox.js _historyMessage.push
                    send_typed(line);
                    stop_text_input_if_idle();
                } else if (event.key.key == SDLK_ESCAPE) {
                    chat.cancel_input();
                    stop_text_input_if_idle();
                } else if (event.key.key == SDLK_BACKSPACE) {
                    chat.backspace();
                } else if (event.key.key == SDLK_UP) {
                    chat.set_input(chat.history.previous()); // hotkeys: ChatBox.js KEYS.UP
                } else if (event.key.key == SDLK_DOWN) {
                    chat.set_input(chat.history.next()); // hotkeys: ChatBox.js KEYS.DOWN
                }
                break;
            }
            // review client#10 / full A3: while the NPC dialog takes text or a
            // number, every key stays with it, before the custom shortcuts,
            // GameWindows' shortcuts and the hotkey bar (roBrowserLegacy
            // InputBox.js onKeyDown: Enter validates, any other key in the
            // focused input stops there). Space is typed as text, it does
            // not answer. Esc cancels as before.
            if (focus() == hotkeys::TextFocus::npc) {
                const auto key = event.key.key;
                if (key == SDLK_RETURN || key == SDLK_KP_ENTER) npc_button();
                else if (key == SDLK_ESCAPE) npc_cancel();
                else if (key == SDLK_BACKSPACE) npc_window.backspace();
                break;
            }
            // Custom shortcuts (key_bindings.hpp) become the default keys below;
            // hotkeys: the ones handled by name go to client_hotkeys.cpp.
            // review full U7: a BasicInfo menu button's initial combination
            // (ui_polish::push_untranslated_key) skips the translation.
            if (std::optional<std::size_t> shortcut; !amount_prompt.visible && !npc_window.place.visible &&
                                                     event.key.which != ui_polish::untranslated_keyboard) {
                if (!game_windows.translate_key(event.key.key, event.key.mod, &shortcut)) break;
                if (shortcut && hotkey_by_name(*shortcut)) break;
            }
            if (online && text) {
                const bool was_typing = game_windows.typing();
                if (game_windows.key(event.key.key, event.key.mod, window_context())) {
                    if (game_windows.typing() != was_typing) {
                        if (game_windows.typing()) {
                            SDL_StartTextInput(window);
                            chat.typing = false; // review client#23: the new box takes the focus from the chat line
                        } else {
                            stop_text_input_if_idle(); // review client#23
                        }
                    }
                    break;
                }
            }
            if (amount_prompt.visible) {
                const auto key = event.key.key;
                if (key == SDLK_RETURN || key == SDLK_KP_ENTER) {
                    confirm_amount();
                    amount_prompt.close();
                    SDL_StopTextInput(window);
                } else if (key == SDLK_ESCAPE) {
                    amount_prompt.close();
                    SDL_StopTextInput(window);
                } else if (key == SDLK_BACKSPACE) {
                    amount_prompt.backspace();
                }
                break;
            }
            if (online && online->trade.open && event.key.key == SDLK_ESCAPE) {
                online->trade_cancel();
                break;
            }
            if (online && online->storage_open() && event.key.key == SDLK_ESCAPE) {
                online->storage_close();
                break;
            }
            if (shop.place.visible && event.key.key == SDLK_ESCAPE) {
                if (online && vend_role == 0 && shop.mode() != ShopWindow::Mode::choose && shop.mode() != ShopWindow::Mode::none) {
                    online->shops_inv.npc_trade_quit(); // shops_inv: NpcStore.onKeyDown -> remove
                }
                shop.close();
                break;
            }
            // ui-polish: ShortCutControls.js F1_1..F4_9 (F1..F9, 1..9, Q..O, A..L);
            // the letter and number rows only take the key when the slot holds something.
            if (const auto slot = ui_polish::hotkey_index_of_key(event.key.key, event.key.mod); slot && online) {
                const bool f_key = event.key.key >= SDLK_F1 && event.key.key <= SDLK_F9;
                if (use_hotkey(*slot) || f_key) break;
            }
            // SkillBarSize F12: EXTEND (not while F12 retries a reconnection).
            if (event.key.key == SDLK_F12 && !(event.key.mod & (SDL_KMOD_ALT | SDL_KMOD_CTRL | SDL_KMOD_SHIFT)) &&
                online && text && !(reconnect && reconnect->active())) {
                hotbar.extend();
                game_windows.settings.version++; // saved with the preferences
                break;
            }
            if (event.key.key == SDLK_TAB && (event.key.mod & SDL_KMOD_CTRL) && online && text) {
                minimap.visible = !minimap.visible;
                break;
            }
            if (event.key.key == SDLK_W && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                if (online->has_cart()) cart_wanted = !cart_wanted;
                else online->chat_lines.push_back({"沒有手推車", ro::Rgba{255, 120, 120, 255}});
                break;
            }
            if (event.key.key == SDLK_G && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                guild_window.place.visible = !guild_window.place.visible;
                if (guild_window.place.visible) online->guild_refresh();
                break;
            }
            if (event.key.key == SDLK_H && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                friend_window.place.visible = !friend_window.place.visible;
                break;
            }
            if (event.key.key == SDLK_Z && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                party_window.place.visible = !party_window.place.visible;
                break;
            }
            if (event.key.key == SDLK_Q && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                equip_window.place.visible = !equip_window.place.visible;
                break;
            }
            // An open NPC dialog takes Enter, Esc, arrows and Backspace.
            // review client#15, user decision (2026-12-08): also without the
            // label font, when the dialog is not drawn (and takes no clicks,
            // layer_contains): the keys are then the only way to end the
            // server's dialog, which otherwise blocks every later NPC.
            if (npc_window.place.visible) {
                const auto key = event.key.key;
                // review client#10: Space answers only next / close / menu
                // (NpcBox.js, NpcMenu.js KEYS.SPACE), never a text / number input.
                if (key == SDLK_RETURN || key == SDLK_KP_ENTER || (key == SDLK_SPACE && !npc_input())) npc_button();
                else if (key == SDLK_ESCAPE) npc_cancel();
                else if (key == SDLK_UP) npc_window.move_selection(-1);
                else if (key == SDLK_DOWN) npc_window.move_selection(1);
                else if (key == SDLK_BACKSPACE) npc_window.backspace();
                break;
            }
            if ((event.key.key == SDLK_RETURN || event.key.key == SDLK_KP_ENTER) && online && text) {
                chat.typing = true;
                SDL_StartTextInput(window);
                break;
            }
            if (event.key.key == SDLK_ESCAPE) {
                if (aiming) aiming.reset();
                else if (online && text) game_windows.equip_misc.toggle_escape(); // Escape.js menu
                else running = false;
            }
            if (event.key.key == SDLK_S && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                skill_window.place.visible = !skill_window.place.visible;
            }
            // This client's own: R goes back to the save point while dead
            // (no such key in roBrowserLegacy). Only a plain R: Alt+R / Ctrl+R
            // are the homunculus / mercenary windows; a hotkey bar slot on R
            // (F3_4) is used first, above.
            if (event.key.key == SDLK_R && !(event.key.mod & (SDL_KMOD_ALT | SDL_KMOD_CTRL | SDL_KMOD_SHIFT)) && online) {
                online->respawn();
            }
            if (event.key.key == SDLK_F12 && reconnect && reconnect->active()) reconnect->retry_now();
            if (event.key.key == SDLK_INSERT && !(event.key.mod & (SDL_KMOD_ALT | SDL_KMOD_CTRL | SDL_KMOD_SHIFT)) && online) {
                online->toggle_sit(hero); // Sit: plain Insert
            }
            if (event.key.key == SDLK_A && (event.key.mod & SDL_KMOD_ALT) && online && text) {
                status_window.place.visible = !status_window.place.visible;
            }
            if (event.key.key == SDLK_E && (event.key.mod & SDL_KMOD_ALT) && online) {
                if (text) inventory.visible = !inventory.visible;
                else std::cerr << "the inventory window needs a font (--font)\n";
            }
            break;
        case SDL_EVENT_MOUSE_WHEEL: {
            if (game_windows.wheel(event.wheel.mouse_x, event.wheel.mouse_y, event.wheel.y)) break;
            // ui-finish: over any window the wheel never reaches the map
            // (MapControl.js listens on the canvas only), so a window that
            // does not scroll does not zoom either.
            const auto wheel_top = top_window_at(event.wheel.mouse_x, event.wheel.mouse_y);
            const bool over_window = wheel_top.has_value();
            if (options.trace) std::cerr << "ui: wheel " << wheel_top.value_or("map") << '\n';
            // bugfix 2: only the top window under the mouse scrolls.
            const auto top = top_layer_at(event.wheel.mouse_x, event.wheel.mouse_y);
            if (top == MainLayer::chat && online && text && chat.contains(event.wheel.mouse_x, event.wheel.mouse_y)) {
                chat.scroll(event.wheel.y > 0 ? 1 : -1);
                break;
            }
            if (top == MainLayer::shop && shop.pick(event.wheel.mouse_x, event.wheel.mouse_y).part != ShopWindow::Pick::Part::none) {
                shop.scroll(event.wheel.y > 0 ? 1 : -1);
                break;
            }
            // npc-menu-scroll: a long NPC menu (the free warper) scrolls.
            if (top == MainLayer::npc && npc_window.pick(event.wheel.mouse_x, event.wheel.mouse_y).part !=
                                             NpcWindow::Pick::Part::none) {
                npc_window.scroll(event.wheel.y > 0 ? 1 : -1);
                break;
            }
            if (top == MainLayer::skill && skill_window.pick(event.wheel.mouse_x, event.wheel.mouse_y).part !=
                SkillWindow::Pick::Part::none) {
                skill_window.scroll(event.wheel.y > 0 ? 1 : -1);
                break;
            }
            if (top == MainLayer::inventory && inventory.pick(event.wheel.mouse_x, event.wheel.mouse_y).part != InventoryWindow::Pick::Part::none) {
                inventory.scroll(event.wheel.y > 0 ? 1 : -1);
                break;
            }
            // scrollbar-drag: the storage and cart windows (the same grid and bar) scroll too.
            if ((top == MainLayer::storage || top == MainLayer::cart) && layer_contains(*top, event.wheel.mouse_x, event.wheel.mouse_y)) {
                (*top == MainLayer::storage ? storage_window : cart_window).scroll(event.wheel.y > 0 ? 1 : -1);
                break;
            }
            if (online && top == MainLayer::guild) {
                guild_window.scroll(event.wheel.y > 0 ? 1 : -1, online->guild);
                break;
            }
            if (online && top == MainLayer::friends) {
                friend_window.scroll(event.wheel.y > 0 ? 1 : -1, online->friends);
                break;
            }
            if (over_window) break;
            if (SDL_GetModState() & SDL_KMOD_SHIFT) { // Shift + wheel tilts (camera_tilt.hpp)
                camera.pitch = camera_tilt::wheel(camera.pitch, event.wheel.y, (SDL_GetModState() & SDL_KMOD_CTRL) != 0);
                break;
            }
            camera.distance = std::clamp(camera.distance * (event.wheel.y > 0 ? 0.9f : 1.1f), 100.f, 1500.f);
            break;
        }
        case SDL_EVENT_MOUSE_BUTTON_DOWN: {
            // ui-finish: the top window of every group under the mouse;
            // a left or right press brings it up (MouseMode.js mousedown ->
            // component.focus()).
            const auto pressed_top = top_window_at(event.button.x, event.button.y);
            const bool info_in_front = item_info_in_front(); // before the press brings another one up
            if (pressed_top && (event.button.button == SDL_BUTTON_LEFT || event.button.button == SDL_BUTTON_RIGHT)) {
                ui_stack::stack().raise(*pressed_top);
            }
            if (options.trace) {
                std::cerr << "ui: press " << (event.button.button == SDL_BUTTON_RIGHT ? "right " : "")
                          << pressed_top.value_or("map") << '\n';
            }
            // window-chrome: the close box of the top window takes the click.
            if (event.button.button == SDL_BUTTON_LEFT && click_close_box(event.button.x, event.button.y)) {
                if (options.trace) std::cerr << "ui: close box " << pressed_top.value_or("") << '\n';
                break;
            }
            // scrollbar-drag: a list bar takes the press before the window moves or an item is picked.
            if (event.button.button == SDL_BUTTON_LEFT && scroll_bar_press(event.button.x, event.button.y)) break;
            const auto pressed_on = [&](MainLayer layer) { return pressed_top && *pressed_top == layer_name(layer); };
            if (event.button.button == SDL_BUTTON_RIGHT && online && text && pressed_on(MainLayer::hotbar) &&
                hotbar.contains(event.button.x, event.button.y)) {
                if (const auto slot = hotbar.slot_at(event.button.x, event.button.y)) {
                    // ShortCut.js onElementInfo: a skill shows (or, the same
                    // skill again, closes) its description; an item slot is
                    // cleared as before (ui_polish::hotkey_right_click).
                    const auto click = ui_polish::hotkey_right_click(online->hotkeys(), *slot);
                    if (click.kind == ui_polish::HotkeyRightClick::Kind::skill_info) {
                        game_windows.equip_misc.skill_right_click(click.skill, event.button.x, event.button.y);
                    } else if (click.kind == ui_polish::HotkeyRightClick::Kind::clear) {
                        online->set_hotkey(std::size_t(*slot), {});
                    }
                }
                break;
            }
            // Right click cancels a companion target selection (MapControl.js);
            // Alt + right click orders the homunculus.
            if (event.button.button == SDL_BUTTON_RIGHT && online && text) {
                if (game_windows.aiming(window_context())) {
                    game_windows.cancel_aim(window_context());
                    break;
                }
                if (!pressed_top && ((SDL_GetModState() & SDL_KMOD_ALT) || std::exchange(test_alt_click, false))) {
                    const float mx = event.button.x, my = event.button.y;
                    const Hit* best = nullptr;
                    for (const auto& hit : hits) {
                        if (hit.player || hit.item || hit.npc) continue;
                        if (mx >= hit.left && mx <= hit.right && my >= hit.top && my <= hit.bottom &&
                            (!best || hit.depth > best->depth)) {
                            best = &hit;
                        }
                    }
                    companion_order(CompanionData::homun, best ? best->id : 0,
                                    pick(altitude, camera, mx, my, width, height));
                    break;
                }
            }
            // world-map-monsters: a map of the world map shows its drops.
            if (event.button.button == SDL_BUTTON_RIGHT && pressed_top == "world_info" &&
                game_windows.world_info.right_down(event.button.x, event.button.y)) {
                break;
            }
            // social: ContextMenu on a player or the hero's pet (EntityControl.js
            // onContextMenu) and on a party member (PartyFriendsCommon.js).
            if (event.button.button == SDL_BUTTON_RIGHT && online && text) {
                const float mx = event.button.x, my = event.button.y;
                auto& social = game_windows.social;
                // ui-finish: social's frames and menus only when nothing of ClientApp's covers them.
                if ((!pressed_top || GameWindows::owns_layer(*pressed_top)) && social.right_down(mx, my, window_context())) break;
                if (pressed_on(MainLayer::party) && party_window.place.visible && party_window.contains(mx, my, online->party)) {
                    social.open_party_menu(party_window.member_at(mx, my, online->party), mx, my, window_context());
                    break;
                }
                const Hit* best = nullptr;
                for (const auto& hit : hits) {
                    if (pressed_top) break; // ui-finish: units under a window are not there for the mouse
                    if (!hit.player || hit.id == online->self()) continue;
                    if (mx >= hit.left && mx <= hit.right && my >= hit.top && my <= hit.bottom &&
                        (!best || hit.depth > best->depth)) {
                        best = &hit;
                    }
                }
                if (best) {
                    const auto info = online->name_info.find(best->id);
                    SocialWindows::Target target{best->id, info != online->name_info.end() ? info->second.name : "",
                                                 online->unit_guild(best->id).first, false};
                    if (!target.name.empty()) {
                        social.open_unit_menu(target, mx, my, window_context());
                        break;
                    }
                }
                // companion-menu: the hero's own homunculus / mercenary
                // (EntityControl.js TYPE_HOM / TYPE_MERC, Session.homunId / mercId).
                if (!pressed_top) {
                    const Hit* comp = nullptr;
                    int who = -1;
                    for (int w = 0; w < 2; ++w) {
                        const auto& hit = own_companion_hit[w];
                        if (hit && mx >= hit->left && mx <= hit->right && my >= hit->top && my <= hit->bottom &&
                            (!comp || hit->depth > comp->depth)) {
                            comp = &*hit, who = w;
                        }
                    }
                    if (comp) {
                        const auto info = online->name_info.find(comp->id);
                        SocialWindows::Target target{comp->id, info != online->name_info.end() ? info->second.name : "",
                                                     0, false};
                        target.companion = who;
                        target.aggressive = (who == 0 ? game_windows.settings.homun_ai : game_windows.settings.merc_ai) == 2;
                        std::cerr << "companion-menu: " << (who == 0 ? "homunculus" : "mercenary") << ' ' << comp->id << '\n';
                        social.open_unit_menu(target, mx, my, window_context());
                        break;
                    }
                }
                if (!pressed_top && own_pet_hit && mx >= own_pet_hit->left && mx <= own_pet_hit->right && my >= own_pet_hit->top &&
                    my <= own_pet_hit->bottom) {
                    social.open_unit_menu({own_pet_hit->id, online->window_data.pet.name, 0, true}, mx, my, window_context());
                    break;
                }
            }
            // Right click on a skill: its description; on a bag item: compare / book
                // (equip_misc_windows.hpp).
            if (event.button.button == SDL_BUTTON_RIGHT && online && text) {
                if (pressed_on(MainLayer::skill) && skill_window.place.visible) {
                    const auto picked = skill_window.pick(event.button.x, event.button.y);
                    if (picked.part == SkillWindow::Pick::Part::row) {
                        game_windows.equip_misc.skill_right_click(picked.skill, event.button.x, event.button.y);
                        break;
                    }
                }
                // An item in any window: its ItemInfo, with compare / book (client_items.cpp).
                if (const auto pointed = pointed_item(event.button.x, event.button.y)) {
                    show_item_info(*pointed, info_in_front);
                    break;
                }
            }
            // ui-finish: MapControl.js onMouseDown returns while the mouse is
            // over a window (Mouse.intersect false): no camera turn there.
            if (event.button.button == SDL_BUTTON_RIGHT && pressed_top) break;
            if (event.button.button == SDL_BUTTON_RIGHT) {
                rotating = true;
                // A right double click resets: the tilt with Shift, the zoom
                // with Ctrl, otherwise the turn to the nearest whole circle
                // (camera_tilt.hpp; rustnarok-client main.rs CameraGoal::press).
                if (event.button.clicks >= 2) {
                    const auto mod = SDL_GetModState();
                    if (mod & SDL_KMOD_SHIFT) camera.pitch = camera_tilt::reset_pitch;
                    if (mod & SDL_KMOD_CTRL) camera.distance = options.distance;
                    if (!(mod & (SDL_KMOD_SHIFT | SDL_KMOD_CTRL))) camera.yaw = std::round(camera.yaw / 360) * 360;
                }
            } else if (event.button.button == SDL_BUTTON_LEFT) {
                if (online && text) {
                    const bool was_typing = game_windows.typing();
                    const bool used = game_windows.mouse_down(event.button.x, event.button.y,
                                                              event.button.clicks, window_context());
                    if (game_windows.typing() != was_typing) {
                        if (game_windows.typing()) {
                            SDL_StartTextInput(window);
                            chat.typing = false; // review client#23: the clicked box takes the focus from the chat line
                        } else {
                            stop_text_input_if_idle(); // review client#23
                        }
                    }
                    if (used) break;
                }
                // bugfix 2 (docs/9-archive/94-client-features/bugfix.md §2): only the
                // top window under the mouse takes the click (the reverse of
                // render_windows.cpp's drawing order, window_layers.hpp); the
                // room and shop signs and the map only when no window is there.
                const auto top = top_layer_at(event.button.x, event.button.y);
                if (top && options.trace) std::cerr << "ui: click " << layer_name(*top) << '\n';
                // The chat room window's leave button; a room sign enters it.
                if (top == MainLayer::room && room_window.contains(event.button.x, event.button.y)) {
                    if (online && room_window.on_button(event.button.x, event.button.y)) online->room_exit();
                    break;
                }
                if (online && !top) {
                    const auto hit = std::ranges::find_if(sign_hits, [&](const SignHit& sign) {
                        return sign.vend && event.button.x >= sign.x && event.button.x < sign.x + sign.w &&
                               event.button.y >= sign.y && event.button.y < sign.y + sign.h;
                    });
                    if (hit != sign_hits.end()) {
                        if (hit->buying) online->buystore_browse(hit->id);
                        else online->vend_browse(hit->id);
                        break;
                    }
                }
                if (top == MainLayer::vend_box && vend_box.contains(event.button.x, event.button.y)) {
                    if (online && vend_box.on_button(event.button.x, event.button.y)) online->vend_close();
                    break;
                }
                if (top == MainLayer::buystore_box && buystore_box.contains(event.button.x, event.button.y)) {
                    if (online && buystore_box.on_button(event.button.x, event.button.y)) online->buystore_close();
                    break;
                }
                if (online && !online->room.id && !top) {
                    const auto hit = std::ranges::find_if(sign_hits, [&](const SignHit& sign) {
                        return event.button.x >= sign.x && event.button.x < sign.x + sign.w &&
                               event.button.y >= sign.y && event.button.y < sign.y + sign.h;
                    });
                    if (hit != sign_hits.end()) {
                        if (hit->locked) {
                            online->room_locked = hit->id;
                            if (!options.room_pass_test.empty()) {
                                online->room_enter(hit->id, options.room_pass_test);
                            } else {
                                online->chat_lines.push_back({"這個聊天室要密碼，請輸入 /roompass 密碼", ro::Rgba{255, 220, 120, 255}});
                            }
                        } else {
                            online->room_enter(hit->id);
                        }
                        break;
                    }
                }
                // A trade request: accept or decline.
                if (top == MainLayer::trade_box && trade_box.contains(event.button.x, event.button.y)) {
                    if (online && trade_box.on_button(event.button.x, event.button.y)) online->trade_answer(true);
                    if (online && trade_box.on_second(event.button.x, event.button.y)) online->trade_answer(false);
                    break;
                }
                if (top == MainLayer::trade && online && trade_window.contains(event.button.x, event.button.y)) {
                    switch (trade_window.pick(event.button.x, event.button.y)) {
                    case TradeWindow::Part::title:
                        trade_window.place.start_drag(event.button.x, event.button.y, trade_window.width());
                        break;
                    case TradeWindow::Part::zeny: {
                        const auto zeny = online->sheet().get(ro::protocol::sp_zeny);
                        if (zeny > 0) {
                            amount_prompt.open(0, int(std::min<std::int64_t>(zeny, 999999999)), "放上 Zeny",
                                               trade_window.place.x + 120, trade_window.place.y + 120, 5);
                            SDL_StartTextInput(window);
                        }
                        break;
                    }
                    case TradeWindow::Part::lock: online->trade_lock(); break;
                    case TradeWindow::Part::commit: online->trade_commit(); break;
                    case TradeWindow::Part::cancel: online->trade_cancel(); break;
                    default: break;
                    }
                    break;
                }
                if (top == MainLayer::family_box && family_box.contains(event.button.x, event.button.y)) { // fx-family
                    if (online && family_box.on_button(event.button.x, event.button.y)) online->family.answer(true);
                    if (online && family_box.on_second(event.button.x, event.button.y)) online->family.answer(false);
                    break;
                }
                // A party invitation: join or decline.
                if (top == MainLayer::invite_box && invite_box.contains(event.button.x, event.button.y)) {
                    if (online && invite_box.on_button(event.button.x, event.button.y)) online->party_answer(true);
                    if (online && invite_box.on_second(event.button.x, event.button.y)) online->party_answer(false);
                    break;
                }
                if (top == MainLayer::ally_box && ally_box.contains(event.button.x, event.button.y)) {
                    if (online && ally_box.on_button(event.button.x, event.button.y)) online->ally_answer(true);
                    if (online && ally_box.on_second(event.button.x, event.button.y)) online->ally_answer(false);
                    break;
                }
                if (top == MainLayer::guild_box && guild_box.contains(event.button.x, event.button.y)) {
                    if (online && guild_box.on_button(event.button.x, event.button.y)) online->guild_answer(true);
                    if (online && guild_box.on_second(event.button.x, event.button.y)) online->guild_answer(false);
                    break;
                }
                if (top == MainLayer::guild && online && guild_window.contains(event.button.x, event.button.y, online->guild)) {
                    if (const auto skill = guild_window.skill_plus_at(event.button.x, event.button.y, online->guild)) {
                        online->upgrade_skill(*skill);
                        break;
                    }
                    // An active guild skill's row: a double-click uses it, a
                    // press starts dragging it to the hotkey bar.
                    if (const auto skill = guild_window.skill_row_at(event.button.x, event.button.y, online->guild);
                        skill && guild_skill_use(online->guild, *skill)) {
                        if (event.button.clicks >= 2) {
                            dragged_skill.reset();
                            start_skill(*skill);
                        } else {
                            dragged_skill = *skill;
                            drag_from_x = event.button.x;
                            drag_from_y = event.button.y;
                        }
                        break;
                    }
                    guild_window.place.start_drag(event.button.x, event.button.y, guild_window.width());
                    break;
                }
                if (top == MainLayer::friend_box && friend_box.contains(event.button.x, event.button.y)) {
                    if (online && friend_box.on_button(event.button.x, event.button.y)) online->friend_answer(true);
                    if (online && friend_box.on_second(event.button.x, event.button.y)) online->friend_answer(false);
                    break;
                }
                if (top == MainLayer::friends && online && friend_window.contains(event.button.x, event.button.y, online->friends)) {
                    friend_window.place.start_drag(event.button.x, event.button.y, friend_window.width());
                    break;
                }
                if (top == MainLayer::party && online && party_window.contains(event.button.x, event.button.y, online->party)) {
                    party_window.place.start_drag(event.button.x, event.button.y, party_window.width());
                    break;
                }
                // The death notice: its button goes back to the save point.
                if (top == MainLayer::death && death_notice.contains(event.button.x, event.button.y)) {
                    if (death_notice.on_button(event.button.x, event.button.y) && online) online->respawn();
                    break;
                }
                // The amount prompt, the shop, the NPC dialog (bugfix 2: each only when on top).
                if (const auto part = amount_prompt.pick(event.button.x, event.button.y);
                    top == MainLayer::amount && part != AmountPrompt::Part::none) {
                    if (part == AmountPrompt::Part::ok) confirm_amount();
                    if (part != AmountPrompt::Part::frame) {
                        amount_prompt.close();
                        SDL_StopTextInput(window);
                    }
                    break;
                }
                if (const auto picked = shop.pick(event.button.x, event.button.y);
                    top == MainLayer::shop && picked.part != ShopWindow::Pick::Part::none && online) {
                    using Part = ShopWindow::Pick::Part;
                    switch (picked.part) {
                    case Part::title: shop.place.start_drag(event.button.x, event.button.y, shop.width()); break;
                    case Part::buy: online->shop_choose(shop.npc(), false); break;
                    case Part::sell: online->shop_choose(shop.npc(), true); break;
                    case Part::cancel:
                        if (vend_role == 5) {
                            online->store_search_close();
                            search_hits.clear();
                        }
                        if (vend_role == 0 && shop.mode() != ShopWindow::Mode::choose && shop.mode() != ShopWindow::Mode::none) {
                            online->shops_inv.npc_trade_quit(); // shops_inv: NpcStore.StoreClosePacket
                        }
                        shop.close();
                        break;
                    case Part::ok: shop_confirm(); break;
                    case Part::row: {
                        const auto& row = shop.rows()[std::size_t(picked.row)];
                        if (vend_role == 5) {
                            if (std::size_t(picked.row) < search_hits.size()) {
                                online->store_search_click(search_hits[std::size_t(picked.row)]);
                            }
                            break;
                        }
                        if (vend_role == 1 || vend_role == 3) {
                            amount_prompt.open(std::uint16_t(picked.row), row.max,
                                               (vend_role == 3 ? "收幾個 " : "賣幾個 ") + row.name,
                                               shop.place.x + 60, shop.place.y + 80, 8,
                                               row.cart > 0 ? row.cart : vend_role == 3 ? 1 : 0);
                            SDL_StartTextInput(window);
                            break;
                        }
                        int max = row.max;
                        if (shop.mode() == ShopWindow::Mode::buy && row.price > 0) {
                            max = int(std::clamp<std::int64_t>(online->sheet().get(ro::protocol::sp_zeny) / row.price,
                                                               1, 30000));
                        }
                        amount_prompt.open(std::uint16_t(picked.row), max,
                                           (shop.mode() == ShopWindow::Mode::buy ? "買 " : "賣 ") + row.name,
                                           shop.place.x + 60, shop.place.y + 80, 1,
                                           // Buying starts at one (NpcStore.js transferItemDialog),
                                           // selling at all of them.
                                           row.cart > 0 ? row.cart : shop.mode() == ShopWindow::Mode::buy ? 1 : 0);
                        SDL_StartTextInput(window);
                        break;
                    }
                    default: break;
                    }
                    break;
                }
                if (const auto picked = npc_window.pick(event.button.x, event.button.y);
                    top == MainLayer::npc && picked.part != NpcWindow::Pick::Part::none) {
                    using Part = NpcWindow::Pick::Part;
                    if (picked.part == Part::title) {
                        npc_window.place.start_drag(event.button.x, event.button.y, npc_window.width());
                    } else if (picked.part == Part::button) {
                        npc_button();
                    } else if (picked.part == Part::cancel) {
                        npc_cancel();
                    } else if (picked.part == Part::link) {
                        npc_link(picked.option);
                    } else if (picked.part == Part::option) {
                        while (npc_window.selected() != picked.option) {
                            const int before = npc_window.selected();
                            npc_window.move_selection(1);
                            if (npc_window.selected() == before) break;
                        }
                        npc_button();
                    }
                    break;
                }
                // The cart window: double-click takes an item out.
                if (const auto picked = cart_window.visible ? cart_window.pick(event.button.x, event.button.y)
                                                            : InventoryWindow::Pick{};
                    top == MainLayer::cart && picked.part != InventoryWindow::Pick::Part::none && online) {
                    using Part = InventoryWindow::Pick::Part;
                    if (picked.part == Part::title) {
                        dragging_cart = true;
                        drag_dx = event.button.x - cart_window.x;
                        drag_dy = event.button.y - cart_window.y;
                    } else if (picked.part == Part::tab) {
                        cart_window.set_tab(picked.tab);
                    } else if (picked.part == Part::slot && event.button.clicks >= 2) {
                        if (const auto* entry = cart_window.entry(picked.index)) {
                            if (entry->item.amount > 1) {
                                amount_prompt.open(picked.index, entry->item.amount, "取出 " + entry->name,
                                                   cart_window.x + 40, cart_window.y + 80, 6);
                                SDL_StartTextInput(window);
                            } else {
                                online->cart_take(picked.index, 1);
                            }
                        }
                    } else if (picked.part == Part::slot) {
                        dragged_cart_slot = picked.index;
                    }
                    break;
                }
                // The storage window: double-click takes an item out.
                if (const auto picked = storage_window.visible ? storage_window.pick(event.button.x, event.button.y)
                                                               : InventoryWindow::Pick{};
                    top == MainLayer::storage && picked.part != InventoryWindow::Pick::Part::none && online) {
                    using Part = InventoryWindow::Pick::Part;
                    if (picked.part == Part::title) {
                        dragging_storage = true;
                        drag_dx = event.button.x - storage_window.x;
                        drag_dy = event.button.y - storage_window.y;
                    } else if (picked.part == Part::tab) {
                        storage_window.set_tab(picked.tab);
                    } else if (picked.part == Part::slot && event.button.clicks >= 2) {
                        if (const auto* entry = storage_window.entry(picked.index)) {
                            if (entry->item.amount > 1) {
                                amount_prompt.open(picked.index, entry->item.amount, "取出 " + entry->name,
                                                   storage_window.x + 40, storage_window.y + 80, 2);
                                SDL_StartTextInput(window);
                            } else {
                                online->storage_take(picked.index, 1);
                            }
                        }
                    } else if (picked.part == Part::slot) {
                        dragged_storage_slot = picked.index;
                    }
                    break;
                }
                // Clicks on the inventory window stay there.
                if (const auto picked = inventory.pick(event.button.x, event.button.y);
                    top == MainLayer::inventory && picked.part != InventoryWindow::Pick::Part::none) {
                    using Part = InventoryWindow::Pick::Part;
                    if (picked.part == Part::title) {
                        dragging_inventory = true;
                        drag_dx = event.button.x - inventory.x;
                        drag_dy = event.button.y - inventory.y;
                    } else if (picked.part == Part::tab) {
                        inventory.set_tab(picked.tab);
                    } else if (picked.part == Part::expand && online) {
                        online->shops_inv.request_expansion(); // shops_inv: InventoryCommon.js onInventoryExpand
                    } else if (picked.part == Part::slot && event.button.clicks >= 2 && online) {
                        // Double-click: use healing, usable and cash items
                        // (roBrowserLegacy InventoryCommon.js useItem); wear
                        // equipment, or take it off when it is worn.
                        using ro::protocol::ItemType;
                        dragged_item.reset();
                        if (game_windows.mail_refine.bag_double_click(picked.index, window_context())) {
                            // Attached to a mail or put into the refine window.
                        } else if (game_windows.equip_misc.bag_double_click(picked.index, window_context())) {
                            // Put into the equipment switch.
                        } else if (game_windows.shop_enchant.bag_double_click(picked.index, window_context())) {
                            // Enchant, grade, reform or Laphine window took it.
                        } else if (game_windows.partials.bag_double_click(picked.index, window_context())) {
                            // partials: a forging material.
                        } else if (const auto* entry = inventory.entry(picked.index);
                            entry && online->trade.open && !online->trade.my_lock && !entry->item.wear_state) {
                            if (entry->item.amount > 1) {
                                amount_prompt.open(picked.index, entry->item.amount, "交易 " + entry->name,
                                                   inventory.x - 40, inventory.y + 80, 4);
                                SDL_StartTextInput(window);
                            } else {
                                online->trade_add(picked.index, 1);
                            }
                        } else if (entry && online->storage_open() && !entry->item.wear_state) {
                            if (entry->item.amount > 1) {
                                amount_prompt.open(picked.index, entry->item.amount, "存入 " + entry->name,
                                                   inventory.x - 40, inventory.y + 80, 3);
                                SDL_StartTextInput(window);
                            } else {
                                online->storage_put(picked.index, 1);
                            }
                        } else if (entry && cart_window.visible && !entry->item.wear_state) {
                            if (entry->item.amount > 1) {
                                amount_prompt.open(picked.index, entry->item.amount, "放進手推車 " + entry->name,
                                                   inventory.x - 40, inventory.y + 80, 7);
                                SDL_StartTextInput(window);
                            } else {
                                online->cart_put(picked.index, 1);
                            }
                        } else if (entry) {
                            const auto type = entry->item.type;
                            if (type == ItemType::it_healing || type == ItemType::it_usable ||
                                type == ItemType::it_cash || type == ItemType::it_card) {
                                // Cards: use_item asks for the card dialog (window_data).
                                online->use_item(picked.index);
                            } else if (Online::can_wear(entry->item)) { // ammo and pet accessories too
                                if (entry->item.wear_state) online->unequip(picked.index);
                                else online->equip(picked.index);
                            }
                        }
                    } else if (picked.part == Part::slot && online) {
                        dragged_item = picked.index;
                        if (const auto it = online->inventory().find(picked.index); it != online->inventory().end()) {
                            dragged_item_id = it->second.item_id;
                        }
                        drag_from_x = event.button.x;
                        drag_from_y = event.button.y;
                    }
                    break;
                }
                if (top == MainLayer::chat && online && text && chat.contains(event.button.x, event.button.y)) {
                    // The chat tabs (chat_tabs.hpp): a tab, "+" or the settings.
                    const int tab = chat.tab_at(event.button.x, event.button.y);
                    if (tab >= 0) chat.tabs.select(tab);
                    else if (tab == ChatBox::add_tab) chat.tabs.add();
                    else if (tab == ChatBox::settings) game_windows.equip_misc.open_chat_settings();
                    break;
                }
                if (top == MainLayer::hotbar && online && text && hotbar.contains(event.button.x, event.button.y)) {
                    // ui-polish: close box (size 0), extend button, or an icon
                    // pressed: used on release, or dragged to another slot.
                    if (hotbar.on_close(event.button.x, event.button.y)) {
                        hotbar.set_size(0);
                        ++game_windows.settings.version;
                    } else if (hotbar.on_extend(event.button.x, event.button.y)) {
                        hotbar.extend();
                        ++game_windows.settings.version;
                    } else if (const auto slot = hotbar.slot_at(event.button.x, event.button.y);
                               slot && !hotbar.empty_slot(*slot)) {
                        hotbar.pressed = *slot;
                        hotbar.press_x = event.button.x;
                        hotbar.press_y = event.button.y;
                    } else {
                        // An empty slot or the frame: drag the bar itself.
                        hotbar.grab = std::array<float, 2>{event.button.x - hotbar.x, event.button.y - hotbar.y};
                    }
                    break;
                }
                if (top == MainLayer::equip && online && equip_window.contains(event.button.x, event.button.y)) {
                    if (equip_window.on_off_button(event.button.x, event.button.y)) {
                        online->remove_option(); // entity-fx: CZ_REQ_CARTOFF
                    } else if (equip_window.on_title(event.button.x, event.button.y)) {
                        equip_window.place.start_drag(event.button.x, event.button.y, equip_window.width());
                    } else if (const auto tab = equip_window.tab_at(event.button.x, event.button.y)) {
                        equip_window.set_tab(*tab);
                    } else if (event.button.clicks >= 2) {
                        if (const auto index = equip_window.item_at(event.button.x, event.button.y)) {
                            online->unequip(*index);
                        }
                    }
                    break;
                }
                // The skill window: "+" raises a skill, a double-click uses it.
                if (online) {
                    const auto picked = skill_window.pick(event.button.x, event.button.y);
                    using Part = SkillWindow::Pick::Part;
                    if (top == MainLayer::skill && picked.part != Part::none) {
                        if (picked.part == Part::toggle) {
                            skill_window.toggle_view();
                        } else if (picked.part == Part::tab) {
                            skill_window.show_tab(picked.tab);
                        } else if (picked.part == Part::plus) {
                            online->upgrade_skill(picked.skill);
                        } else if (picked.part == Part::row && event.button.clicks >= 2) {
                            dragged_skill.reset();
                            start_skill(picked.skill);
                        } else if (picked.part == Part::row) {
                            dragged_skill = picked.skill;
                            drag_from_x = event.button.x;
                            drag_from_y = event.button.y;
                        } else {
                            skill_window.place.start_drag(event.button.x, event.button.y, skill_window.width());
                        }
                        break;
                    }
                }
                // The status window: "+" buttons and dragging by the title bar.
                if (top == MainLayer::status && online && status_window.contains(event.button.x, event.button.y)) {
                    if (const auto stat = status_window.plus_at(event.button.x, event.button.y, online->sheet())) {
                        online->status_up(*stat);
                    } else {
                        status_window.place.start_drag(event.button.x, event.button.y, status_window.width());
                    }
                    break;
                }
                if (top == MainLayer::basic_info && online && text && event.button.x >= basic_info.x && event.button.y >= basic_info.y &&
                    event.button.x < basic_info.x + basic_info.width() &&
                    event.button.y < basic_info.y + basic_info.height()) {
                    // hotkeys: BasicInfoCommon.js, a double click switches the size (as Alt+V).
                    if (event.button.clicks >= 2) toggle_basic_info();
                    break;
                }
                // A monster under the cursor (the nearest one) is attacked.
                if (online) {
                    const float mx = event.button.x, my = event.button.y;
                    const auto companion_aim = game_windows.aiming(window_context());
                    // clientfix D: a player is an attack target with Shift, or on
                    // a PvP / GvG map (EntityControl.js onFocus, canAttackEntity;
                    // pvp_target.hpp); otherwise only a skill target.
                    const bool shift = (SDL_GetModState() & SDL_KMOD_SHIFT) != 0;
                    // target-snap: the unit under the mouse (front-most), else with
                    // /snap, /itemsnap the nearest valid one around it (target_snap.hpp).
                    // Ground skills (Fire Wall ...) take the cell under the mouse: no snap.
                    const bool ground_aim = (aiming && aiming->ground) || (companion_aim && companion_aim->ground);
                    const auto choice = ground_aim ? std::nullopt : snap_choice(mx, my, shift, aim_kind(companion_aim));
                    const Hit* best = choice ? &hits[choice->index] : nullptr;
                    if (best && options.trace && choice->snapped) std::cerr << "snap: click takes unit " << best->id << '\n';
                    // Companion skills, orders and the pet capture (game_windows.hpp).
                    if (companion_aim) {
                        if (best && !companion_aim->ground) game_windows.aim_unit(best->id, window_context());
                        else if (const auto cell = pick(altitude, camera, mx, my, width, height))
                            game_windows.aim_cell(*cell, window_context());
                        break;
                    }
                    // roBrowserLegacy MapControl.js: Alt + left click orders the mercenary.
                    if ((SDL_GetModState() & SDL_KMOD_ALT) || std::exchange(test_alt_click, false)) {
                        companion_order(CompanionData::merc, best && !choice->snapped ? best->id : 0,
                                        pick(altitude, camera, mx, my, width, height));
                        break;
                    }
                    if (aiming) {
                        const auto aim = *aiming;
                        aiming.reset();
                        if (aim.ground) {
                            if (const auto cell = pick(altitude, camera, mx, my, width, height)) {
                                online->use_skill_ground(aim.skill, *cell, hero, world, aim.level, aim.range);
                            }
                        } else if (best) {
                            online->use_skill(aim.skill, best->id, hero, world, aim.level, aim.range);
                        }
                        break;
                    }
                    if (best && best->npc) {
                        if (!npc_window.place.visible) online->talk(best->id);
                        break;
                    }
                    if (best) {
                        gps_player_moved(); // gps: an attack or pick-up moves the hero
                        if (best->item) online->pick_up(best->id, hero, world);
                        else online->attack(best->id, hero);
                        break;
                    }
                }
                // sit-turn: MapEngine.js onRequestWalk: sitting or Shift turns the
                // hero towards the cell and starts no walk or 500 ms repeat.
                if (look_to::click_turns(hero.sitting, (SDL_GetModState() & SDL_KMOD_SHIFT) != 0)) {
                    turn_to_cursor(event.button.x, event.button.y, width, height);
                    break;
                }
                // mouse-walk: MapEngine.js onRequestWalk: walk now, then every
                // 500 ms towards the cursor while the button is held
                // (walk_to_cursor keeps the 30-step cut for MAX_WALKPATH).
                if (hold_walk.press(double(SDL_GetTicks()))) {
                    walk_to_cursor(event.button.x, event.button.y, width, height);
                }
            }
            break;
        }
        case SDL_EVENT_MOUSE_BUTTON_UP:
            if (event.button.button == SDL_BUTTON_RIGHT) rotating = false;
            if (event.button.button == SDL_BUTTON_LEFT) {
                // ui-finish: a drop goes to the top window under the mouse,
                // as the browser hands the drop to the top element.
                const auto released_top = top_window_at(event.button.x, event.button.y);
                const auto released_on = [&](MainLayer layer) {
                    return released_top && *released_top == layer_name(layer);
                };
                hold_walk.release(); // mouse-walk: MapEngine.js onRequestStopWalk
                scroll_bar_release(); // scrollbar-drag: released anywhere, even off the window
                dragging_inventory = false;
                game_windows.mouse_up();
                status_window.place.dragging = false;
                party_window.place.dragging = false;
                friend_window.place.dragging = false;
                guild_window.place.dragging = false;
                trade_window.place.dragging = false;
                skill_window.place.dragging = false;
                npc_window.place.dragging = false;
                equip_window.place.dragging = false;
                shop.place.dragging = false;
                // An item or skill released on the bar takes that slot.
                // ui-polish: ShortCut.js onDrop removes the same element from
                // the target row first (ui_polish::hotkey_drop).
                const auto drop_on_bar = [&](int target, const ro::protocol::Hotkey& value) {
                    for (const auto& [at, key] : ui_polish::hotkey_drop(online->hotkeys(), target, value)) {
                        online->set_hotkey(at, key);
                    }
                };
                if ((dragged_item || dragged_skill) && online && text && released_on(MainLayer::hotbar)) {
                    if (const auto slot = hotbar.slot_at(event.button.x, event.button.y)) {
                        if (dragged_skill) {
                            const auto known = online->skills().find(*dragged_skill);
                            if (known != online->skills().end() && known->second.level &&
                                known->second.target != ro::protocol::inf_passive) {
                                drop_on_bar(*slot, {true, *dragged_skill, known->second.level});
                            } else if (const auto guild = guild_skill_use(online->guild, *dragged_skill)) {
                                drop_on_bar(*slot, {true, *dragged_skill, guild->level}); // a guild skill
                            }
                        } else if (const auto item = online->inventory().find(*dragged_item);
                                   item != online->inventory().end()) {
                            drop_on_bar(*slot, {false, item->second.item_id, 0});
                        }
                        dragged_item.reset();
                        dragged_skill.reset();
                    }
                }
                // ui-polish: an icon of the bar released on another slot moves
                // (same row) or copies it; released where it was pressed, it is used.
                hotbar.grab.reset();
                if (const auto from = std::exchange(hotbar.pressed, std::nullopt); from && online && text) {
                    const auto target = released_on(MainLayer::hotbar) ? hotbar.slot_at(event.button.x, event.button.y)
                                                                       : std::nullopt;
                    const bool moved =
                        std::hypot(event.button.x - hotbar.press_x, event.button.y - hotbar.press_y) > 6;
                    if (target && *target != *from && std::size_t(*from) < online->hotkeys().size()) {
                        drop_on_bar(*target, online->hotkeys()[std::size_t(*from)]);
                    } else if (target == from && !moved) {
                        use_hotkey(*from);
                    } else if (!released_top && moved) {
                        // Dragged off the bar onto the map: the slot is
                        // cleared, now that a right click on a skill shows its
                        // description. Not in ShortCut.js (its dragend only
                        // shows the icon again); the original client's way of
                        // removing a shortcut (推論, from player use).
                        online->set_hotkey(std::size_t(*from), {});
                    }
                }
                dragged_skill.reset();
                // ui-polish: bag item drops (roBrowserLegacy onDrop of WriteRodex,
                // Refine, SwitchEquip, EnchantGrade, LaphineSys, MakeItemSelection,
                // Trade and Equipment).
                if (dragged_item && online && text &&
                    std::hypot(event.button.x - drag_from_x, event.button.y - drag_from_y) > 6) {
                    const float mx = event.button.x, my = event.button.y;
                    const auto it = online->inventory().find(*dragged_item);
                    const bool gw_top = !released_top || GameWindows::owns_layer(*released_top);
                    if (gw_top && game_windows.bag_drop(*dragged_item, mx, my, window_context())) {
                        dragged_item.reset();
                    } else if (released_on(MainLayer::trade) && trade_window.contains(mx, my) && online->trade.open) {
                        // Trade.js onDrop: from the bag only; amount box above 1.
                        if (it != online->inventory().end() && !online->trade.my_lock && !it->second.wear_state) {
                            if (it->second.amount > 1) {
                                std::string name = "交易";
                                if (const auto* entry = inventory.entry(*dragged_item)) name += " " + entry->name;
                                amount_prompt.open(*dragged_item, it->second.amount, name, inventory.x - 40,
                                                   inventory.y + 80, 4);
                                SDL_StartTextInput(window);
                            } else {
                                online->trade_add(*dragged_item, 1);
                            }
                        }
                        dragged_item.reset();
                    } else if (released_on(MainLayer::equip) && equip_window.contains(mx, my)) {
                        // EquipmentCommon.js onDrop: weapons, armour, ammo and
                        // shadow gear, identified, are worn.
                        using ro::protocol::ItemType;
                        if (it != online->inventory().end() && it->second.identified && !it->second.wear_state &&
                            (it->second.type == ItemType::it_weapon || it->second.type == ItemType::it_armor ||
                             it->second.type == ItemType::it_ammo || it->second.type == ItemType::it_shadowgear)) {
                            online->equip(*dragged_item);
                        }
                        dragged_item.reset();
                    }
                }
                // An item released on the cart window goes in.
                if (dragged_item && online && cart_window.visible && released_on(MainLayer::cart) &&
                    cart_window.pick(event.button.x, event.button.y).part != InventoryWindow::Pick::Part::none) {
                    if (const auto it = online->inventory().find(*dragged_item);
                        it != online->inventory().end() && !it->second.wear_state) {
                        if (it->second.amount > 1) {
                            amount_prompt.open(*dragged_item, it->second.amount, "放進手推車", cart_window.x + 40,
                                               cart_window.y + 80, 7);
                            SDL_StartTextInput(window);
                        } else {
                            online->cart_put(*dragged_item, 1);
                        }
                    }
                    dragged_item.reset();
                }
                // An item released on the storage window goes in.
                if (dragged_item && online && storage_window.visible && released_on(MainLayer::storage) &&
                    storage_window.pick(event.button.x, event.button.y).part !=
                        InventoryWindow::Pick::Part::none) {
                    if (const auto it = online->inventory().find(*dragged_item);
                        it != online->inventory().end() && !it->second.wear_state) {
                        if (it->second.amount > 1) {
                            amount_prompt.open(*dragged_item, it->second.amount, "存入",
                                               storage_window.x + 40, storage_window.y + 80, 3);
                            SDL_StartTextInput(window);
                        } else {
                            online->storage_put(*dragged_item, 1);
                        }
                    }
                    dragged_item.reset();
                }
                // Between the cart and the storage window (0x0128 / 0x0129).
                if (dragged_cart_slot && online && storage_window.visible && released_on(MainLayer::storage) &&
                    storage_window.pick(event.button.x, event.button.y).part !=
                        InventoryWindow::Pick::Part::none) {
                    if (const auto it = online->cart().find(*dragged_cart_slot); it != online->cart().end()) {
                        if (it->second.amount > 1) {
                            amount_prompt.open(*dragged_cart_slot, it->second.amount, "存入倉庫",
                                               storage_window.x + 40, storage_window.y + 80, 11);
                            SDL_StartTextInput(window);
                        } else {
                            online->cart_to_storage(*dragged_cart_slot, 1);
                        }
                    }
                }
                if (dragged_storage_slot && online && cart_window.visible && released_on(MainLayer::cart) &&
                    cart_window.pick(event.button.x, event.button.y).part != InventoryWindow::Pick::Part::none) {
                    if (const auto it = online->storage().find(*dragged_storage_slot);
                        it != online->storage().end()) {
                        if (it->second.amount > 1) {
                            amount_prompt.open(*dragged_storage_slot, it->second.amount, "放進手推車",
                                               cart_window.x + 40, cart_window.y + 80, 10);
                            SDL_StartTextInput(window);
                        } else {
                            online->storage_to_cart(*dragged_storage_slot, 1);
                        }
                    }
                }
                // ui-polish: InventoryCommon.js onDrop takes an item out of the
                // storage or the cart (amount box above 1).
                if ((dragged_cart_slot || dragged_storage_slot) && online && released_on(MainLayer::inventory) &&
                    inventory.pick(event.button.x, event.button.y).part != InventoryWindow::Pick::Part::none) {
                    if (dragged_cart_slot) {
                        if (const auto it = online->cart().find(*dragged_cart_slot); it != online->cart().end()) {
                            if (it->second.amount > 1) {
                                amount_prompt.open(*dragged_cart_slot, it->second.amount, "取出", inventory.x - 40,
                                                   inventory.y + 80, 6);
                                SDL_StartTextInput(window);
                            } else {
                                online->cart_take(*dragged_cart_slot, 1);
                            }
                        }
                    } else if (const auto it = online->storage().find(*dragged_storage_slot);
                               it != online->storage().end()) {
                        if (it->second.amount > 1) {
                            amount_prompt.open(*dragged_storage_slot, it->second.amount, "取出", inventory.x - 40,
                                               inventory.y + 80, 2);
                            SDL_StartTextInput(window);
                        } else {
                            online->storage_take(*dragged_storage_slot, 1);
                        }
                    }
                }
                // shops_inv: a bag item dropped on a tab (InventoryCommon.js onTabDrop).
                if (dragged_item && online && released_on(MainLayer::inventory)) {
                    if (const auto on = inventory.pick(event.button.x, event.button.y);
                        on.part == InventoryWindow::Pick::Part::tab) {
                        online->shops_inv.move_tab(*dragged_item, on.tab == InventoryWindow::Tab::favorite);
                        dragged_item.reset();
                    }
                }
                dragged_cart_slot.reset();
                dragged_storage_slot.reset();
                dragging_storage = false;
                dragging_cart = false;
                // An item released away from every window goes on the ground.
                if (dragged_item && online && text) {
                    const float mx = event.button.x, my = event.button.y;
                    const bool moved = std::hypot(mx - drag_from_x, my - drag_from_y) > 6;
                    const bool over_window = released_top.has_value() || // ui-finish: any window, GameWindows' too
                        inventory.pick(mx, my).part != InventoryWindow::Pick::Part::none ||
                        equip_window.contains(mx, my) || status_window.contains(mx, my) ||
                        skill_window.pick(mx, my).part != SkillWindow::Pick::Part::none ||
                        chat.contains(mx, my) || hotbar.contains(mx, my) ||
                        npc_window.pick(mx, my).part != NpcWindow::Pick::Part::none;
                    const auto item = online->inventory().find(*dragged_item);
                    // review cr-1205 P1: the slot may hold another item by now.
                    const bool same_item =
                        item != online->inventory().end() && item->second.item_id == dragged_item_id;
                    if (moved && !over_window && same_item && !item->second.wear_state) {
                        if (item->second.amount > 1) {
                            std::string name = "丟掉";
                            if (const auto* entry = inventory.entry(*dragged_item)) name += " " + entry->name;
                            amount_prompt.open(*dragged_item, item->second.amount, name,
                                               float(std::max(0, width / 2 - 120)), float(height / 2 - 60));
                            SDL_StartTextInput(window);
                        } else {
                            online->drop(*dragged_item, 1);
                        }
                    }
                }
                dragged_item.reset();
            }
            break;
        case SDL_EVENT_MOUSE_MOTION:
            if (rotating) {
                // Right drag turns; with Shift the up/down drag tilts instead
                // (camera_tilt.hpp). Deltas, so pressing Shift mid-drag does
                // not jump.
                const auto mod = SDL_GetModState();
                if (mod & SDL_KMOD_SHIFT)
                    camera.pitch = camera_tilt::drag(camera.pitch, event.motion.yrel, (mod & SDL_KMOD_CTRL) != 0);
                else
                    camera.yaw += event.motion.xrel * 0.4f;
            }
            mouse_x = event.motion.x;
            mouse_y = event.motion.y;
            if (hotbar.grab) { // the bar dragged by an empty slot or its frame
                hotbar.x = event.motion.x - (*hotbar.grab)[0];
                hotbar.y = event.motion.y - (*hotbar.grab)[1];
                hotbar.placed = true;
                hotbar.clamp_to(width, height);
            }
            scroll_bar_motion(mouse_x, mouse_y); // scrollbar-drag
            game_windows.mouse_move(mouse_x, mouse_y, width, height);
            status_window.place.drag_to(mouse_x, mouse_y, status_window.width(), status_window.height(),
                                        width, height);
            trade_window.place.drag_to(mouse_x, mouse_y, trade_window.width(), trade_window.height(), width,
                                       height);
            if (online) {
                party_window.place.drag_to(mouse_x, mouse_y, party_window.width(),
                                           party_window.height(online->party), width, height);
                friend_window.place.drag_to(mouse_x, mouse_y, friend_window.width(),
                                            friend_window.height(online->friends), width, height);
                guild_window.place.drag_to(mouse_x, mouse_y, guild_window.width(),
                                           guild_window.height(online->guild), width, height);
            }
            skill_window.place.drag_to(mouse_x, mouse_y, skill_window.width(), skill_window.height(), width,
                                       height);
            npc_window.place.drag_to(mouse_x, mouse_y, npc_window.width(), npc_window.height(), width, height);
            equip_window.place.drag_to(mouse_x, mouse_y, equip_window.width(), equip_window.height(), width,
                                       height);
            shop.place.drag_to(mouse_x, mouse_y, shop.width(), shop.height(), width, height);
            if (dragging_cart) {
                cart_window.x = std::clamp(mouse_x - drag_dx, 0.f, float(std::max(0, width - cart_window.width())));
                cart_window.y = std::clamp(mouse_y - drag_dy, 0.f, float(std::max(0, height - cart_window.height())));
            }
            if (dragging_storage) {
                storage_window.x = std::clamp(mouse_x - drag_dx, 0.f, float(std::max(0, width - storage_window.width())));
                storage_window.y =
                    std::clamp(mouse_y - drag_dy, 0.f, float(std::max(0, height - storage_window.height())));
            }
            if (dragging_inventory) {
                inventory.x = std::clamp(mouse_x - drag_dx, 0.f, float(std::max(0, width - inventory.width())));
                inventory.y = std::clamp(mouse_y - drag_dy, 0.f, float(std::max(0, height - inventory.height())));
            }
            break;
        default: break;
        }
    }
}

} // namespace client
