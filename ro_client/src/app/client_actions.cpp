// ClientApp helpers that act for the player: window context, typed commands, shop, NPC, skills.
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "windows/standing_resurrection.hpp"
#include "world/look_to.hpp" // sit-turn
#include "world/target_snap.hpp"

#include <SDL3/SDL_clipboard.h>

#include <algorithm>
#include <cmath>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

// What the windows read; callers check online && text first.
WindowContext ClientApp::window_context() {
    WindowContext ctx{*text, online ? &online->window_data : nullptr, online ? &online->inventory() : nullptr};
    ctx.item_name = [&](std::uint32_t item_id) {
        const auto info = db ? db->item_appearance(item_id) : std::nullopt;
        return info ? info->display_name : std::string{};
    };
    ctx.item_icon = [this](std::uint32_t item_id) { return icon_of(item_id); };
    if (online && !online->window_data.item_name) online->window_data.item_name = ctx.item_name;
    if (online) {
        // Mail and refine windows (mail_refine_windows.hpp).
        ctx.mail = &online->mail_refine;
        online->mail_refine.zeny = online->sheet().get(ro::protocol::sp_zeny);
        online->mail_refine.self_name = online->ticket().character.name;
        if (!online->mail_refine.item_name) online->mail_refine.item_name = ctx.item_name;
    }
    ctx.companions = online ? &online->companions : nullptr;
    if (online) {
        // Escape, equipment view / switch, making lists (equip_misc_data.hpp).
        auto& misc = online->equip_misc;
        ctx.equip_misc = &misc;
        misc.db = db ? &*db : nullptr;
        misc.files = &files;
        misc.chat_tabs = &chat.tabs;
        misc.self_aid = online->self();
        misc.job = std::uint16_t(online->sheet().job);
        misc.dead = online->dead();
        misc.light_of_regene = online->statuses.contains(standing_resurrection::efst_light_of_regene);
        misc.hell_power = online->statuses.contains(standing_resurrection::efst_hellpower);
        misc.hero_look = online->hero_look();
        misc.equip_visible = equip_window.place.visible;
        misc.equip_x = equip_window.place.x;
        misc.equip_y = equip_window.place.y;
        misc.equip_w = equip_window.width();
        misc.equip_h = equip_window.height();
        SDL_GetWindowSizeInPixels(window, &misc.screen_w, &misc.screen_h);
        misc.screen_w = ui_scale::logical(misc.screen_w, ui_scale::current()); // dpi-scale
        misc.screen_h = ui_scale::logical(misc.screen_h, ui_scale::current());
        if (!misc.item_name) misc.item_name = ctx.item_name;
        if (!misc.find_player) {
            misc.find_player = [&](const std::string& name) -> std::optional<std::uint32_t> {
                if (name == online->ticket().character.name) return online->self();
                for (const auto& [id, actor] : online->actors()) {
                    if (actor.player_body && ro::protocol::display_name(actor.info.name) == name) return id;
                }
                return std::nullopt;
            };
        }
        if (!misc.render_doll) {
            // One standing frame (DollPose action 0), cached per look and direction.
            misc.render_doll = [&, cache = std::make_shared<std::map<std::string, ro::RasterImage>>()](
                                   const ro::protocol::Look& look, unsigned direction) -> ro::RasterImage {
                if (!db) return {};
                std::string key = std::to_string(direction);
                for (const auto v : {std::uint32_t(look.job), std::uint32_t(look.hair), look.weapon, look.shield,
                                     std::uint32_t(look.head_top), std::uint32_t(look.head_mid),
                                     std::uint32_t(look.head_bottom), std::uint32_t(look.robe),
                                     std::uint32_t(look.hair_palette), std::uint32_t(look.body_palette),
                                     std::uint32_t(look.sex)}) {
                    key += "/" + std::to_string(v);
                }
                if (const auto found = cache->find(key); found != cache->end()) return found->second;
                ro::RasterImage image;
                if (const auto art = resolve_look(*db, files, look, "doll")) {
                    ro::DollPose pose;
                    pose.character_direction = direction;
                    pose.idle_head_pose = true;
                    const auto commands = art->compose(pose);
                    image = ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
                        return asset < art->assets.size() ? &art->assets[asset].sprite : nullptr;
                    });
                }
                return cache->emplace(key, std::move(image)).first->second;
            };
        }
        if (!misc.animate_doll) {
            // As login_ui::DollCache::image: the look resolved once, each body
            // frame rasterized once.
            struct Cache {
                std::map<std::string, std::optional<ro::ResolvedAppearance>> looks;
                std::map<std::pair<std::string, std::size_t>, ro::RasterImage> frames;
            };
            misc.animate_doll = [&, cache = std::make_shared<Cache>()](const ro::protocol::Look& look, std::size_t action,
                                                                       unsigned direction, double elapsed_ms) {
                EquipMiscData::DollFrame out;
                if (!db) return out;
                std::string key = std::to_string(action) + "/" + std::to_string(direction);
                for (const auto v : {std::uint32_t(look.job), std::uint32_t(look.hair), look.weapon, look.shield,
                                     std::uint32_t(look.head_top), std::uint32_t(look.head_mid),
                                     std::uint32_t(look.head_bottom), std::uint32_t(look.robe),
                                     std::uint32_t(look.hair_palette), std::uint32_t(look.body_palette),
                                     std::uint32_t(look.sex)}) {
                    key += "/" + std::to_string(v);
                }
                auto found = cache->looks.find(key);
                if (found == cache->looks.end()) {
                    if (cache->looks.size() > 16) { // looks change rarely; keep the cache small
                        cache->looks.clear();
                        cache->frames.clear();
                    }
                    found = cache->looks.emplace(key, resolve_look(*db, files, look, "doll")).first;
                }
                if (!found->second) return out;
                const auto& art = *found->second;
                ro::DollPose pose;
                pose.base_action = action;
                pose.character_direction = direction;
                pose.elapsed_ms = elapsed_ms;
                pose.idle_head_pose = ro::is_head_pose_action(action);
                const auto frame = art.body_frame(pose);
                out.frame = frame ? frame->frame.frame : 0;
                auto image = cache->frames.find({key, out.frame});
                if (image == cache->frames.end()) {
                    const auto commands = art.compose(pose);
                    image = cache->frames
                                .emplace(std::pair{key, out.frame},
                                         ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
                                             return asset < art.assets.size() ? &art.assets[asset].sprite : nullptr;
                                         }))
                                .first;
                }
                out.image = &image->second;
                return out;
            };
        }
        // Cash shop, enchant, Laphine, carts (shop_enchant_windows.hpp).
        auto& shop = online->shop_enchant;
        ctx.shop = &shop;
        if (!shop.db.loaded() && !shop_db_path.empty()) shop.db.load(shop_db_path);
        shop.zeny = online->sheet().get(ro::protocol::sp_zeny);
        shop.base_level = int(online->sheet().get(ro::protocol::sp_base_level));
        shop.has_cart = online->has_cart();
        shop.cart_type = online->own_cart_type;
        shop.vending = online->my_vend.has_value();
        shop.char_id = online->ticket().character.char_id;
        shop.account_id = online->ticket().login.account_id;
        shop.in_guild = online->guild.id != 0;
        shop.guild_master = online->guild.is_master;
        shop.guild_name = online->guild.name;
        if (!shop.item_name) shop.item_name = ctx.item_name;
    }
    if (online) { // shops_inv
        auto& si = online->shops_inv;
        si.zeny = online->sheet().get(ro::protocol::sp_zeny);
        si.weight = online->weight();
        si.max_weight = online->max_weight();
        si.hero_name = online->ticket().character.name;
        si.inventory = &online->inventory();
        if (!si.item_name) si.item_name = ctx.item_name;
    }
    game_windows.shops_inv.data = online ? &online->shops_inv : nullptr; // shops_inv
    // world_info: server state and GRF pictures (world_info_windows.hpp).
    ctx.world = online ? &online->world_info : nullptr;
    ctx.memorial = online ? &online->memorial : nullptr; // memorial
    ctx.bg_queue = online ? &online->bg_queue : nullptr; // bg_queue
    if (online) online->bg_queue.battlegrounds = online->db ? &online->db->battlegrounds() : nullptr;
    ctx.read_file = [&](const std::string& path) -> std::optional<std::vector<std::byte>> {
        try {
            return files.read(path);
        } catch (const std::exception&) {
            return std::nullopt;
        }
    };
    if (online) { // partials
        ctx.partials = &online->partials;
        online->partials.self_name = online->ticket().character.name;
        // ui-polish: friends for WhisperBox open1to1Friend.
        online->partials.is_friend = [o = &*online](const std::string& name) {
            return std::ranges::any_of(o->friends.friends, [&](const auto& f) { return f.second.name == name; });
        };
    }
    if (online) { // social
        auto& social = online->social;
        ctx.social = &social;
        social.party = &online->party;
        social.guild = &online->guild;
        social.pet = &online->window_data.pet;
        social.self_aid = online->self();
        social.self_cid = online->ticket().character.char_id;
        social.self_name = online->ticket().character.name;
        // fx-family: the player menu's adoption entry (family_data.hpp): the
        // hero wears a wedding ring (WE_CALLPARTNER) and the unit is in the
        // party (rathena pc_try_adopt; when the menu shows it is 推論).
        online->family.self_name = social.self_name;
        online->family.self_male = online->ticket().character.sex != 0;
        social.can_adopt = [o = &*online](std::uint32_t aid) {
            return o->skills().contains(family::we_callpartner) && o->party.members.contains(aid);
        };
        social.adopt = [o = &*online](std::uint32_t aid, const std::string& name) { o->family.adopt(aid, name); };
        social.job = online->sheet().job;
        social.base_exp = std::int64_t(online->sheet().get(ro::protocol::sp_base_exp));
        social.next_exp = std::int64_t(online->sheet().get(ro::protocol::sp_next_base_exp));
        social.world_name = online->ticket().char_server.name;
        social.web_token = online->ticket().login.web_token;
        // review full A9: --web-server is split and checked once (client_options.cpp).
        social.web_host = options.web_host;
        social.web_port = options.web_port;
        if (!social.create_room) {
            social.create_room = [o = &*online](const std::string& title, std::uint16_t limit, bool open,
                                                const std::string& password) {
                o->room_create_with(title, limit, open, password);
            };
        }
        if (!game_windows.social.achievements) game_windows.social.achievements = &game_windows.world_info.db;
    }
    if (online) { // final-polish: pet talk
        auto& talk = online->pet_talk;
        talk.pet = &online->window_data.pet;
        talk.self_aid = online->self();
        talk.hero_down = hero.dead() || hero.sitting;
        if (!talk.loaded) {
            talk.loaded = true;
            talk.mob_name = [o = &*online](std::uint32_t job) {
                if (!o->db) return std::string{};
                auto spr = o->db->actor_sprite(job); // data/sprite/몬스터/poring.spr -> poring
                spr = spr.substr(spr.find_last_of('/') + 1);
                if (const auto dot = spr.rfind('.'); dot != std::string::npos) spr.resize(dot);
                for (auto& c : spr) c = char(std::tolower(static_cast<unsigned char>(c)));
                return spr;
            };
            try {
                if (const auto xml = files.read("data/pettalktable.xml")) {
                    talk.table.load(std::string_view(reinterpret_cast<const char*>(xml->data()), xml->size()));
                }
            } catch (const std::exception& error) {
                std::cerr << "pettalktable.xml: " << error.what() << '\n';
            }
            if (options.trace) std::cerr << "pettalktable.xml: " << talk.table.monsters() << " monsters\n";
        }
    }
    if (online) {
        online->world_info.self = online->self();
        online->world_info.zeny = online->sheet().get(ro::protocol::sp_zeny);
        online->world_info.base_level = int(online->sheet().get(ro::protocol::sp_base_level));
        online->world_info.now_ms = double(SDL_GetTicks());
        game_windows.world_info.hero_name = online->ticket().character.name;
    }
    if (online && !online->extras.skill_name) { // entity-fx
        Online* session = &*online;
        online->extras.skill_name = [session](std::uint32_t id) { return session->skill_name(std::uint16_t(id)); };
        online->extras.hero_name = [session] { return session->ticket().character.name; };
        // minimap-markers: the Convex Mirror lines name the boss in twRO's Chinese.
        online->extras.boss_name = [this](const std::string& sent) {
            return minimap_npcs::boss_display(map_npcs, online ? online->twro_text : nullptr, world.name, sent);
        };
        online->ranks.messages = &online->messages;
        // hat_effect_db.tsv beside appearance_db.json (tools/datagen/build_hat_effects.py).
        if (!options.appearance.empty()) {
            online->fx.load_hats(std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str()))
                                     .parent_path() /
                                 "hat_effect_db.tsv");
            if (options.trace) std::cerr << "hat_effect_db.tsv: " << online->fx.hat_count() << " hat effects\n";
            // item_delay_db.tsv beside it too (tools/datagen/build_item_delays.py; cooldowns.hpp).
            const auto delays = online->cooldowns.load_item_delays(
                std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str())).parent_path() /
                "item_delay_db.tsv");
            if (options.trace) std::cerr << "item_delay_db.tsv: " << delays << " item delays\n";
            // mob_element_db.tsv (tools/datagen/build_mob_elements.py; world/mob_elements.hpp).
            const auto elements = mob_element_table.load(
                std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str())).parent_path() /
                "mob_element_db.tsv");
            if (options.trace) std::cerr << "mob_element_db.tsv: " << elements << " monsters\n";
        }
    }
    if (online && !online->companions.skill_name) {
        online->companions.skill_name = [&](std::uint16_t id) {
            const auto* info = db ? db->skill(id) : nullptr;
            return info ? info->name : std::string{};
        };
        // pet_db.tsv beside appearance_db.json (tools/datagen/build_pet_db.py).
        if (!options.appearance.empty()) {
            online->companions.pets.load(
                std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str()))
                    .parent_path() /
                "pet_db.tsv");
            if (options.trace) {
                std::cerr << "pet_db.tsv: " << online->companions.pets.job_of_egg.size() << " pets\n";
            }
            // twro_text.tsv beside appearance_db.json (tools/twro_text/build_twro_text.py).
            const auto twro = std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str()))
                                  .parent_path() /
                              "twro_text.tsv";
            if (twro_text.load(twro)) {
                online->twro_text = &twro_text;
                npc_window.translate = &twro_text;
                // What stays English, gathered while playing (342-twro-text-all.md §8).
                twro_text.set_missing_log(twro.parent_path() / "twro_text_missing.tsv");
                std::cerr << "twro_text.tsv: " << twro_text.monsters() << " monsters, " << twro_text.npcs()
                          << " NPCs, " << twro_text.dialogue_rows() << " dialogue rows\n";
            }
        }
    }
    return ctx;
}

