// ClientApp frame phases that update state: session, packets, frame start, time step.
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "app/client_game_api.hpp"
#include "locale/fallback_names.hpp"
#include "windows/item_source.hpp" // shoptip56
#include "app/hd_pack.hpp"
#include "app/frame_step.hpp"
#include "ui/window_chrome.hpp" // glow-styles
#include "ro/data_files.hpp"

#include <algorithm>
#include <set>
#include <cmath>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

void ClientApp::update_session() {
    // The map connection dropped: log in again (reconnect.hpp) and
    // start the session over with a fresh Online, so units, effects,
    // statuses and windows tied to the old one go away.
    if (online && !online->connected() && reconnect) {
        // A plugin that plays from its settings file has nobody at the keyboard to press F12.
        reconnect->keep_trying(game_api && !game_api->host().settings_source().empty() && !online->kicked_by_gm());
        if (!reconnect->active()) reconnect->lost(online->status(), online->may_retry());
        if (auto session = reconnect->update()) {
            const auto zone_map = map_stem(session->ticket.zone.map);
            if (zone_map != world.name) {
                // review client#21: a missing or broken map ends the game
                // cleanly (finish(), then run() closes the window) instead
                // of throwing out of run().
                try {
                    enter(world, files, zone_map);
                } catch (const std::exception& error) {
                    std::cerr << "reconnect: cannot load " << zone_map << ": " << error.what() << '\n';
                    result = 1;
                    running = false;
                    session_failed = true;
                    return;
                }
            }
            if (session->ticket.character.speed) hero.speed = session->ticket.character.speed;
            if (db) {
                if (auto rebuilt = resolve_look(*db, files, session->ticket.character.look,
                                                session->ticket.character.name)) {
                    doll = std::move(rebuilt);
                }
            }
            if (game_api) game_api->leave(); // agent
            online.reset();
            online.emplace(options, std::move(session->ticket), std::move(session->link));
            if (db) online->db = &*db;
            load_online_messages(); // review full A2: as init() does for the first login
            playing_effects.clear();
            pending_sounds.clear();
            hits.clear();
            aiming.reset();
            dragged_item.reset();
            dragged_skill.reset();
            dragged_cart_slot.reset();
            dragged_storage_slot.reset();
            npc_window.place.visible = false;
            if (shop.place.visible) shop.close();
            trade_window.close();
            storage_window.visible = cart_window.visible = false;
            death_notice.hide();
            invite_box.hide(), friend_box.hide(), guild_box.hide(), ally_box.hide(), trade_box.hide();
            family_box.hide(); // fx-family
            inventory_shown = skills_shown = storage_shown = cart_shown = trade_shown = room_shown = ~0u;
            hero_look_shown = 0;
            cutin_shown = 0;
            // review full A2: the new Online starts at cutin_version 0, so the
            // old illustration would never be cleared by render_windows().
            cutin_image = {};
            // review client#37: a quantity box or a chat line typed for the
            // old session (the login screen also stopped text input).
            amount_prompt.close();
            chat.cancel_input();
            if (!game_windows.typing()) SDL_StopTextInput(window);
            // review full A2 / client#11: the wait (or the login screen) is not one time step.
            last = SDL_GetTicksNS();
        }
    }
    if (online && reconnect && online->ready()) reconnect->settled();
    if (reconnect && reconnect->window_closed()) running = false; // --on-disconnect login, window closed
    // --disconnect-test: drop the map socket once, a while after entering.
    if (online && options.disconnect_test_s > 0 && online->ready()) {
        if (disconnect_test_at == 0) disconnect_test_at = double(SDL_GetTicks()) + options.disconnect_test_s * 1000;
        else if (disconnect_test_at > 0 && double(SDL_GetTicks()) >= disconnect_test_at) {
            online->drop_link("--disconnect-test closed the socket");
            disconnect_test_at = -1;
        }
    }
    // Chat tab changes are saved with the settings (chat_tabs.hpp).
    if (chat.tabs.version() != chat_tabs_seen) {
        if (chat_tabs_seen != ~0u) ++game_windows.settings.version;
        chat_tabs_seen = chat.tabs.version();
    }
    // Escape menu (equip_misc_data.hpp): ZC_RESTART_ACK 1 goes back to
    // the character screen (run() again, see main()); leaving ends the loop.
    if (online && online->equip_misc.to_char_select) {
        char_select_resume = online->ticket().login;
        running = false;
    }
    if (online && online->equip_misc.quit_now) running = false;
    // Settings window and /bgm, /sound (game_windows.hpp): music on
    // or off, volumes (Preferences/Audio.js BGM.volume, Sound.volume).
    if (settings_applied != game_windows.settings.version + 1) {
        settings_applied = game_windows.settings.version + 1;
        const auto& s = game_windows.settings;
        if (!s.bgm) bgm.reset();
        else if (!bgm) bgm = make_bgm(options.bgm_dir, files, audio.device(), options.trace);
        if (bgm) bgm->set_volume(float(s.bgm_volume) / 100.f);
        audio.set_volume(s.sound ? float(s.sound_volume) / 100.f : 0.f);
        ui_scale::apply_setting(window, s.ui_scale); // dpi-scale: the settings window's interface scale
        ui::set_window_opacity(s.window_opacity);     // window-alpha: cached windows go stale and redraw
        window_chrome::set_glow(s.window_glow, s.glow_style); // glow-styles
        hd_pack::set_enabled(s.hd_textures);          // hd_pack.hpp
        // hd_pack.hpp: the shown map switches at once (user request
        // 2026-12-09); a no-op without a pack (active() stays null).
        if (world.renderer && world.renderer->hd_layer() != hd_pack::active()) {
            const auto done = world.renderer->switch_hd_layer(hd_pack::active());
            const auto& stats = world.renderer->stats();
            std::cerr << "HD pack: " << world.name << " switched " << (hd_pack::active() ? "on" : "off") << ", "
                      << done.replaced << " of " << done.read << " textures read again, " << stats.hd_textures
                      << " from the pack, " << stats.texture_bytes / (1024 * 1024) << " MiB, " << int(done.ms)
                      << " ms\n";
        }
        if (s.version != prefs_version) save_prefs(); // a change from the settings or shortcut window
    }
    // entity-fx: GraphicsOption.js onUpdateScreenSize / onUpdateFPSLimit / onToggleGameCursor.
    if (graphics_applied != game_windows.graphics.options.version) {
        const auto& g = game_windows.graphics.options;
        [[maybe_unused]] const bool first = graphics_applied == ~0u;
        graphics_applied = g.version;
        const auto size = graphics_option::screen_sizes[std::size_t(std::clamp(g.screen, 0, 7))];
        if (size.w == 0) {
            SDL_SetWindowFullscreen(window, true);
        } else if (size.w > 0) {
            SDL_SetWindowFullscreen(window, false);
            SDL_SetWindowSize(window, size.w, size.h);
        }
        // "match display": vsync. A driver may refuse it, or take it and not wait (frame_pace.hpp SyncWatch).
        swap_waits = SDL_GL_SetSwapInterval(g.fps_limit < 0 ? 1 : 0) && g.fps_limit < 0;
        sync_watch.restart();
        // cursor: CursorManager.js (game_cursor.hpp) drawn over everything;
        // the system cursor when Graphics.cursor is off.
        cursor_rt.enabled = g.cursor;
        cursor_rt.apply(&files);
        if (options.trace) {
            std::cerr << "graphics: quality " << g.quality << " fps " << g.fps_limit << " effects "
                      << g.any_post() << " performance " << g.performance << '\n';
        }
    }
    if (bgm) {
        bgm->enter_map(world.name);
        bgm->update();
    }
}

void ClientApp::forget_units() {
    const auto gone = [&](std::uint32_t unit) { return unit != online->self() && !online->actors().contains(unit); };
    std::erase_if(body_sounds, [&](const auto& entry) { return gone(entry.first); });
    func_effects.body().forget(gone);
}

void ClientApp::give_twro_text() {
    if (!online || online->twro_text || options.appearance.empty()) return;
    if (!twro_loaded) {
        // twro_text.tsv beside appearance_db.json (tools/twro_text/build_twro_text.py).
        const auto file = table_file(options, "twro_text.tsv");
        twro_loaded = twro_text.load(file);
        if (*twro_loaded) {
            // What stays English, gathered while playing (342-twro-text-all.md §8).
            twro_text.set_missing_log(ro::data::log_file(file, "twro_text_missing.tsv"));
            std::cerr << "twro_text.tsv: " << twro_text.monsters() << " monsters, " << twro_text.npcs() << " NPCs, "
                      << twro_text.dialogue_rows() << " dialogue rows\n";
        }
    }
    if (!*twro_loaded) return;
    online->set_twro_text(twro_text, world);
    npc_window.translate = &twro_text;
    npc_window.item_name = [this](std::uint32_t id) {
        return online && online->window_data.item_name ? online->window_data.item_name(id) : std::string{};
    };
}

void ClientApp::update_online() {
    if (online) {
        // Not at the first draw: the message of the day comes with the first packets.
        give_twro_text();
        online->update(world, hero, [&](const std::string& name) {
            enter(world, files, name);
            last = SDL_GetTicksNS(); // review client#11: loading the map is not one time step
        });
        // An answered menu of a script that is over leaves nothing to look at (npc_dialog_rules::left_over).
        if (const double now = double(SDL_GetTicks());
            !npc_window.place.visible || npc_window.wait() != NpcWait::none || !npc_window.plain_text().empty()) {
            npc_quiet_since = now;
        } else if (npc_dialog_rules::left_over(NpcWait::none, false, now - npc_quiet_since)) {
            npc_window.reset();
        }
        // clientfix E: every map move closes the NPC windows, as roBrowserLegacy
        // MapRenderer.js setMap -> UIManager.removeComponents() does (NpcBox,
        // NpcMenu, NpcStore: their onRemove sends nothing). The dialog and
        // shop packets from before the move were dropped in
        // Online::on_zc_npcack_mapmove; the ones after it follow below.
        if (online->map_moves != npc_map_moves_seen) {
            npc_map_moves_seen = online->map_moves;
            // A script that waits for the player did not warp him, so it goes on waiting, and rathena lets nobody walk or
            // use an item before it has its answer (sd->npc_id; pc_cant_act). Seen with ro-agent: spoken to in the last
            // steps before a portal, and 36 seconds on one cell of pay_arche.
            npc_cancel();
            if (npc_window.place.visible || npc_window.npc()) npc_window.reset();
            if (shop.place.visible) shop.close();
            amount_prompt.close();
            if (!game_windows.typing() && !chat.typing) SDL_StopTextInput(window);
            // clientfix B: MapRenderer.js setMap / MapEngine.js onMapChange
            // also free the old map's effects (EffectManager.free): ground
            // unit effects, auras and cast circles of units that are gone.
            // The map's own RSW effects stay (map_effects.cpp resets them on a
            // new map, keeps them on a warp within the same map).
            std::erase_if(playing_effects, [](const PlayingEffect& effect) { return effect.map_effect == 0; });
            procedural_fx.clear();
            forget_units();
            if (world.name != caches_map) {
                caches_map = world.name;
                actor_sprites.next_map(), effect_art.next_map(), audio.next_map();
            }
        } else if (const double now = double(SDL_GetTicks()); now - units_forgotten_ms > 10000) {
            units_forgotten_ms = now;
            forget_units();
        }
        // entity-fx: ZC_AUTORUN_SKILL (Skill.js onAutoCastSkill ->
        // SkillWindow.useSkill): self skills go at once, the others aim.
        if (const auto skill = online->fx.take_autorun()) {
            if (options.trace) std::cerr << "autorun skill " << skill->skill << " level " << skill->level << '\n';
            const auto aim = std::exchange(item_aim, std::nullopt);
            const bool ground = (skill->type & ro::protocol::inf_ground) != 0;
            if (skill->type & ro::protocol::inf_self) {
                online->use_skill(skill->skill, online->self(), hero, world, skill->level, skill->range);
            } else if (skill->type && aim && double(SDL_GetTicks()) <= aim->until_ms && ground == aim->cell.has_value()) {
                if (ground) online->use_skill_ground(skill->skill, *aim->cell, hero, world, skill->level, skill->range);
                else online->use_skill(skill->skill, aim->unit, hero, world, skill->level, skill->range);
            } else if (skill->type && !aim) {
                aiming = Aim{skill->skill, ground, online->skill_name(skill->skill), skill->level, skill->range};
            }
        }
        if (db) {
            auto& pet_looks = online->window_data.pet_looks_changed;
            online->resolve_pending_.insert(online->resolve_pending_.end(), pet_looks.begin(), pet_looks.end());
            pet_looks.clear();
            for (const auto id : online->resolve_pending_) {
                const auto it = online->actors().find(id);
                if (it == online->actors().end()) continue;
                auto& actor = it->second;
                actor.player_body = is_player_body(*db, actor.info.look.job);
                if (actor.player_body) {
                    if (auto doll = resolve_look(*db, files, actor.info.look, actor.info.name, actor.info.option,
                                                 online->all_riding(id))) {
                        actor.doll = std::make_shared<const ro::ResolvedAppearance>(std::move(*doll));
                    }
                } else {
                    // A pet with its accessory on is drawn with another .act (Pet.js onPetInformationUpdate case 3).
                    std::string act;
                    const auto& worn = online->window_data.pet_accessories;
                    if (const auto item = worn.find(id); item != worn.end() && int(actor.info.kind) == 7) {
                        const auto& acts = online->companions.pets.accessory_acts;
                        if (const auto found = acts.find(item->second); found != acts.end()) act = found->second;
                    }
                    actor.doll = actor_sprites.get(*db, files, actor.info.look.job, act);
                }
            }
        }
        online->resolve_pending_.clear();
        for (const auto& [id, number] : online->window_data.pet_performances) {
            const auto it = online->actors().find(id);
            if (it == online->actors().end() || it->second.motion.dead()) continue;
            // Pet.js onPetInformationUpdate case 4: PERF1..3 and SPECIAL (EntityAction.js TYPE_PET: 6, 7, 8, 5), then IDLE.
            constexpr std::size_t groups[]{6, 7, 8, 5};
            actor_motion::Step act, stand;
            act.other_action = groups[(number - 1) % 4];
            stand.idle = true;
            it->second.motion.play({act, stand});
        }
        online->window_data.pet_performances.clear();
        for (const auto id : online->item_pending_) {
            const auto it = online->items().find(id);
            if (it == online->items().end()) continue;
            auto& item = it->second;
            const auto item_id = item.info.item_id;
            if (db) {
                item.doll = item_sprites.get(*db, files, item_id);
                if (const auto info = db->item_appearance(item_id)) item.name = info->display_name;
            }
            if (item.name.empty()) item.name = fallback_names::item(item_id);
            online->item_names[item_id] = item.name;
            if (options.trace) {
                std::cerr << "item " << id << " (" << item_id << " " << item.name << ") at (" << item.info.at.x
                          << ", " << item.info.at.y << ")" << (item.doll ? "" : " no sprite") << '\n';
            }
        }
        online->item_pending_.clear();
        if (inventory_shown != online->inventory_version()) {
            inventory_shown = online->inventory_version();
            std::vector<InventoryWindow::Entry> entries;
            for (const auto& [index, item] : online->inventory()) {
                InventoryWindow::Entry entry{item, {}, icon_of(item.item_id)};
                if (const auto info = db ? db->item_appearance(item.item_id) : std::nullopt) {
                    entry.name = info->display_name;
                }
                if (entry.name.empty()) entry.name = fallback_names::item(item.item_id);
                online->item_names[item.item_id] = entry.name;
                entries.push_back(std::move(entry));
            }
            equip_window.set_entries(entries);
            inventory.set_entries(std::move(entries));
        }
        if (hero_look_shown != online->hero_look_version() && db) {
            hero_look_shown = online->hero_look_version();
            if (auto rebuilt = resolve_look(*db, files, online->hero_look(), online->ticket().character.name,
                                            online->self_state.option,
                                            online->all_riding(online->ticket().login.account_id))) {
                doll = std::move(rebuilt);
            }
        }
        // The cooldown fan (cooldowns.hpp): windows draw again when a fan moves a step.
        const double cooldown_now = double(SDL_GetTicks());
        const auto cooldown_key = online->cooldowns.key(cooldown_now);
        const auto step = [](std::optional<float> passed) {
            return passed ? int(*passed * float(Cooldowns::steps)) : -1;
        };
        inventory.set_cooldowns(
            [&cooldowns = online->cooldowns, cooldown_now](std::uint32_t id) {
                return cooldowns.item_share(id, cooldown_now);
            },
            cooldown_key);
        skill_window.set_cooldowns(
            [&cooldowns = online->cooldowns, cooldown_now](std::uint32_t id) {
                return cooldowns.skill_share(std::uint16_t(id), cooldown_now);
            },
            cooldown_key);
        {
            std::array<HotkeyBar::Slot, HotkeyBar::total> shown{};
            for (int i = 0; i < HotkeyBar::total; ++i) {
                // ui-polish: four rows; each slot shows its current key (ShortCut.js getHotKeyString).
                if (const auto combo = game_windows.bindings.current(ui_polish::hotkey_control_name(i))) {
                    shown[std::size_t(i)].key = combo->key ? combo->text() : "";
                }
                const auto index = std::size_t(i);
                if (index >= online->hotkeys().size()) continue;
                const auto& key = online->hotkeys()[index];
                if (!key.id) continue;
                auto& slot = shown[std::size_t(i)];
                slot.empty = false;
                if (key.skill) {
                    const auto* info = db ? db->skill(std::uint16_t(key.id)) : nullptr;
                    slot.icon = info ? skill_icon(info->aegis) : nullptr;
                    slot.name = info && !info->name.empty() ? info->name : online->skill_name(std::uint16_t(key.id));
                    const auto known = online->skills().find(std::uint16_t(key.id));
                    slot.corner = known != online->skills().end() ? std::to_string(known->second.level) : "";
                    slot.cooldown = step(online->cooldowns.skill_share(std::uint16_t(key.id), cooldown_now));
                } else {
                    slot.icon = icon_of(key.id);
                    if (const auto found = online->item_names.find(key.id); found != online->item_names.end()) {
                        slot.name = found->second;
                    } else if (const auto look = db ? db->item_appearance(key.id) : std::nullopt) {
                        slot.name = look->display_name;
                    }
                    int amount = 0;
                    for (const auto& [at, item] : online->inventory()) {
                        if (item.item_id == key.id) amount += item.amount;
                    }
                    slot.corner = std::to_string(amount);
                    slot.cooldown = step(online->cooldowns.item_share(key.id, cooldown_now));
                }
            }
            hotbar.set_slots(shown);
        }
        // --skill-scroll-test: one wheel step down over the skill window.
        if (options.skill_scroll_test && !skill_scroll_done && online->ready() && skill_window.place.visible) {
            if (const auto at = skill_window.toggle_centre()) {
                SDL_Event wheel{};
                wheel.type = SDL_EVENT_MOUSE_WHEEL;
                wheel.wheel.y = -1;
                wheel.wheel.mouse_x = (*at)[0];
                wheel.wheel.mouse_y = (*at)[1];
                SDL_PushEvent(&wheel);
                skill_scroll_done = true;
                std::cerr << "skill window scrolled\n";
            }
        }
        // --skill-hotkey-test: press on the skill (list or tree view),
        // let go over F1, then press F1.
        if (options.skill_hotkey_test && online->ready() && skill_window.place.visible && skill_hotkey_step < 2 &&
            double(SDL_GetTicks()) >= skill_hotkey_next) {
            if (skill_hotkey_step == 0) {
                if (const auto at = skill_window.row_centre(options.skill_hotkey_test, false)) {
                    push_click(*at, 1);
                    SDL_Event release{};
                    release.type = SDL_EVENT_MOUSE_BUTTON_UP;
                    release.button.button = SDL_BUTTON_LEFT;
                    const auto target = hotbar.slot_centre(0);
                    release.button.x = target[0];
                    release.button.y = target[1];
                    SDL_PushEvent(&release);
                    skill_hotkey_step = 1;
                    skill_hotkey_next = double(SDL_GetTicks()) + 1500;
                    std::cerr << "skill " << options.skill_hotkey_test << " dragged to F1\n";
                }
            } else {
                SDL_Event key{};
                key.type = SDL_EVENT_KEY_DOWN;
                key.key.key = SDLK_F1;
                key.key.down = true;
                SDL_PushEvent(&key);
                skill_hotkey_step = 2;
            }
        }
        // --hotkey-test: drag the item onto F1, then press F1.
        if (options.hotkey_test && online->ready() && inventory.visible && hotkey_test_step < 2 &&
            double(SDL_GetTicks()) >= hotkey_test_next) {
            if (hotkey_test_step == 0) {
                for (const auto& [index, item] : online->inventory()) {
                    if (item.item_id != options.hotkey_test) continue;
                    inventory.set_tab(InventoryWindow::tab_of(item));
                    if (const auto at = inventory.slot_centre(index)) {
                        push_click(*at, 1);
                        SDL_Event release{};
                        release.type = SDL_EVENT_MOUSE_BUTTON_UP;
                        release.button.button = SDL_BUTTON_LEFT;
                        const auto target = hotbar.slot_centre(0);
                        release.button.x = target[0];
                        release.button.y = target[1];
                        SDL_PushEvent(&release);
                        hotkey_test_step = 1;
                        hotkey_test_next = double(SDL_GetTicks()) + 1500;
                    }
                    break;
                }
            } else {
                SDL_Event key{};
                key.type = SDL_EVENT_KEY_DOWN;
                key.key.key = SDLK_F1;
                key.key.down = true;
                SDL_PushEvent(&key);
                hotkey_test_step = 2;
            }
        }
        // --equip-test: wear the item by double-clicking it, then take
        // it off from the equipment window.
        if (options.equip_test && online->ready() && double(SDL_GetTicks()) >= equip_test_next) {
            for (const auto& [index, item] : online->inventory()) {
                if (item.item_id != options.equip_test) continue;
                // Two toggles: a worn item comes off from the equipment
                // window, a loose one goes on from the inventory.
                if (equip_test_off) break;
                if (item.wear_state) {
                    equip_window.place.visible = true;
                    if (const auto at = equip_window.row_centre(index)) push_click(*at, 2);
                } else if (inventory.visible) {
                    inventory.set_tab(InventoryWindow::tab_of(item));
                    if (const auto at = inventory.slot_centre(index)) push_click(*at, 2);
                }
                equip_test_off = equip_test_on;
                equip_test_on = true;
                equip_test_next = double(SDL_GetTicks()) + 1500;
                break;
            }
        }
        // --drop-test: drag the item out of the window and drop one.
        if (options.drop_test && !drop_test_done && online->ready() && inventory.visible) {
            for (const auto& [index, item] : online->inventory()) {
                if (item.item_id != options.drop_test || item.wear_state) continue;
                inventory.set_tab(InventoryWindow::tab_of(item));
                if (const auto at = inventory.slot_centre(index)) {
                    push_click(*at, 1);
                    SDL_Event release{};
                    release.type = SDL_EVENT_MOUSE_BUTTON_UP;
                    release.button.button = SDL_BUTTON_LEFT;
                    release.button.x = 640;
                    release.button.y = 420;
                    SDL_PushEvent(&release);
                    drop_test_done = true;
                }
                break;
            }
        }
        if (amount_prompt.visible && options.drop_test && drop_test_done) {
            amount_prompt.backspace();
            amount_prompt.backspace();
            amount_prompt.backspace();
            amount_prompt.type("1");
            push_click(amount_prompt.ok_centre(), 1);
        }
        inventory.set_weight(online->weight(), online->max_weight());
        inventory.favorites = true; // shops_inv: favourite tab, item count / limit, expansion button
        inventory.set_capacity(int(online->inventory().size()), online->shops_inv.capacity());
        inventory.set_heavy_percent(online->fx.overweight_percent()); // entity-fx
        // The character in the equipment window, redrawn when the hero's look
        // changes (EquipMiscData::render_doll, set in client_actions.cpp).
        // Animated as on the character select screen: ready to fight (action
        // 4, CharSelectCommon.js moveCursorTo), redrawn when the frame or the
        // look changes.
        if (equip_window.place.visible && online->equip_misc.animate_doll) {
            const auto doll = online->equip_misc.animate_doll(online->hero_look(), 4, 0, double(SDL_GetTicks()));
            if (doll.image && (equip_doll_shown != online->hero_look_version() || !equip_doll_drawn ||
                               equip_doll_frame != doll.frame)) {
                equip_doll_shown = online->hero_look_version();
                equip_doll_drawn = true;
                equip_doll_frame = doll.frame;
                equip_window.set_doll(*doll.image);
            }
        }
        equip_window.set_off_button(EntityFx::shows_off_button(online->has_cart(), online->self_state.option));
        if (skills_shown != online->skills_version()) {
            skills_shown = online->skills_version();
            std::vector<SkillWindow::Entry> entries;
            for (const auto& [id, skill] : online->skills()) {
                const auto* info = db ? db->skill(id) : nullptr;
                entries.push_back({skill, info, skill_icon(info ? info->aegis : skill.name)});
            }
            skill_window.set_entries(std::move(entries));
        }
        // Tree view pages for the hero's job (skilltreeview.lub).
        // Also rebuilt when the skill list changes, for the "other" page.
        if (db && (skill_tree_job != online->sheet().job || skill_tree_skills != online->skills_version())) {
            skill_tree_job = online->sheet().job;
            skill_tree_skills = online->skills_version();
            std::vector<SkillWindow::TreePage> pages;
            std::set<std::uint16_t> placed;
            for (const auto* page : db->skill_tree_pages(skill_tree_job)) {
                SkillWindow::TreePage shown{page->name, {}};
                for (const auto& [slot, skill] : page->cells) {
                    shown.slots[slot] = std::uint16_t(skill);
                    placed.insert(std::uint16_t(skill));
                    if (const auto* info = db->skill(skill)) {
                        shown.icons[std::uint16_t(skill)] = skill_icon(info->aegis);
                        shown.infos[std::uint16_t(skill)] = info; // the unlisted rows' names and descriptions
                    }
                }
                pages.push_back(std::move(shown));
            }
            // Skills the server lists that no page places (quest and platinum
            // skills, skills twRO's skilltreeview.lub leaves out): their own
            // page, so every learned skill shows in the tree view too. The
            // list view (ShortCut-like rows) already shows them all.
            SkillWindow::TreePage other{"其他", {}};
            other.extra = true;
            int slot = 0;
            for (const auto& [id, skill] : online->skills()) {
                if (placed.contains(id)) continue;
                other.slots[slot++] = id;
                if (const auto* info = db->skill(id)) other.icons[id] = skill_icon(info->aegis);
            }
            if (!other.slots.empty()) pages.push_back(std::move(other));
            // skill-tree lines: each placed skill's prerequisites, the hero's
            // job's own list first, then its line's (NeedSkillList), else the
            // common one (_NeedSkillList).
            std::vector<std::uint32_t> line_jobs{skill_tree_job};
            const auto tree_pages = db->skill_tree_pages(skill_tree_job);
            for (auto it = tree_pages.rbegin(); it != tree_pages.rend(); ++it) line_jobs.push_back((*it)->job);
            SkillWindow::Needs needs;
            for (const auto& page : pages) {
                for (const auto& [slot, skill] : page.slots) {
                    const auto* info = db->skill(skill);
                    if (!info) continue;
                    const auto* list = &info->needs;
                    for (const auto job : line_jobs) {
                        if (const auto found = info->job_needs.find(job); found != info->job_needs.end()) {
                            list = &found->second;
                            break;
                        }
                    }
                    for (const auto& [need, level] : *list) needs[skill].emplace_back(std::uint16_t(need), level);
                }
            }
            skill_window.set_needs(std::move(needs));
            skill_window.set_tree(std::move(pages));
            if (options.skill_tree && !skill_window.tree_view()) skill_window.toggle_view();
        }
        skill_window.set_points(online->sheet().get(ro::protocol::sp_skill_point));
        { // skill-tree lines: the skill under the mouse (tree view, window on top there)
            const auto picked = skill_window.pick(mouse_x, mouse_y);
            const bool over = picked.part == SkillWindow::Pick::Part::row || picked.part == SkillWindow::Pick::Part::plus;
            skill_window.set_hover(over && skill_window.tree_view() && on_top(MainLayer::skill, mouse_x, mouse_y)
                                       ? std::optional<std::uint16_t>(picked.skill)
                                       : std::nullopt);
        }
        // --skill-up-test / --skill-use-test: click in the skill window once.
        const auto click_at = [](std::array<float, 2> at, int clicks) {
            SDL_Event click{};
            click.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
            click.button.button = SDL_BUTTON_LEFT;
            click.button.down = true;
            click.button.clicks = std::uint8_t(clicks);
            click.button.x = at[0];
            click.button.y = at[1];
            SDL_PushEvent(&click);
        };
        if (options.skill_tab_test >= 0 && !skill_tab_done && online->ready() && skill_window.place.visible) {
            if (const auto at = skill_window.tab_centre(options.skill_tab_test)) {
                push_click(*at, 1);
                std::cerr << "skill tree tab " << options.skill_tab_test << " clicked\n";
                skill_tab_done = true;
            }
        }
        if (options.skill_toggle_test && !skill_toggle_done && online->ready() && skill_window.place.visible) {
            if (const auto at = skill_window.toggle_centre()) {
                push_click(*at, 1);
                std::cerr << "skill view button clicked\n";
                skill_toggle_done = true;
            }
        }
        if (options.skill_up_test && !skill_up_done && online->ready() && skill_window.place.visible &&
            online->sheet().get(ro::protocol::sp_skill_point) > 0) {
            if (const auto at = skill_window.row_centre(options.skill_up_test, true)) {
                push_click(*at, 1);
                skill_up_done = true;
            }
        }
        if (options.skill_use_test && !skill_use_done && online->ready() && skill_window.place.visible) {
            if (const auto at = skill_window.row_centre(options.skill_use_test, false)) {
                push_click(*at, 2);
                skill_use_done = true;
            }
        }
        if (!options.skill_ground_test.empty() && skill_ground_at < options.skill_ground_test.size() &&
            online->ready() && double(SDL_GetTicks()) >= skill_ground_next) {
            if (skill_ground_next == 0) {
                skill_ground_next = double(SDL_GetTicks()) + 3000; // let the map settle first
            } else {
                const auto& text = options.skill_ground_test;
                const auto end = std::min(text.find('|', skill_ground_at), text.size());
                const auto entry = text.substr(skill_ground_at, end - skill_ground_at);
                skill_ground_at = end + 1;
                skill_ground_next = double(SDL_GetTicks()) + 3000;
                const auto colon = entry.find(':'), comma = entry.find(',');
                if (colon != std::string::npos && comma != std::string::npos) {
                    const auto id = std::uint16_t(std::stoul(entry.substr(0, colon)));
                    const int dx = std::stoi(entry.substr(colon + 1, comma - colon - 1));
                    const int dy = std::stoi(entry.substr(comma + 1));
                    const ro::GridPoint cell{std::uint16_t(int(hero.cell.x) + dx), std::uint16_t(int(hero.cell.y) + dy)};
                    if (options.trace) {
                        std::cerr << "skill ground test " << id << " at " << cell.x << ',' << cell.y << '\n';
                    }
                    online->use_skill_ground(id, cell, hero, world);
                }
            }
        }
        if (options.skill_use_test && aiming && !skill_aim_done) {
            for (const auto& hit : hits) {
                if (hit.item || hit.player || hit.npc) continue;
                push_click({(hit.left + hit.right) / 2, (hit.top + hit.bottom) / 2}, 1);
                skill_aim_done = true;
                break;
            }
        }
        storage_window.visible = online->storage_open() && text;
        if (storage_shown != online->storage_version()) {
            storage_shown = online->storage_version();
            std::vector<InventoryWindow::Entry> entries;
            for (const auto& [index, item] : online->storage()) {
                InventoryWindow::Entry entry{item, {}, icon_of(item.item_id)};
                if (const auto info = db ? db->item_appearance(item.item_id) : std::nullopt) {
                    entry.name = info->display_name;
                }
                if (entry.name.empty()) entry.name = fallback_names::item(item.item_id);
                entries.push_back(std::move(entry));
            }
            storage_window.set_entries(std::move(entries));
            const auto count = online->storage_count();
            storage_window.set_footer("數量 " + std::to_string(count.amount) + " / " + std::to_string(count.max));
        }
        // --storage-test: put one in from the bag, take it back, close.
        if (options.storage_test && online->storage_open() && double(SDL_GetTicks()) >= storage_test_next &&
            storage_test_step < 3) {
            if (storage_test_step == 0) {
                for (const auto& [index, item] : online->inventory()) {
                    if (item.item_id != options.storage_test || item.wear_state) continue;
                    inventory.set_tab(InventoryWindow::tab_of(item));
                    if (const auto at = inventory.slot_centre(index)) {
                        push_click(*at, 2);
                        storage_test_step = 1;
                    }
                    break;
                }
                // Already stored by an earlier run: go straight to taking it out.
                if (storage_test_step == 0) {
                    for (const auto& [index, item] : online->storage()) {
                        if (item.item_id == options.storage_test) storage_test_step = 1;
                    }
                }
            } else if (storage_test_step == 1) {
                for (const auto& [index, item] : online->storage()) {
                    if (item.item_id != options.storage_test) continue;
                    storage_window.set_tab(InventoryWindow::tab_of(item));
                    if (const auto at = storage_window.slot_centre(index)) {
                        push_click(*at, 2);
                        storage_test_step = 2;
                    }
                    break;
                }
            } else {
                online->storage_close();
                storage_test_step = 3;
            }
            storage_test_next = double(SDL_GetTicks()) + 1500;
        }
        if (amount_prompt.visible && storage_test_step > 0 && storage_test_step < 3 &&
            (amount_prompt.purpose() == 2 || amount_prompt.purpose() == 3)) {
            for (int i = 0; i < 8; ++i) amount_prompt.backspace();
            amount_prompt.type("1");
            push_click(amount_prompt.ok_centre(), 1);
        }
        cart_window.visible = cart_wanted && online->has_cart() && text;
        if (cart_shown != online->cart_version()) {
            cart_shown = online->cart_version();
            std::vector<InventoryWindow::Entry> entries;
            for (const auto& [index, item] : online->cart()) {
                InventoryWindow::Entry entry{item, {}, icon_of(item.item_id)};
                if (const auto info = db ? db->item_appearance(item.item_id) : std::nullopt) {
                    entry.name = info->display_name;
                }
                if (entry.name.empty()) entry.name = fallback_names::item(item.item_id);
                entries.push_back(std::move(entry));
            }
            cart_window.set_entries(std::move(entries));
            const auto count = online->cart_count();
            cart_window.set_footer("數量 " + std::to_string(count.count) + " / " + std::to_string(count.max_count) +
                                   "　重量 " + std::to_string(count.weight / 10) + " / " +
                                   std::to_string(count.max_weight / 10));
        }
        // --storage-cart-test: bag -> cart, then drag cart -> storage,
        // storage -> cart, and take it back to the bag.
        // rathena refuses bag <-> cart while storage is open (pc_cant_act2),
        // so the first and last steps run with storage closed.
        if (options.storage_cart_test && cart_window.visible &&
            (online->storage_open() || storage_cart_step == 0 || storage_cart_step == 3) &&
            double(SDL_GetTicks()) >= storage_cart_next && storage_cart_step < 4) {
            const auto find = [&](const auto& items) -> std::optional<std::uint16_t> {
                for (const auto& [index, item] : items) {
                    if (item.item_id == options.storage_cart_test && !item.wear_state) return index;
                }
                return std::nullopt;
            };
            const auto drag = [&](InventoryWindow& from, InventoryWindow& to, std::uint16_t index,
                                  const ro::protocol::InventoryItem& item) {
                from.set_tab(InventoryWindow::tab_of(item));
                const auto at = from.slot_centre(index);
                if (!at) return false;
                push_click(*at, 1);
                push_release({to.x + 60.f, to.y + 60.f});
                return true;
            };
            if (storage_cart_step == 0) {
                if (!online->storage_open()) {
                    if (const auto index = find(online->inventory())) online->cart_put(*index, 1);
                    storage_cart_step = 1;
                }
            } else if (storage_cart_step == 1) {
                if (const auto index = find(online->cart());
                    index && drag(cart_window, storage_window, *index, online->cart().at(*index))) {
                    storage_cart_step = 2;
                }
            } else if (storage_cart_step == 2) {
                if (const auto index = find(online->storage());
                    index && drag(storage_window, cart_window, *index, online->storage().at(*index))) {
                    storage_cart_step = 3;
                }
            } else if (online->storage_open()) {
                online->storage_close();
            } else {
                if (const auto index = find(online->cart())) online->cart_take(*index, 1);
                storage_cart_step = 4;
            }
            storage_cart_next = double(SDL_GetTicks()) + 2500;
        }
        // --cart-test: put one in from the bag, take it back.
        if (options.cart_test && cart_window.visible && double(SDL_GetTicks()) >= cart_test_next &&
            cart_test_step < 2) {
            const auto& from = cart_test_step == 0 ? online->inventory() : online->cart();
            auto& window_of = cart_test_step == 0 ? inventory : cart_window;
            for (const auto& [index, item] : from) {
                if (item.item_id != options.cart_test || item.wear_state) continue;
                window_of.set_tab(InventoryWindow::tab_of(item));
                if (const auto at = window_of.slot_centre(index)) {
                    push_click(*at, 2);
                    ++cart_test_step;
                }
                break;
            }
            cart_test_next = double(SDL_GetTicks()) + 2500;
        }
        if (amount_prompt.visible && cart_test_step > 0 &&
            (amount_prompt.purpose() == 6 || amount_prompt.purpose() == 7)) {
            for (int i = 0; i < 8; ++i) amount_prompt.backspace();
            amount_prompt.type("1");
            push_click(amount_prompt.ok_centre(), 1);
        }
        if (online->deal_npc) {
            shop.choose(*online->deal_npc);
            online->deal_npc.reset();
        }
        const auto item_name = [&](std::uint32_t item_id) {
            std::string name;
            if (const auto info = db ? db->item_appearance(item_id) : std::nullopt) name = info->display_name;
            return name.empty() ? fallback_names::item(item_id) : name;
        };
        // shoptip56: what the item tooltip shows of a bag or cart item in a shop row.
        const auto with_item = [](ShopWindow::Row row, const ro::protocol::InventoryItem& item) {
            const auto source = item_tooltip::source_of(item);
            row.refine = source.refine;
            row.identified = source.identified;
            row.cards = source.cards;
            row.options = source.options;
            row.grade = source.grade;
            return row;
        };
        // Vending: the setup from the cart, a shop being browsed, the
        // hero's own shop and its "close" button.
        if (!shop.place.visible) {
            // The vending setup closed without "open shop": tell rathena, or
            // it keeps the hero in the pre-vending state and drops every
            // skill request (Vending.js cancel, clif_parse_OpenVending).
            if (vend_role == 1) online->vend_cancel_setup();
            vend_role = 0;
        }
        if (online->vend_slots) {
            std::vector<ShopWindow::Row> rows;
            for (const auto& [index, item] : online->cart()) {
                rows.push_back(with_item({item.item_id, index, item_name(item.item_id), icon_of(item.item_id), 0, item.amount, 0},
                                         item));
            }
            shop.show(ShopWindow::Mode::sell, std::move(rows));
            shop.heading = "開店：點物品設定數量和價格（最多 " + std::to_string(*online->vend_slots) + " 種）";
            shop.ok_label = "開店";
            vend_role = 1;
            online->vend_slots.reset();
        }
        if (!shop.place.visible && search_hits.size() && vend_role == 0 && online->store_search_open) {
            online->store_search_close(); // the window was closed some other way
            search_hits.clear();
        }
        if (online->store_search_result) {
            const auto& result = *online->store_search_result;
            search_hits = result.hits;
            std::vector<ShopWindow::Row> rows;
            for (std::size_t i = 0; i < search_hits.size(); ++i) {
                const auto& hit = search_hits[i];
                std::string name = item_name(hit.item_id);
                if (hit.refine) name = "+" + std::to_string(hit.refine) + " " + name;
                rows.push_back({hit.item_id, std::uint16_t(i), name + " x" + std::to_string(hit.amount) + "　" + hit.shop,
                                icon_of(hit.item_id), hit.price, hit.amount, 0});
                rows.back().refine = hit.refine; // shoptip56
            }
            shop.show(ShopWindow::Mode::buy, std::move(rows));
            shop.heading = std::string(online->store_search_effect ? "商店搜尋（點一項直接開店）" : "商店搜尋（點一項看位置）") +
                           "　剩 " + std::to_string(online->store_search_uses) + " 次";
            shop.ok_label = result.more ? "下一頁" : "關閉";
            store_search_more = result.more; // review full A4
            vend_role = 5;
            online->store_search_result.reset();
        }
        if (options.store_search_test && vend_role == 5 && !store_search_clicked && !shop.rows().empty() &&
            double(SDL_GetTicks()) >= vend_test_next) {
            if (vend_test_next == 0) {
                vend_test_next = double(SDL_GetTicks()) + 1500;
            } else {
                push_click(*shop.row_centre(0), 1);
                store_search_clicked = true;
            }
        }
        if (online->buystore_slots) {
            // Only items the hero already has can be wanted (rathena
            // buyingstore_create looks the item up in the bag).
            std::vector<ShopWindow::Row> rows;
            std::set<std::uint32_t> listed;
            for (const auto& [index, item] : online->inventory()) {
                if (item.equipment || !listed.insert(item.item_id).second) continue;
                rows.push_back(with_item({item.item_id, index, item_name(item.item_id), icon_of(item.item_id), 0, 9999, 0}, item));
            }
            shop.show(ShopWindow::Mode::sell, std::move(rows));
            shop.heading = "收購商店：點物品設定要收幾個和單價（最多 " + std::to_string(*online->buystore_slots) +
                           " 種）";
            shop.ok_label = "開店";
            vend_role = 3;
            online->buystore_slots.reset();
        }
        if (online->buystore_list) {
            // Rows are what the store wants and the hero has: the
            // index is the hero's bag index for the trade request.
            std::vector<ShopWindow::Row> rows;
            for (const auto& want : online->buystore_list->items) {
                for (const auto& [index, item] : online->inventory()) {
                    if (item.item_id != want.item_id || item.wear_state) continue;
                    rows.push_back(with_item({item.item_id, index, item_name(item.item_id), icon_of(item.item_id), want.price,
                                              std::min<int>(item.amount, want.amount), 0},
                                             item));
                    break;
                }
            }
            if (rows.empty()) {
                online->chat_lines.push_back({"這家收購商店要的東西你都沒有", ro::Rgba{255, 200, 120, 255}});
            }
            shop.show(ShopWindow::Mode::sell, std::move(rows));
            const auto sign = online->buystore_signs.find(online->buystore_list->account_id);
            shop.heading = "收購商店：" + (sign != online->buystore_signs.end() ? sign->second : std::string{}) +
                           "（上限 " + std::to_string(online->buystore_list->zeny_limit) + " z）";
            shop.ok_label = "賣出";
            vend_role = 4;
            buystore_from = online->buystore_list->account_id;
            buystore_id = online->buystore_list->store_id;
            online->buystore_list.reset();
        }
        if (online->my_buystore && buystore_box_shown != online->my_buystore_version) {
            buystore_box_shown = online->my_buystore_version;
            std::vector<std::string> lines;
            for (const auto& item : online->my_buystore->items) {
                lines.push_back(item_name(item.item_id) + " x" + std::to_string(item.amount) + "　" +
                                std::to_string(item.price) + " z");
            }
            lines.push_back("還能付 " + std::to_string(online->my_buystore->zeny_limit) + " Zeny");
            buystore_box.show("我的收購店：" + online->buystore_title, std::move(lines), "收攤");
            buystore_box.x = 8;
            buystore_box.y = 330;
        } else if (!online->my_buystore && buystore_box.visible) {
            buystore_box.hide();
            buystore_box_shown = ~0u;
        }
        // --buystore-test PRICE (buyer) and --buystore-sell-test AMOUNT (seller).
        if (options.buystore_test && vend_role == 3 && double(SDL_GetTicks()) >= vend_test_next) {
            if (buystore_test_step == 0 && shop.placed) { // live-verify: as --vend-test
                for (std::size_t i = 0; i < shop.rows().size(); ++i) {
                    if (shop.rows()[i].item_id != options.buystore_test_item) continue;
                    if (const auto at = shop.row_centre(int(i))) {
                        push_click(*at, 1);
                        buystore_test_step = 1;
                    }
                    break;
                }
            } else if (buystore_test_step == 1 && amount_prompt.visible && amount_prompt.purpose() == 8) {
                for (int i = 0; i < 12; ++i) amount_prompt.backspace();
                amount_prompt.type("2");
                push_click(amount_prompt.ok_centre(), 1);
                buystore_test_step = 2;
            } else if (buystore_test_step == 2 && amount_prompt.visible && amount_prompt.purpose() == 9) {
                for (int i = 0; i < 12; ++i) amount_prompt.backspace();
                amount_prompt.type(std::to_string(options.buystore_test));
                push_click(amount_prompt.ok_centre(), 1);
                buystore_test_step = 3;
            } else if (buystore_test_step == 3 && !amount_prompt.visible) {
                push_click(shop.button_centre(ShopWindow::Pick::Part::ok), 1);
                buystore_test_step = 4;
            }
            vend_test_next = double(SDL_GetTicks()) + 700;
        }
        if (options.buystore_sell_test && vend_role == 4 && double(SDL_GetTicks()) >= vend_test_next) {
            if (buystore_sell_step == 0 && !shop.rows().empty() && shop.placed) { // live-verify
                push_click(*shop.row_centre(0), 1);
                buystore_sell_step = 1;
            } else if (buystore_sell_step == 1 && amount_prompt.visible && amount_prompt.purpose() == 1) {
                for (int i = 0; i < 12; ++i) amount_prompt.backspace();
                amount_prompt.type(std::to_string(options.buystore_sell_test));
                push_click(amount_prompt.ok_centre(), 1);
                buystore_sell_step = 2;
            } else if (buystore_sell_step == 2 && !amount_prompt.visible) {
                push_click(shop.button_centre(ShopWindow::Pick::Part::ok), 1);
                buystore_sell_step = 3;
            }
            vend_test_next = double(SDL_GetTicks()) + 700;
        }
        if (vend_price_row && !amount_prompt.visible) {
            const auto row = *vend_price_row;
            vend_price_row.reset();
            if (row < int(shop.rows().size())) {
                amount_prompt.open(std::uint16_t(row), 1000000000, "單價 " + shop.rows()[std::size_t(row)].name,
                                   shop.place.x + 60, shop.place.y + 80, 9);
                SDL_StartTextInput(window);
            }
        }
        if (online->vend_list) {
            std::vector<ShopWindow::Row> rows;
            for (const auto& item : online->vend_list->items) {
                rows.push_back({item.item_id, item.index, item_name(item.item_id), icon_of(item.item_id), item.price,
                                item.amount, 0});
                // shoptip56: refine, cards, options and grade from ZC_PC_PURCHASE_ITEMLIST_FROMMC.
                auto& row = rows.back();
                row.refine = item.refine;
                row.identified = item.identified;
                row.cards = item.cards;
                row.options = item.options;
                row.grade = item.grade;
            }
            shop.show(ShopWindow::Mode::buy, std::move(rows));
            const auto sign = online->vend_signs.find(online->vend_list->account_id);
            shop.heading = "露天商店：" + (sign != online->vend_signs.end() ? sign->second : std::string{});
            vend_role = 2;
            vend_from = online->vend_list->account_id;
            vend_id = online->vend_list->vend_id;
            online->vend_list.reset();
        }
        if (online->vend_buy_result) {
            static const char* const why[] = {"購買完成", "Zeny 不夠", "超過負重", "", "庫存不足", "交易中不能買",
                                              "商店資料不符", "沒有販賣資料"};
            const auto code = *online->vend_buy_result;
            online->chat_lines.push_back({code < 8 ? why[code] : "購買失敗", code ? ro::Rgba{255, 120, 120, 255}
                                                                            : ro::Rgba{200, 255, 200, 255}});
            online->vend_buy_result.reset();
            if (vend_role == 2) shop.close();
        }
        if (online->my_vend && vend_box_shown != online->my_vend_version) {
            vend_box_shown = online->my_vend_version;
            std::vector<std::string> lines;
            for (const auto& item : online->my_vend->items) {
                lines.push_back(item_name(item.item_id) + " x" + std::to_string(item.amount) + "　" +
                                std::to_string(item.price) + " z");
            }
            if (lines.empty()) lines.push_back("全部賣完了");
            vend_box.show("我的商店：" + online->vend_title, std::move(lines), "收攤");
            vend_box.x = 8;
            vend_box.y = 200;
        } else if (!online->my_vend && vend_box.visible) {
            vend_box.hide();
            vend_box_shown = ~0u;
        }
        // --vend-test PRICE (seller) and --vend-buy-test AMOUNT (buyer).
        if (options.vend_test && vend_role == 1 && double(SDL_GetTicks()) >= vend_test_next) {
            // live-verify: wait for the window's first placement (centred
            // when drawn), or the click lands where the BasicInfo menu is.
            if (vend_test_step == 0 && !shop.rows().empty() && shop.placed) {
                push_click(*shop.row_centre(0), 1);
                vend_test_step = 1;
            } else if (vend_test_step == 1 && amount_prompt.visible && amount_prompt.purpose() == 8) {
                for (int i = 0; i < 12; ++i) amount_prompt.backspace();
                amount_prompt.type(std::to_string(shop.rows()[0].max));
                push_click(amount_prompt.ok_centre(), 1);
                vend_test_step = 2;
            } else if (vend_test_step == 2 && amount_prompt.visible && amount_prompt.purpose() == 9) {
                for (int i = 0; i < 12; ++i) amount_prompt.backspace();
                amount_prompt.type(std::to_string(options.vend_test));
                push_click(amount_prompt.ok_centre(), 1);
                vend_test_step = 3;
            } else if (vend_test_step == 3 && !amount_prompt.visible) {
                push_click(shop.button_centre(ShopWindow::Pick::Part::ok), 1);
                vend_test_step = 4;
            }
            vend_test_next = double(SDL_GetTicks()) + 700;
        }
        if (options.vend_buy_test && vend_role == 2 && double(SDL_GetTicks()) >= vend_test_next) {
            if (vend_buy_step == 0 && !shop.rows().empty() && shop.placed) { // live-verify
                push_click(*shop.row_centre(0), 1);
                vend_buy_step = 1;
            } else if (vend_buy_step == 1 && amount_prompt.visible && amount_prompt.purpose() == 1) {
                for (int i = 0; i < 12; ++i) amount_prompt.backspace();
                amount_prompt.type(std::to_string(options.vend_buy_test));
                push_click(amount_prompt.ok_centre(), 1);
                vend_buy_step = 2;
            } else if (vend_buy_step == 2 && !amount_prompt.visible) {
                push_click(shop.button_centre(ShopWindow::Pick::Part::ok), 1);
                vend_buy_step = 3;
            }
            vend_test_next = double(SDL_GetTicks()) + 700;
        }
        if (online->buy_list) {
            std::vector<ShopWindow::Row> rows;
            for (const auto& item : *online->buy_list) {
                rows.push_back({item.item_id, 0, item_name(item.item_id), icon_of(item.item_id),
                                item.discount_price, 30000, 0});
            }
            shop.show(ShopWindow::Mode::buy, std::move(rows));
            online->buy_list.reset();
        }
        if (online->sell_list) {
            std::vector<ShopWindow::Row> rows;
            for (const auto& offer : *online->sell_list) {
                const auto it = online->inventory().find(offer.index);
                if (it == online->inventory().end()) continue;
                rows.push_back(with_item({it->second.item_id, offer.index, item_name(it->second.item_id),
                                          icon_of(it->second.item_id), offer.overcharge, it->second.amount, 0},
                                         it->second));
            }
            shop.show(ShopWindow::Mode::sell, std::move(rows));
            online->sell_list.reset();
        }
        for (auto* result : {&online->buy_result, &online->sell_result}) {
            if (!*result) continue;
            const bool buying = result == &online->buy_result;
            static const char* const why[] = {"", "Zeny 不夠", "超過負重", "物品種類太多", "庫存不足"};
            const auto code = **result;
            std::string line = buying ? (code == 0 ? "購買完成" : "沒有買成：") : (code == 0 ? "賣出完成" : "沒有賣成");
            if (buying && code) line += code < 5 ? why[code] : "代碼 " + std::to_string(code);
            online->chat_lines.push_back({line, code ? ro::Rgba{255, 120, 120, 255} : ro::Rgba{200, 255, 200, 255}});
            // shops_inv: Store.js onBuyResult closes NpcStore, which sends
            // CZ_NPC_TRADE_QUIT; onSellResult marks it as already sent.
            if (buying && shop.place.visible && vend_role == 0) online->shops_inv.npc_trade_quit();
            shop.close();
            result->reset();
        }
        shop.set_zeny(online->sheet().get(ro::protocol::sp_zeny));
        // --shop-test buy|sell:ITEM_ID:AMOUNT
        if (!options.shop_test.empty() && shop.place.visible && double(SDL_GetTicks()) >= shop_test_next) {
            const auto first = options.shop_test.find(':'), second = options.shop_test.rfind(':');
            const bool selling = options.shop_test.starts_with("sell");
            const auto item_id = std::uint32_t(std::stoul(options.shop_test.substr(first + 1, second - first - 1)));
            const auto amount = options.shop_test.substr(second + 1);
            using Part = ShopWindow::Pick::Part;
            if (shop.mode() == ShopWindow::Mode::choose && shop_test_step == 0) {
                push_click(shop.button_centre(selling ? Part::sell : Part::buy), 1);
                shop_test_step = 1;
            } else if (shop.mode() != ShopWindow::Mode::choose && shop_test_step == 1) {
                for (int row = 0; row < int(shop.rows().size()); ++row) {
                    if (shop.rows()[std::size_t(row)].item_id != item_id) continue;
                    // review client#18: scroll from the top, at most once per row
                    // (scroll(-1) moves down only, so a row above the view never came).
                    shop.scroll(int(shop.rows().size()));
                    for (int n = 0; !shop.row_centre(row) && n < int(shop.rows().size()); ++n) shop.scroll(-1);
                    if (!shop.row_centre(row)) break;
                    push_click(*shop.row_centre(row), 1);
                    shop_test_step = 2;
                    break;
                }
            } else if (shop_test_step == 2 && amount_prompt.visible) {
                for (int i = 0; i < 8; ++i) amount_prompt.backspace();
                amount_prompt.type(amount);
                push_click(amount_prompt.ok_centre(), 1);
                shop_test_step = 3;
            } else if (shop_test_step == 3 && !amount_prompt.visible) {
                push_click(shop.button_centre(Part::ok), 1);
                shop_test_step = 4;
            }
            shop_test_next = double(SDL_GetTicks()) + 700;
        }
        for (auto dialog : online->dialogs) {
            if (dialog.kind == ro::protocol::NpcDialog::Kind::say) {
                // world_info: the <NAVI> links go to the navigation window. The
                // line keeps its tags: the twRO table's English has them (206
                // lines did not match once they were gone) and the NPC window
                // shows a link as its name (npc_markup.hpp).
                (void)game_windows.world_info.npc_line(dialog.message);
            }
            // "warp ...; close;": the close button comes after the map move took the window away. The script waits for
            // it (rathena sd->npc_id stays set, so no other NPC answers): press it, there is nothing left to read.
            if (NpcWindow::orphan_close(dialog, npc_window.place.visible)) {
                online->dialog_close(dialog.npc);
                continue;
            }
            twro_text.own_name = hero_name;
            npc_window.apply(dialog);
            gps_dialog(dialog); // gps: the Kafra pages it answers
            if (game_api) game_api->note_dialog(dialog); // agent
            using Wait = NpcWindow::Wait;
            if (npc_window.wait() == Wait::number || npc_window.wait() == Wait::text) SDL_StartTextInput(window);
        }
        online->dialogs.clear();
        run_gps(); // gps (client_gps.cpp)
        // --npc-test NAME[:1,2]: click the NPC, then answer like a player.
        if (!options.npc_test.empty() && online->ready()) {
            const auto colon = options.npc_test.find(':');
            const auto name = options.npc_test.substr(0, colon);
            std::vector<int> choices;
            if (colon != std::string::npos) {
                std::string rest = options.npc_test.substr(colon + 1);
                for (std::size_t at = 0; at < rest.size();) {
                    auto comma = rest.find(',', at);
                    if (comma == std::string::npos) comma = rest.size();
                    choices.push_back(std::atoi(rest.substr(at, comma - at).c_str()));
                    at = comma + 1;
                }
            }
            if (!npc_test_started) {
                for (const auto& hit : hits) {
                    if (!hit.npc) continue;
                    const auto actor = online->actors().find(hit.id);
                    if (actor == online->actors().end() ||
                        (ro::protocol::display_name(actor->second.info.name).find(name) == std::string::npos &&
                         ro::protocol::display_name(actor->second.server_name).find(name) == std::string::npos)) {
                        continue;
                    }
                    click_at({(hit.left + hit.right) / 2, (hit.top + hit.bottom) / 2}, 1);
                    npc_test_started = true;
                    npc_test_wait = double(SDL_GetTicks()) + 800;
                    break;
                }
            } else if (npc_window.place.visible && double(SDL_GetTicks()) >= npc_test_wait) {
                using Wait = NpcWindow::Wait;
                const auto wait = npc_window.wait();
                if (wait == Wait::menu) {
                    if (npc_test_choice < choices.size()) {
                        click_at(npc_window.option_centre(choices[npc_test_choice++]), 1);
                    } else {
                        npc_cancel();
                    }
                } else if (wait == Wait::number || wait == Wait::text) {
                    std::vector<std::string> inputs;
                    for (std::size_t at = 0; at <= options.npc_input.size() && !options.npc_input.empty();) {
                        auto bar = options.npc_input.find('|', at);
                        if (bar == std::string::npos) bar = options.npc_input.size();
                        inputs.push_back(options.npc_input.substr(at, bar - at));
                        at = bar + 1;
                    }
                    npc_window.type(npc_test_input < inputs.size() ? inputs[npc_test_input] : "1");
                    ++npc_test_input;
                    click_at(npc_window.button_centre(), 1);
                } else if (wait != Wait::none) {
                    click_at(npc_window.button_centre(), 1);
                }
                npc_test_wait = double(SDL_GetTicks()) + 600;
            }
        }
        if (!options.skill_sweep.empty() || options.sweep_args.contains("partner")) { // partner: "#stay_dead"
            for (const auto& said : online->chat_lines) {
                // The red of failure messages ({255, 120, 120} and the like).
                const bool error = said.color[0] >= 200 && said.color[1] <= 160 && said.color[2] <= 160;
                sweep_chat.emplace_back(said.text, error);
            }
        }
        for (auto& said : online->chat_lines) chat.add(std::move(said.text), said.color, said.filter);
        online->chat_lines.clear();
        if (!chat_test_done && online->ready() && (!options.chat_test.empty() || !options.whisper_test.empty())) {
            chat_test_done = true;
            for (std::size_t from = 0; from <= options.chat_test.size() && !options.chat_test.empty();) {
                const auto bar = options.chat_test.find("||", from);
                chat_test_queue.push_back(options.chat_test.substr(from, bar == std::string::npos ? bar : bar - from));
                if (bar == std::string::npos) break;
                from = bar + 2;
            }
            if (const auto colon = options.whisper_test.find(':'); colon != std::string::npos) {
                send_typed("/w " + options.whisper_test.substr(0, colon) + " " +
                           options.whisper_test.substr(colon + 1));
            }
        }
        if (!chat_test_queue.empty() && double(SDL_GetTicks()) >= chat_test_next) {
            send_typed(chat_test_queue.front());
            chat_test_queue.pop_front();
            chat_test_next = double(SDL_GetTicks()) + 2000;
        }
        // --stat-test: click the stat's "+" once there are points for it.
        if (options.stat_test && !stat_test_done && online->ready() && status_window.place.visible &&
            online->sheet().get(trait_panel::is_trait(options.stat_test) ? trait_panel::sp_trait_point
                                                                         : ro::protocol::sp_status_point) > 0) {
            const auto at = status_window.plus_centre(options.stat_test);
            SDL_Event click{};
            click.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
            click.button.button = SDL_BUTTON_LEFT;
            click.button.down = true;
            click.button.clicks = 1;
            click.button.x = at[0];
            click.button.y = at[1];
            SDL_PushEvent(&click);
            stat_test_done = true;
        }
        // --use-test: double-click the item's slot in the window, once.
        if (options.use_test && !use_test_done && online->ready() && inventory.visible) {
            for (const auto& [index, item] : online->inventory()) {
                if (item.item_id != options.use_test) continue;
                inventory.set_tab(InventoryWindow::tab_of(item));
                if (const auto at = inventory.slot_centre(index)) {
                    SDL_Event click{};
                    click.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
                    click.button.button = SDL_BUTTON_LEFT;
                    click.button.down = true;
                    click.button.clicks = 2;
                    click.button.x = (*at)[0];
                    click.button.y = (*at)[1];
                    SDL_PushEvent(&click);
                    use_test_done = true;
                }
                break;
            }
        }
        // --walk-to online: one move request once the map is loaded.
        // --auto-attack (testing): keep attacking the nearest monster on
        // screen by clicking the middle of its sprite, as a player would.
        if ((options.auto_attack || options.auto_pickup) && online->ready() && !online->target() &&
            !online->dead() && !online->picking_up()) {
            const Hit* nearest = nullptr;
            double best = 1e9;
            for (const bool items_pass : {true, false}) {
                if (items_pass ? !options.auto_pickup : !options.auto_attack) continue;
                for (const auto& hit : hits) {
                    if (hit.item != items_pass || hit.npc) continue;
                    const Character* spot = nullptr;
                    if (hit.item) {
                        const auto it = online->items().find(hit.id);
                        if (it == online->items().end() || online->refused.contains(hit.id) ||
                            online->requested(hit.id)) {
                            continue;
                        }
                        spot = &it->second.spot;
                    } else {
                        const auto it = online->actors().find(hit.id);
                        // Not a dying one (its death pose still shows).
                        if (it == online->actors().end() || it->second.remove_in_ms >= 0 || it->second.dying) continue;
                        spot = &it->second.motion;
                    }
                    const double d = std::hypot(spot->x - hero.x, spot->z - hero.z);
                    if (d < best) best = d, nearest = &hit;
                }
                if (nearest) break;
            }
            if (nearest && auto_click_cooldown <= 0) {
                SDL_Event click{};
                click.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
                click.button.button = SDL_BUTTON_LEFT;
                click.button.down = true;
                click.button.x = (nearest->left + nearest->right) / 2;
                click.button.y = (nearest->top + nearest->bottom) / 2;
                SDL_PushEvent(&click);
                auto_click_cooldown = 500;
            }
        }
        auto_click_cooldown -= ms_since_last;
        if (options.auto_attack && online->dead()) {
            dead_ms += ms_since_last;
            if (dead_ms > 3000) {
                online->respawn();
                dead_ms = -60000; // once a minute at most
            }
        } else if (dead_ms > 0) {
            dead_ms = 0;
        }
        // --sit-test: Insert key presses, through the normal key handler.
        if (options.sit_test_s > 0 && online->ready() && sit_presses < 2) {
            sit_test_ms += ms_since_last;
            if (sit_presses == 0 || sit_test_ms > options.sit_test_s * 1000) {
                SDL_Event key{};
                key.type = SDL_EVENT_KEY_DOWN;
                key.key.key = SDLK_INSERT;
                key.key.down = true;
                SDL_PushEvent(&key);
                ++sit_presses;
                sit_test_ms = 0;
            }
        }
        if (options.walk_to && !walk_requested && online->ready() &&
            (options.sit_test_s <= 0 || sit_presses >= 2)) {
            online->request_move(*options.walk_to, hero);
            walk_requested = true;
        }
    }
}