// The container the amount prompt's index points into (null: not an item:
// shop rows, vending prices, trade Zeny).
const std::map<std::uint16_t, ro::protocol::InventoryItem>* ClientApp::amount_items() const {
    if (!online) return nullptr;
    switch (amount_prompt.purpose()) {
    case 0:
    case 3:
    case 4:
    case 7: return &online->inventory();
    case 2:
    case 10: return &online->storage();
    case 6:
    case 11: return &online->cart();
    default: return nullptr;
    }
}

void ClientApp::note_amount_item() {
    if (!amount_prompt.visible || amount_prompt.serial() == amount_noted) return;
    amount_noted = amount_prompt.serial();
    amount_item.reset();
    if (const auto* items = amount_items()) {
        if (const auto found = items->find(amount_prompt.index()); found != items->end()) amount_item = found->second;
    }
}

// The amount prompt's answer: drop that many, or put them in the cart.
void ClientApp::confirm_amount() {
    if (!online) return;
    // review cr-1205 P1 / refactor-review P1: the prompt keeps only an index;
    // a slot freed while it was open can be given to another item (rathena
    // pc_additem takes the first free index). Noted after packets were
    // handled: the slot must still hold that item (any amount). Not noted
    // yet: opened this frame, no packet came in between.
    if (const auto* items = amount_items(); items && amount_prompt.serial() == amount_noted) {
        const auto now = items->find(amount_prompt.index());
        const bool same = amount_item && now != items->end() && now->second.item_id == amount_item->item_id &&
                          now->second.refine == amount_item->refine && now->second.cards == amount_item->cards &&
                          now->second.identified == amount_item->identified &&
                          now->second.wear_state == amount_item->wear_state;
        if (!same) {
            online->chat_lines.push_back({"物品已經變動，請重新操作", ro::Rgba{255, 120, 120, 255}});
            return;
        }
    }
    switch (amount_prompt.purpose()) {
    case 1: shop.set_cart(amount_prompt.index(), amount_prompt.value()); break;
    case 2: online->storage_take(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    case 3: online->storage_put(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    case 4: online->trade_add(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    case 5: online->trade_zeny(std::uint32_t(amount_prompt.value())); break;
    case 6: online->cart_take(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    case 7: online->cart_put(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    case 8:
        shop.set_cart(amount_prompt.index(), amount_prompt.value());
        vend_price_row = amount_prompt.index();
        break;
    case 9: shop.set_price(amount_prompt.index(), amount_prompt.value()); break;
    case 10: online->storage_to_cart(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    case 11: online->cart_to_storage(amount_prompt.index(), std::uint32_t(amount_prompt.value())); break;
    default: online->drop(amount_prompt.index(), std::uint16_t(amount_prompt.value())); break;
    }
}

// The shop's main button: send the whole cart.
void ClientApp::shop_confirm() {
    if (!online) return;
    if (vend_role == 1) {
        std::vector<ro::protocol::VendItem> items;
        for (const auto& row : shop.rows()) {
            if (row.cart && row.price > 0) {
                items.push_back({row.index, std::uint16_t(row.cart), std::uint32_t(row.price), row.item_id});
            }
        }
        if (items.empty()) {
            online->chat_lines.push_back({"先點物品設定數量和價格", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        const auto title = online->vend_title.empty() ? online->ticket().character.name + " 的商店" : online->vend_title;
        online->vend_open(title, items);
        vend_role = 0; // opened: closing the window now is not a cancel
        shop.close();
        return;
    }
    if (vend_role == 5) {
        // review full A4: store_search_result is reset as soon as the rows are
        // shown (client_update.cpp), so its "more" is kept in store_search_more.
        if (store_search_more) {
            online->store_search_next();
        } else {
            online->store_search_close();
            shop.close();
        }
        return;
    }
    if (vend_role == 3) {
        std::vector<ro::protocol::BuyStoreItem> items;
        std::int64_t wanted = 0;
        for (const auto& row : shop.rows()) {
            if (row.cart && row.price > 0) {
                items.push_back({row.item_id, std::uint16_t(row.cart), std::uint32_t(row.price)});
                wanted += std::int64_t(row.cart) * row.price;
            }
        }
        if (items.empty()) {
            online->chat_lines.push_back({"先點物品設定數量和單價", ro::Rgba{255, 120, 120, 255}});
            return;
        }
        // The Zeny limit is what the list costs, but no more than the
        // hero has (rathena refuses a limit above the hero's Zeny).
        const auto zeny = online->sheet().get(ro::protocol::sp_zeny);
        const auto limit = std::uint32_t(std::clamp<std::int64_t>(std::min(wanted, zeny), 1, 2000000000));
        const auto title = online->buystore_title.empty() ? online->ticket().character.name + " 的收購店"
                                                          : online->buystore_title;
        online->buystore_open(limit, title, items);
        shop.close();
        return;
    }
    if (vend_role == 4) {
        std::vector<ro::protocol::BuyStoreSale> items;
        for (const auto& row : shop.rows()) {
            if (row.cart) items.push_back({row.index, row.item_id, std::uint16_t(row.cart)});
        }
        online->buystore_sell(buystore_from, buystore_id, items);
        shop.close();
        return;
    }
    if (vend_role == 2) {
        std::vector<ro::protocol::VendItem> items;
        for (const auto& row : shop.rows()) {
            if (row.cart) items.push_back({row.index, std::uint16_t(row.cart)});
        }
        online->vend_buy(vend_from, vend_id, items);
        // Only a failure is answered (ZC_PC_PURCHASE_RESULT_FROMMC);
        // what was bought arrives as new items in the bag.
        shop.close();
        return;
    }
    if (shop.mode() == ShopWindow::Mode::buy) {
        std::vector<ro::protocol::BuyOrder> orders;
        for (const auto& row : shop.rows()) {
            if (row.cart) orders.push_back({std::uint16_t(row.cart), row.item_id});
        }
        online->shop_buy(orders);
    } else if (shop.mode() == ShopWindow::Mode::sell) {
        std::vector<ro::protocol::SellOrder> orders;
        for (const auto& row : shop.rows()) {
            if (row.cart) orders.push_back({row.index, std::uint16_t(row.cart)});
        }
        online->shop_sell(orders);
    }
}

// Answers to the dialog window: the button, a menu choice, Esc.
void ClientApp::npc_button() {
    if (!online || !npc_window.place.visible) return;
    const auto npc = npc_window.npc();
    using Wait = NpcWindow::Wait;
    switch (npc_window.wait()) {
    case Wait::next: online->dialog_next(npc); npc_window.answered(); break;
    case Wait::close: online->dialog_close(npc); npc_window.reset(); break;
    case Wait::menu:
        if (npc_window.selected()) {
            online->dialog_choose(npc, std::uint8_t(npc_window.selected()));
            npc_window.answered();
            if (CoverageExtras::owns_dialog(npc)) npc_window.reset(); // coverage: no reply follows
        }
        break;
    case Wait::number:
        try {
            online->dialog_number(npc, std::stoi(npc_window.input().empty() ? "0" : npc_window.input()));
        } catch (const std::exception&) {
            online->dialog_number(npc, 0);
        }
        npc_window.answered();
        SDL_StopTextInput(window);
        break;
    case Wait::text:
        online->dialog_text(npc, npc_window.input());
        npc_window.answered();
        SDL_StopTextInput(window);
        break;
    case Wait::none: break;
    }
}

void ClientApp::npc_cancel() {
    if (!online || !npc_window.place.visible) return;
    // Esc (npc_dialog_rules::on_escape): "next" is pressed, an input box or the
    // close button sends CZ_CLOSE_DIALOG, a menu 0xff (rathena
    // clif_parse_NpcSelectMenu ends the script); with no step pending the
    // window waits for the server. Closing the window while the script still
    // waited left the player unable to walk (R7, user report 2026-12-21).
    using Escape = npc_dialog_rules::Escape;
    switch (npc_dialog_rules::on_escape(npc_window.wait())) {
    case Escape::press_next: npc_button(); return;
    case Escape::cancel_menu: online->dialog_choose(npc_window.npc(), 0xff); break;
    case Escape::close: online->dialog_close(npc_window.npc()); break;
    case Escape::nothing: return;
    }
    npc_window.reset();
    SDL_StopTextInput(window);
}

void ClientApp::npc_link(int index) {
    const auto* box = npc_window.link(index);
    if (!box) return;
    const auto say = [&](const std::string& line, ro::Rgba colour) {
        if (online) online->chat_lines.push_back({line, colour});
    };
    using Kind = npc_markup::Link::Kind;
    switch (box->link.kind) {
    case Kind::navi:
        // NpcBox.js .navi-link -> Navigation.setNaviInfo(info, name).
        if (const auto target = npc_markup::navi_target(box->link.info)) {
            game_windows.world_info.navigate_link(target->map, target->x, target->y, npc_markup::bare_label(box->label));
        }
        break;
    case Kind::item:
        // NpcBox.js .item-link -> ItemInfo.setItem({ITID, IsIdentified: true}).
        if (const auto id = npc_markup::item_id(box->link.info)) game_windows.partials.toggle_item_info(*id);
        break;
    case Kind::url: {
        // Own choice (roBrowser's NpcBox has no URL handler): copy the address
        // and show it; a browser is never started from a script's text.
        const auto address = npc_markup::url_address(box->link.info);
        const bool copied = SDL_SetClipboardText(address.c_str());
        say((copied ? "網址已複製到剪貼簿：" : "網址：") + address, {200, 220, 255, 255});
        break;
    }
    default: break; // TIPBOX: no tip data in this client
    }
}

// A typed line: "/w name text" whispers, anything else is said aloud.
void ClientApp::send_window_commands() {
    if (!online) return;
    if (const auto again = game_windows.take_replay()) send_typed(*again); // partials: confirmed command
    for (const auto& line : game_windows.world_info.take_commands()) send_typed(line); // world map @warp, 指令 menu
    if (auto prefill = game_windows.world_info.take_prefill()) { // 指令 menu: a command that needs an argument
        chat.set_input(std::move(*prefill));
        chat.typing = true;
        SDL_StartTextInput(window);
    }
    for (const auto& line : online->social.take_commands()) { // social: context menu
        // ui-live-checks (2026-12-08): "leave" from the party menu was already
        // confirmed there (msg 357, SocialWindows confirm_); sent as a typed
        // "/leave" it asked a second time (PartialsWindows::command). One
        // question, as roBrowserLegacy PartyFriendsCommon.js
        // onRequestLeaveParty (showPromptBox 357, then onRequestLeave).
        if (line == "/leave") online->party_leave();
        else send_typed(line);
    }
}

void ClientApp::send_typed(const std::string& line) {
    if (!online || line.empty()) return;
    if (const auto reply = weather_extra.command(line, weather, double(SDL_GetTicks()), options.trace)) {
        online->chat_lines.push_back({*reply, ro::Rgba{200, 220, 255, 255}});
        return;
    }
    if (auto& g = game_windows.graphics.options; line.starts_with("/sky")) {
        std::string reply;
        const bool was = g.city_sky;
        if (weather_extra.city_sky.command(line, g.city_sky, reply)) {
            if (was != g.city_sky) ++g.version;
            online->chat_lines.push_back({reply, ro::Rgba{200, 220, 255, 255}});
            return;
        }
    }
    // target-snap: ProcessCommand.js snap / itemsnap (msgstringtable 271 / 276).
    if (auto& s = game_windows.settings; const auto reply = target_snap::command(line, s.snap, s.item_snap, &online->messages)) {
        ++s.version;
        online->chat_lines.push_back({*reply, ro::Rgba{200, 220, 255, 255}});
        return;
    }
    if (std::string reply; game_windows.command(line, &online->window_data, reply)) {
        if (!reply.empty()) online->chat_lines.push_back({reply, ro::Rgba{200, 220, 255, 255}});
        return;
    }
    if (online->extras.command(line, {online->ticket().character.name, world.name, int(hero.cell.x),
                                      int(hero.cell.y), hero.direction, hero.sitting, double(SDL_GetTicks())})) {
        if (const auto turn = online->extras.take_turn()) hero.direction = *turn; // /bangbang, /bingbing
        return; // coverage: /who, /ex, /memo, rankings, GM commands
    }
    // "/ho", "/!" and the other emotion commands.
    if (line.size() > 1 && line[0] == '/' && line.find(' ') == std::string::npos) {
        const std::string_view command = std::string_view(line).substr(1);
        for (const auto& emotion : emotions) {
            if (std::ranges::find(emotion.commands, command) != emotion.commands.end()) {
                online->emote(emotion.type);
                return;
            }
        }
    }
    if (line.starts_with("/organize ")) {
        online->party_create(line.substr(10));
        return;
    }
    // Guild positions: "/gpos NAME POSITION", "/gposname ID NAME",
    // "/gposright ID RIGHTS TAX" (rights: i invite, e expel, s storage,
    // "-" none).
    if (line.starts_with("/gpos ") || line.starts_with("/gposname ") || line.starts_with("/gposright ")) {
        const auto command = line.substr(0, line.find(' '));
        const auto rest = line.substr(command.size() + 1);
        const auto split = rest.rfind(' ');
        const auto first_space = rest.find(' ');
        const auto number = [](const std::string& text) -> std::optional<std::uint32_t> {
            if (text.empty() || text.size() > 9 || !std::ranges::all_of(text, [](char c) { return c >= '0' && c <= '9'; })) {
                return std::nullopt;
            }
            return std::uint32_t(std::stoul(text));
        };
        const auto position_of = [&](const std::string& text) -> std::optional<std::uint32_t> {
            if (const auto id = number(text)) return id;
            for (const auto& [id, position] : online->guild.positions) {
                if (position.name == text) return id;
            }
            return std::nullopt;
        };
        if (command == "/gpos" && split != std::string::npos) {
            // The name may contain spaces; the position is the last word.
            if (const auto position = position_of(rest.substr(split + 1))) {
                online->guild_move_member(rest.substr(0, split), *position);
            } else {
                online->chat_lines.push_back({"沒有這個職位", ro::Rgba{255, 120, 120, 255}});
            }
            return;
        }
        if (command == "/gposname" && first_space != std::string::npos) {
            const auto id = number(rest.substr(0, first_space));
            const auto found = id ? online->guild.positions.find(*id) : online->guild.positions.end();
            if (found == online->guild.positions.end()) {
                online->chat_lines.push_back({"沒有這個職位編號", ro::Rgba{255, 120, 120, 255}});
            } else {
                auto changed = found->second;
                changed.name = rest.substr(first_space + 1);
                online->guild_change_position(*id, changed);
            }
            return;
        }
        if (command == "/gposright" && first_space != std::string::npos && split != first_space) {
            const auto id = number(rest.substr(0, first_space));
            const auto rights = rest.substr(first_space + 1, split - first_space - 1);
            const auto tax = number(rest.substr(split + 1));
            const auto found = id ? online->guild.positions.find(*id) : online->guild.positions.end();
            if (found == online->guild.positions.end() || !tax || *tax > 50) {
                online->chat_lines.push_back({"用法：/gposright 編號 ies 稅率（0～50）", ro::Rgba{255, 120, 120, 255}});
            } else {
                auto changed = found->second;
                changed.mode = (rights.find('i') != std::string::npos ? ro::protocol::guild_perm_invite : 0) |
                               (rights.find('e') != std::string::npos ? ro::protocol::guild_perm_expel : 0) |
                               (rights.find('s') != std::string::npos ? ro::protocol::guild_perm_storage : 0);
                changed.pay_rate = *tax;
                online->guild_change_position(*id, changed);
            }
            return;
        }
        online->chat_lines.push_back({"用法：/gpos 名字 職位、/gposname 編號 名稱、/gposright 編號 ies 稅率",
                                      ro::Rgba{255, 120, 120, 255}});
        return;
    }
    if (line.starts_with("/gally ") || line.starts_with("/genemy ")) {
        const bool enemy = line.starts_with("/genemy ");
        online->guild_relate(line.substr(enemy ? 8 : 7), enemy);
        return;
    }
    if (line.starts_with("/emblem ")) {
        online->guild_upload_emblem(line.substr(8));
        return;
    }
    if (line.starts_with("/gunally ")) {
        online->guild_unrelate(line.substr(9));
        return;
    }
    if (line.starts_with("/search ")) {
        // An item number, or every item whose name contains the text.
        auto query = line.substr(8);
        // Words "卡:名稱或編號" name cards the item must carry.
        const auto lookup = [&](const std::string& text, std::size_t limit) {
            std::vector<std::uint32_t> found;
            if (!text.empty() && std::ranges::all_of(text, [](char c) { return c >= '0' && c <= '9'; })) {
                found.push_back(std::uint32_t(std::stoul(text)));
            } else if (db && !text.empty()) {
                for (const auto& [id, item] : db->items()) {
                    if (item.display_name.find(text) != std::string::npos) found.push_back(id);
                    if (found.size() == limit) break;
                }
            }
            return found;
        };
        std::vector<std::uint32_t> cards;
        for (std::size_t at; (at = query.find(" 卡:")) != std::string::npos;) {
            const auto end = query.find(' ', at + 1);
            const auto name = query.substr(at + 5, end == std::string::npos ? std::string::npos : end - at - 5);
            for (const auto id : lookup(name, 20)) cards.push_back(id);
            query.erase(at, end == std::string::npos ? std::string::npos : end - at);
        }
        // An optional price range at the end: " 最低-最高" (either side
        // may be empty: "-500", "100-").
        std::uint32_t min_price = 0, max_price = 0;
        if (const auto space = query.rfind(' '); space != std::string::npos) {
            const auto range = query.substr(space + 1);
            const auto dash = range.find('-');
            const auto digits = [](const std::string& text) {
                return text.size() <= 10 && std::ranges::all_of(text, [](char c) { return c >= '0' && c <= '9'; });
            };
            if (dash != std::string::npos && digits(range.substr(0, dash)) && digits(range.substr(dash + 1)) &&
                range.size() > 1) {
                const auto low = range.substr(0, dash), high = range.substr(dash + 1);
                min_price = low.empty() ? 0 : std::uint32_t(std::min<unsigned long long>(std::stoull(low), 1000000000));
                max_price = high.empty() ? 0 : std::uint32_t(std::min<unsigned long long>(std::stoull(high), 1000000000));
                query.resize(space);
                // rathena swaps the two when max < min, so "100-" needs
                // an explicit top: battle_config.vending_max_value.
                if (min_price && !max_price) max_price = 1000000000;
            }
        }
        bool buying = false;
        if (const auto at = query.rfind(" 收購"); at != std::string::npos && at + 7 == query.size()) {
            buying = true;
            query.resize(at);
        }
        const auto ids = lookup(query, 50);
        if (!online->store_search_open) {
            online->chat_lines.push_back({"要先用商店搜尋道具（例如露天商店目錄）", ro::Rgba{255, 120, 120, 255}});
        } else if (ids.empty()) {
            online->chat_lines.push_back({"找不到叫「" + query + "」的物品", ro::Rgba{255, 120, 120, 255}});
        } else {
            online->store_search(buying, ids, min_price, max_price, cards);
        }
        return;
    }
    if (line.starts_with("/buystore ")) {
        online->buystore_title = line.substr(10, 79);
        online->chat_lines.push_back({"收購商店名稱設為「" + online->buystore_title + "」，用收購商店執照開店",
                                      ro::Rgba{200, 220, 255, 255}});
        return;
    }
    if (line.starts_with("/vend ")) {
        online->vend_title = line.substr(6, 79);
        online->chat_lines.push_back({"商店名稱設為「" + online->vend_title + "」，用技能「露天商店」開店",
                                      ro::Rgba{200, 220, 255, 255}});
        return;
    }
    if (line == "/closeshop") {
        online->vend_close();
        return;
    }
    if (line.starts_with("/friend ")) {
        online->friend_add(line.substr(8));
        return;
    }
    if (line.starts_with("/unfriend ")) {
        online->friend_remove(line.substr(10));
        return;
    }
    if (line.starts_with("/invite ")) {
        online->party_invite_player(line.substr(8));
        return;
    }
    if (line.starts_with("/chatroom ")) {
        if (online->room_owner()) {
            online->room.title = line.substr(10, 36);
            online->room_settings();
        } else {
            online->room_create(line.substr(10));
        }
        return;
    }
    if (line.starts_with("/roomlimit ")) {
        try {
            online->room.limit = std::uint16_t(std::clamp(std::stoi(line.substr(11)), 2, 20));
            online->room_settings();
        } catch (const std::exception&) {
        }
        return;
    }
    if (line == "/roompass" || line.starts_with("/roompass ")) {
        const auto password = line.size() > 10 ? line.substr(10, 8) : std::string{};
        if (online->room_owner()) {
            online->room.password = password;
            online->room_settings();
        } else if (online->room_locked) {
            online->room_enter(online->room_locked, password);
            online->room_locked = 0;
        }
        return;
    }
    if (line.starts_with("/roomkick ")) {
        online->room_kick(line.substr(10));
        return;
    }
    if (line.starts_with("/roomowner ")) {
        online->room_give(line.substr(11));
        return;
    }
    if (line == "/roomleave") {
        online->room_exit();
        return;
    }
    if (line.starts_with("/trade ")) {
        online->trade_with(line.substr(7));
        return;
    }
    if (line == "/leave") {
        online->party_leave();
        return;
    }
    if (line.starts_with("/guild ")) {
        online->guild_create(line.substr(7));
        return;
    }
    if (line.starts_with("/guildinvite ")) {
        online->guild_invite_player(line.substr(13));
        return;
    }
    if (line.starts_with("/gkick ")) {
        online->guild_expel(line.substr(7));
        return;
    }
    if (line.starts_with("/gnotice ")) {
        const auto rest = line.substr(9);
        const auto bar = rest.find('|');
        online->guild_set_notice(rest.substr(0, bar), bar == std::string::npos ? std::string{} : rest.substr(bar + 1));
        return;
    }
    if (line == "/breakguild") {
        online->guild_break();
        return;
    }
    if (line == "/gleave") {
        online->guild_leave();
        return;
    }
    if (line.size() > 1 && line[0] == '$') {
        online->guild_say(line.substr(1));
        return;
    }
    if (line.size() > 1 && line[0] == '%') {
        online->party_say(line.substr(1));
        return;
    }
    if (line.starts_with("/w ")) {
        const auto rest = line.substr(3);
        const auto space = rest.find(' ');
        if (space == std::string::npos) return;
        online->whisper(rest.substr(0, space), rest.substr(space + 1));
    } else {
        online->social.said(line); // social: the Super Novice chant
        online->say(line);
    }
}

// Double-click on a skill row: self skills go off at once, the
// others wait for a click on a unit or the ground.
void ClientApp::start_skill(std::uint16_t id) {
    const auto& known = online->skills();
    const auto it = known.find(id);
    using namespace ro::protocol;
    if (it == known.end() || !it->second.level) {
        // A guild skill (IDs from 10000, not in ZC_SKILLINFO_LIST): the
        // learned level of ZC_GUILD_SKILLINFO. The active ones are all
        // self skills (rathena skill_db GD_BATTLEORDER .. GD_EMERGENCYCALL,
        // TargetType Self; clif_parse_UseSkillToId takes guild_checkskill's
        // level and only from the guild master).
        if (const auto guild = guild_skill_use(online->guild, id)) {
            if (guild->inf & inf_self) online->use_skill(id, online->self(), hero, world, guild->level);
            else std::cerr << online->skill_name(id) << ": guild skill with target type " << guild->inf << " not supported\n";
        }
        return;
    }
    const auto target = it->second.target;
    const auto name = online->skill_name(id);
    if (target == inf_passive) {
        std::cerr << name << " is passive\n";
    } else if (target & inf_self) {
        online->use_skill(id, online->self(), hero, world);
    } else {
        aiming = Aim{id, (target & inf_ground) != 0, name};
    }
}

// F1..F9 and the other rows' keys (ui-polish): use what the slot
// holds (an item from the bag, or a skill). Returns false for an empty slot.
bool ClientApp::use_hotkey(int slot) {
    if (!online) return false;
    const auto index = std::size_t(slot); // ui-polish: the bar's slot 0..35 (ShortCut.js data-index)
    if (index >= online->hotkeys().size()) return false;
    const auto key = online->hotkeys()[index];
    if (!key.id) return false;
    if (key.skill) {
        start_skill(std::uint16_t(key.id));
        return true;
    }
    using ro::protocol::ItemType;
    for (const auto& [at, item] : online->inventory()) {
        if (item.item_id != key.id) continue;
        if (item.type == ItemType::it_healing || item.type == ItemType::it_usable ||
            item.type == ItemType::it_cash) {
            online->use_item(at);
        } else if (Online::can_wear(item)) { // ammo and pet accessories too
            if (item.wear_state) online->unequip(at);
            else online->equip(at);
        }
        break;
    }
    return true;
}

// MapEngine.js walkIntervalProcess: ask to walk towards the cell under
// the window pixel (mx, my), if any (mouse_walk::walk_goal).
void ClientApp::walk_to_cursor(float mx, float my, int w, int h) {
    const auto& map = world.map->altitude;
    const auto here = mouse_walk::cell_at(hero.x, hero.z, cell_size);
    const auto occupied = [&](ro::GridPoint cell) { // MapEngine.js isFreeCell
        if (!online) return false;
        for (const auto& [id, actor] : online->actors()) {
            if (actor.remove_in_ms < 0 && !actor.dying && mouse_walk::cell_at(actor.motion.x, actor.motion.z, cell_size) == cell) {
                return true;
            }
        }
        return false;
    };
    const auto goal = mouse_walk::walk_goal(map, here, pick(map, camera, mx, my, w, h), occupied);
    if (!goal) return;
    gps_player_moved(); // gps: the player walks himself
    if (online) online->request_move(*goal, hero);
    else if (auto path = map.find_path(here, *goal); !path.empty()) hero.walk(std::move(path));
}

// sit-turn: MapEngine.js onRequestWalk while sitting or with Shift: face the
// cell under the cursor (Entity.js lookTo) and send CZ_CHANGE_DIRECTION2;
// no walk, no stand.
void ClientApp::turn_to_cursor(float mx, float my, int w, int h) {
    const auto& map = world.map->altitude;
    const auto cell = pick(map, camera, mx, my, w, h);
    if (!cell) return;
    const auto here = mouse_walk::cell_at(hero.x, hero.z, cell_size);
    const auto facing = look_to::toward({hero.direction, hero.head_direction}, int(here.x), int(here.y),
                                        int(cell->x), int(cell->y));
    hero.direction = facing.direction;
    hero.head_direction = facing.head;
    if (online) online->change_direction(facing.head, facing.direction);
}

void ClientApp::companion_order(CompanionData::Who who, std::uint32_t unit, std::optional<ro::GridPoint> cell) {
    if (!online) return;
    const auto& wd = online->window_data;
    if (unit && unit != online->self() && unit != wd.homun.gid && unit != wd.merc.gid && unit != wd.pet.gid) {
        online->companions.attack(who, unit);
    } else if (cell) {
        online->companions.move(who, *cell);
    }
}

} // namespace client