void ClientApp::begin_frame() {
    width = 0, height = 0;
    SDL_GetWindowSizeInPixels(window, &width, &height);
    // dpi-scale (ui_scale.hpp): from here width / height are logical
    // pixels (layout, mouse, screen positions); pixel_w / pixel_h the
    // framebuffer (viewport, scene buffer, screenshots).
    // review client#13: HP numbers, damage and chat make new labels all the
    // time; the ones not drawn for longest go (between frames, so no
    // reference into it is held).
    if (ui_scale::update(window)) name_images.clear();
    name_images.trim(24u << 20);
    pixel_w = width, pixel_h = height;
    width = ui_scale::logical(pixel_w, ui_scale::current());
    height = ui_scale::logical(pixel_h, ui_scale::current());
    const auto& altitude = world.map->altitude;
    const auto feet_height = altitude.height_at(hero.x, hero.z).value_or(0);
    // Camera.js processQuake (FUNC Quake rows): shake sideways.
    quake = func_effects.quake_side(double(SDL_GetTicks()));
    // mouse-walk: the camera aims where camera_follow left it (Camera.js
    // smooth follow); it moves on after hero.update below.
    const auto camera_aim = camera_follow.position({float(hero.x), feet_height, float(hero.z)});
    // hd2d: aim_camera (client_camera.cpp) is the old update unless an HD-2D camera option is on.
    aim_camera({camera_aim[0] + quake * camera.view[0], camera_aim[1], camera_aim[2] + quake * camera.view[8]}, -1);
    // mouse-walk: --walk-test mouse steps once the map is ready.
    if (walk_test.active() && (online ? online->ready() : frame_count > 30)) {
        const auto step = walk_test.next(double(SDL_GetTicks()));
        using Kind = mouse_walk::WalkTest::Step::Kind;
        if (step.kind == Kind::quit) running = false;
        const auto push = [&](Uint32 type) {
            SDL_Event e{};
            e.type = type;
            if (type == SDL_EVENT_MOUSE_MOTION) {
                e.motion.x = step.x, e.motion.y = step.y;
            } else {
                e.button.button = SDL_BUTTON_LEFT;
                e.button.down = type == SDL_EVENT_MOUSE_BUTTON_DOWN;
                e.button.clicks = 1;
                e.button.x = step.kind == Kind::up ? mouse_x : step.x;
                e.button.y = step.kind == Kind::up ? mouse_y : step.y;
            }
            SDL_PushEvent(&e);
        };
        if (step.kind == Kind::down || step.kind == Kind::move || step.kind == Kind::click) {
            push(SDL_EVENT_MOUSE_MOTION);
        }
        if (step.kind == Kind::down || step.kind == Kind::click) push(SDL_EVENT_MOUSE_BUTTON_DOWN);
        if (step.kind == Kind::up || step.kind == Kind::click) push(SDL_EVENT_MOUSE_BUTTON_UP);
        if (step.kind != Kind::none) {
            mouse_walk::trace().note(double(SDL_GetTicks()), "test step " + std::to_string(int(step.kind)) +
                                                                 " " + std::to_string(int(step.x)) + "," +
                                                                 std::to_string(int(step.y)));
        }
    }
}

void ClientApp::advance() {
    const auto now = SDL_GetTicksNS();
    ms = double(now - last) / 1e6;
    last = now;
    ms_since_last = ms;
    // review client#11: walking takes the whole step (absolute time, as
    // EntityWalk.js); what only animates takes at most 250 ms (frame_step.hpp).
    anim_ms = frame_step::animation(ms);
    hero.update(ms);
    // mouse-walk: hold to walk (MapEngine.js walkIntervalProcess), then the
    // camera follows the hero's new position this frame (Camera.js update).
    // sit-turn: a hold that outlives sitting down (Insert with the button
    // held) stops instead of standing the hero up again. 推論: roBrowser keeps
    // sending CZ_REQUEST_MOVE2, which rathena refuses while sitting
    // (unit_can_move), so the character stays seated there too.
    if (hold_walk.due(double(SDL_GetTicks()))) {
        if (hero.sitting) hold_walk.release();
        else walk_to_cursor(mouse_x, mouse_y, width, height);
    }
    {
        const Vec3 feet{float(hero.x), world.map->altitude.height_at(hero.x, hero.z).value_or(0), float(hero.z)};
        const auto aim = camera_follow.update(feet, anim_ms, cell_size);
        aim_camera({aim[0] + quake * camera.view[0], aim[1], aim[2] + quake * camera.view[8]}, anim_ms); // hd2d
    }
    mouse_walk::trace().frame(double(now) / 1e6, ms, hero.x, hero.z, int(hero.cell.x), int(hero.cell.y),
                              hero.walking(), camera_target); // mouse-walk
    if (online) {
        auto& actors = online->actors();
        for (auto it = actors.begin(); it != actors.end();) {
            it->second.motion.update(ms);
            if (it->second.remove_in_ms >= 0 && (it->second.remove_in_ms -= ms) < 0) {
                it = actors.erase(it);
            } else {
                ++it;
            }
        }
        const auto halts = hero.halts;
        online->later.run_due(double(SDL_GetTicks()), hero); // skill_hit_effects.hpp
        if (hero.halts != halts) hold_walk.hasten(double(SDL_GetTicks()));
        for (auto& popup : online->popups) popup.age_ms += anim_ms;
        for (auto& [id, said] : online->speech) said.age_ms += anim_ms;
        for (auto& [id, shown] : online->emotes) shown.age_ms += anim_ms;
        std::erase_if(online->emotes, [](const auto& entry) { return entry.second.age_ms > 3000; });
        std::erase_if(online->speech, [](const auto& entry) { return entry.second.age_ms > 5000; });
        for (auto& [id, cast] : online->casts) cast.elapsed_ms += ms;
        std::erase_if(online->casts, [](const auto& entry) {
            return entry.second.elapsed_ms > entry.second.total_ms + 500;
        });
        std::erase_if(online->popups, [](const Popup& popup) { return popup.age_ms > popup.life_ms; });
    }
}

void ClientApp::update_title() {
    ++frames;
    ++frame_count;
    title_timer += ms;
    if (title_timer >= 250) {
        // Map, cell, FPS and status are on screen now (SessionHud);
        // the title only names the client and the character or map.
        fps_shown = frames * 1000.0 / title_timer;
        const auto title = "仙境傳說 - " + (online ? ro::protocol::display_name(online->ticket().character.name)
                                                    : world.name);
        if (title != SDL_GetWindowTitle(window)) SDL_SetWindowTitle(window, title.c_str());
        title_timer = 0;
        frames = 0;
    }
}

void ClientApp::update_companions() {
    // Companion follow mode and skills waiting for range (companion_data.hpp).
    if (online) {
        CompanionData::View view;
        view.owner = hero.cell;
        view.owner_walking = hero.walking();
        const auto& wd = online->window_data;
        view.gid[CompanionData::homun] = wd.homun.known && !(wd.homun.flags & 2) ? wd.homun.gid : 0;
        view.gid[CompanionData::merc] = wd.merc.known ? wd.merc.gid : 0;
        view.range[CompanionData::homun] = wd.homun.range;
        view.range[CompanionData::merc] = wd.merc.range;
        view.cell_of = [&](std::uint32_t id) -> std::optional<ro::GridPoint> {
            if (id == online->self()) return hero.cell;
            const auto found = online->actors().find(id);
            // review U1: a unit in its death pose (kept 1.5 s after
            // ZC_NOTIFY_VANISH) is gone for the companions: no attacks on the
            // body, and follow mode goes on.
            if (found == online->actors().end() || found->second.motion.dead()) return std::nullopt;
            return found->second.motion.cell;
        };
        view.walking = [&](std::uint32_t id) {
            const auto found = online->actors().find(id);
            return found != online->actors().end() && found->second.motion.walking();
        };
        online->companions.update(double(SDL_GetTicks()), view);
        // homun_ai.hpp: attack / go back by itself (Client.homunAI, /homai,
        // Alt+T); verify-companions: the mercenary too (Client.mercAI, Ctrl+T).
        for (const auto who : {CompanionData::homun, CompanionData::merc}) {
            const bool homun = who == CompanionData::homun;
            // agent: a plugin in control gives the companions their orders.
            const int mode = game_api && game_api->plugin_controls()
                                 ? 0
                                 : std::clamp(homun ? game_windows.settings.homun_ai : game_windows.settings.merc_ai, 0, 2);
            HomunAi::View ai;
            ai.owner = online->self();
            ai.owner_cell = hero.cell;
            ai.homun = view.gid[who];
            if (ai.homun) ai.homun_cell = view.cell_of(ai.homun);
            ai.hp = homun ? wd.homun.hp : wd.merc.hp;
            ai.max_hp = homun ? wd.homun.max_hp : wd.merc.max_hp;
            ai.attacking = online->companions.attack_target(who);
            if (mode > 0) {
                for (const auto& [id, actor] : online->actors()) {
                    if (actor.info.kind != 5) continue; // 5: monster (clif_bl_type)
                    ai.monsters.push_back({id, actor.motion.cell, actor.motion.dead()});
                }
            }
            auto& brain = homun ? online->homun_ai : online->merc_ai;
            const auto decision = brain.update(double(SDL_GetTicks()), HomunAi::Mode(mode), ai);
            if (decision.what == HomunAi::Decision::What::attack) {
                online->companions.attack(who, decision.target);
            } else if (decision.what == HomunAi::Decision::What::retreat) {
                online->companions.retreat(who);
            }
            if (options.trace && decision.what != HomunAi::Decision::What::none) {
                std::cerr << (homun ? "homun ai: " : "merc ai: ")
                          << (decision.what == HomunAi::Decision::What::attack ? "attack " : "back to owner")
                          << (decision.target ? std::to_string(decision.target) : std::string()) << " ("
                          << decision.why << ")\n";
            }
        }
    }
}

} // namespace client
