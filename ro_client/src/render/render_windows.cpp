// Draw phase 9: minimap and the game windows.
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "ui/window_stack.hpp" // ui-finish
#include "ui/minimap_column.hpp" // gps
#include "ui/game_windows.hpp" // item tooltip: the iteminfo descriptions
#include "ui/ui_panel.hpp"     // item tooltip: Panel::wrap
#include "windows/item_source.hpp"
#include "windows/item_tooltip.hpp"

#include <algorithm>
#include <cmath>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

void ClientApp::render_windows() {
    if (text) {
        // item tooltip (item_tooltip.hpp): name, notes, then the iteminfo
        // description wrapped to the box, beside the mouse.
        const auto item_name = [&](std::uint32_t item_id) {
            const auto info = db ? db->item_appearance(item_id) : std::nullopt;
            return info ? info->display_name : std::string{};
        };
        // The box itself: head lines, then the iteminfo description of item_id.
        // Its cards and enchants come between them, each with what it does.
        const auto draw_tip = [&](item_tooltip::Item tip, const item_tooltip::Source& source) {
            const auto item_id = source.item_id;
            const bool identified = source.identified;
            const auto* own = game_windows.partials.db.item(item_id);
            tip.cards.clear(); // listed below with their effects
            auto lines = item_tooltip::head_lines(tip);
            for (const auto& socket : item_tooltip::sockets(source.cards, own ? own->slots : 0, item_name,
                                                            [&](std::uint32_t id) {
                                                                const auto* card = game_windows.partials.db.item(id);
                                                                return card ? card->description : std::string{};
                                                            })) {
                lines.emplace_back(" ");
                lines.push_back(item_tooltip::socket_title(socket));
                for (const auto& effect : socket.effects) {
                    for (auto& piece : ui::Panel::wrap(*text, effect, 260, 13)) lines.push_back("  " + std::move(piece));
                }
            }
            if (const auto* info = own) {
                const auto& description = identified ? info->description : info->unid_description;
                // 260 px wide, 16 rows: own choice, the box stays beside the
                // bag; the ItemInfo window (right click) shows the rest.
                constexpr int wrap_w = 260;
                // Fewer when the enchants above already fill the screen (about
                // 18 px a row).
                const std::size_t fits = std::size_t(std::max(height / 18, 0));
                const std::size_t max_rows = std::clamp(fits > lines.size() + 2 ? fits - lines.size() - 2 : 0,
                                                        std::size_t(3), std::size_t(16));
                std::vector<std::string> rows;
                for (const auto& line : item_tooltip::description_lines(description, 0)) {
                    if (line.empty()) {
                        rows.emplace_back(" ");
                        continue;
                    }
                    for (auto& piece : ui::Panel::wrap(*text, line, wrap_w, 13)) rows.push_back(std::move(piece));
                }
                if (rows.size() > max_rows) {
                    rows.resize(max_rows - 1);
                    rows.emplace_back(item_tooltip::more_note);
                }
                if (!rows.empty()) {
                    lines.emplace_back(" ");
                    lines.insert(lines.end(), rows.begin(), rows.end());
                }
            }
            const auto box = ui::tooltip(*text, lines);
            // Kept inside the window: flipped left / up when it would run off.
            float x = mouse_x + 14, y = mouse_y + 14;
            if (x + float(box.image.width) > float(width)) x = std::max(0.f, mouse_x - 14 - float(box.image.width));
            if (y + float(box.image.height) > float(height)) y = std::max(0.f, float(height) - float(box.image.height));
            world.renderer->draw_overlay(box, x, y, width, height);
        };
        const auto draw_item_tip = [&](const InventoryWindow::Entry& entry, bool in_equip_window) {
            using ro::protocol::ItemType;
            const auto& item = entry.item;
            // shoptip56: cards, random options and grade as in the shop lists.
            auto tip = item_tooltip::item_of(item_tooltip::source_of(item), item_name);
            tip.name = entry.name;
            tip.amount = item.amount;
            tip.worn = item.wear_state != 0;
            tip.usable = item.type == ItemType::it_healing || item.type == ItemType::it_usable ||
                         item.type == ItemType::it_cash;
            tip.card = item.type == ItemType::it_card;
            tip.in_equip_window = in_equip_window;
            draw_tip(std::move(tip), item_tooltip::source_of(item));
        };
        // shoptip56: an item in a shop list (shop_window.hpp, shops_inv,
        // the cash shop), the same box as the bag's.
        const auto draw_source_tip = [&](const item_tooltip::Source& source) {
            ui_stack::recorder().tag(ui_stack::over);
            draw_tip(item_tooltip::item_of(source, item_name), source);
        };
        game_cursor::probe::begin(mouse_x, mouse_y); // cursor: the windows under the mouse
        // Minimap in the top-right corner, under the other windows (final-polish:
        // drawn before them, as MiniMapCommon.js needFocus = false keeps it
        // below every focused window).
        if (online && text && minimap.visible) {
            if (minimap_for != world.name) {
                minimap_for = world.name;
                online->marks.clear();
                auto map_name = world.name;
                if (map_name.ends_with(".gat") || map_name.ends_with(".rsw")) map_name.resize(map_name.size() - 4);
                ro::TextureImage picture;
                const auto path = "data/texture/\uc720\uc800\uc778\ud130\ud398\uc774\uc2a4/map/" +
                                  map_files_of(files, map_name) + ".bmp";
                if (const auto bytes = files.read(path)) {
                    try {
                        picture = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
                    } catch (const std::exception& error) {
                        std::cerr << "minimap " << map_name << ": " << error.what() << '\n';
                    }
                }
                const auto& gat = world.map->altitude;
                minimap.set_map(std::move(picture), gat.width(), gat.height(), map_name);
                if (!minimap.has_picture()) {
                    std::vector<bool> walkable(std::size_t(gat.width()) * gat.height());
                    for (std::uint32_t y = 0; y < gat.height(); ++y) {
                        for (std::uint32_t x = 0; x < gat.width(); ++x) {
                            walkable[std::size_t(y) * gat.width() + x] = gat.tile({x, y}).walkable();
                        }
                    }
                    minimap.set_walkable(walkable);
                }
                set_minimap_navi(); // minimap-markers: map_npcs.tsv (else Navi_Npc / Navi_Link) and Towninfo.lub
            }
            // minimap-markers (client_minimap.cpp): route, NPCs, warps, server
            // marks, party, guild, bosses, store search and navigation goal.
            const auto dots = minimap_dots();
            world.renderer->draw_overlay(minimap.image(*text, dots, hero.cell.x, hero.cell.y),
                                         float(width - minimap.width() - 8), 8, width, height);
        }
        if (online) draw_gps_status(); // gps: the status line under the minimap
        if (online) draw_bg_score();   // batch 10: the battleground score under it
        // ui-finish: from here the windows are kept and drawn at the end in
        // the window stack's order (window_stack.hpp); tag_layer says whose
        // images follow.
        ui_stack::recorder().begin();
        draw_minimap_tip(); // minimap-markers: the name of the mark under the mouse
        // Basic information and the status window; the inventory goes
        // to x 0, y 172 the first time there is a size (final-polish:
        // InventoryCommon.js prefDefaults for InventoryV1..V3; it used to
        // sit in the top-right corner, under the minimap).
        if (online) {
            if (!windows_placed) {
                windows_placed = true;
                inventory.x = 0;
                inventory.y = float(std::clamp(172, 0, std::max(0, height - inventory.height())));
            }
            const auto& sheet = online->sheet();
            tag_layer(MainLayer::basic_info);
            world.renderer->draw_overlay(basic_info.image(*text, sheet), basic_info.x, basic_info.y, width,
                                         height);
            chat.y = float(std::max(0, height - chat.height() - 8));
            tag_layer(MainLayer::chat);
            if (!chat.hidden()) world.renderer->draw_overlay(chat.image(*text), chat.x, chat.y, width, height); // hotkeys: F10
            if (!hotbar.placed) {
                hotbar.x = std::max(chat.x + float(chat.width()) + 12, float((width - hotbar.width()) / 2));
                hotbar.y = float(std::max(0, height - hotbar.height() - 8));
            } else {
                hotbar.clamp_to(width, height); // dragged: stays where it was put
            }
            tag_layer(MainLayer::hotbar);
            world.renderer->draw_overlay(hotbar.image(*text), hotbar.x, hotbar.y, width, height);
            // ShortCut.js onContainerMouseEnter: "[ key ] name" while the mouse
            // is on a filled slot (not while one is being dragged). The
            // description itself opens with a right click (onElementInfo).
            if (const auto slot = hotbar.slot_at(mouse_x, mouse_y);
                slot && !hotbar.pressed && on_top(MainLayer::hotbar, mouse_x, mouse_y)) {
                if (const auto tip = hotbar.tooltip(*slot); !tip.empty()) {
                    ui_stack::recorder().tag(ui_stack::over); // over every window, as the skill tooltip
                    const auto box = ui::tooltip(*text, {tip});
                    // Under the bar when it fits, else above it (onContainerMouseEnter showAbove).
                    float x = std::min(mouse_x + 14, std::max(0.f, float(width) - float(box.image.width)));
                    float y = hotbar.y + float(hotbar.height()) + 2;
                    if (y + float(box.image.height) > float(height)) y = std::max(0.f, hotbar.y - float(box.image.height) - 2);
                    world.renderer->draw_overlay(box, x, y, width, height);
                }
            }
            game_windows.set_screen_size(width, height); // bugfix 3: logical size before the buttons are placed
            minimap_column::drawn().clear(); // gps: the column's buttons are noted again below
            // partials: the cash shop / roulette buttons under the windows.
            ui_stack::recorder().tag(ui_stack::under); // ui-finish: CashShopIcon.js needFocus = false
            game_windows.draw_under(window_context(), [&](const ro::RasterImage& image, float x, float y) {
                world.renderer->draw_overlay(image, x, y, width, height);
            });
            if (status_window.place.visible) {
                tag_layer(MainLayer::status);
                world.renderer->draw_overlay(status_window.image(*text, sheet),
                                             std::round(status_window.place.x),
                                             std::round(status_window.place.y), width, height);
            }
            // Cast bars over the casters' heads.
            ui_stack::recorder().tag(ui_stack::under); // ui-finish: part of the units, under every window
            for (const auto& [id, cast] : online->casts) {
                const auto head = heads.find(id);
                if (head == heads.end() || cast.total_ms <= 0) continue;
                if (const auto* fx = online->effects_of(cast.skill); fx && fx->hide_cast_bar) continue; // hideCastBar
                ro::RasterImage bar;
                bar.image.width = 60;
                bar.image.height = 8;
                bar.image.pixels.assign(60 * 8, ro::Rgba{0, 0, 0, 0});
                ui::bar(bar.image, 0, 0, 60, 8, cast.elapsed_ms / cast.total_ms, ro::Rgba{90, 200, 255, 255});
                world.renderer->draw_overlay(bar, head->second[0] - 30, head->second[1] - 46, width, height);
            }
            // coverage: NPC progress bar (ZC_PROGRESS) over the hero, like a cast bar.
            if (const auto progress = online->extras.progress(double(SDL_GetTicks()))) {
                if (const auto head = heads.find(online->self()); head != heads.end()) {
                    ro::RasterImage bar;
                    bar.image.width = 60;
                    bar.image.height = 8;
                    bar.image.pixels.assign(60 * 8, ro::Rgba{0, 0, 0, 0});
                    ui::bar(bar.image, 0, 0, 60, 8, progress->fraction, progress->color);
                    world.renderer->draw_overlay(bar, head->second[0] - 30, head->second[1] - 46, width, height);
                }
            }
            if (skill_window.place.visible) {
                tag_layer(MainLayer::skill);
                world.renderer->draw_overlay(skill_window.image(*text), std::round(skill_window.place.x),
                                             std::round(skill_window.place.y), width, height);
                const auto under = skill_window.pick(mouse_x, mouse_y);
                ui_stack::recorder().tag(ui_stack::over); // ui-finish: tooltips over every window
                if (under.part == SkillWindow::Pick::Part::row && on_top(MainLayer::skill, mouse_x, mouse_y)) {
                    // An unlisted (not yet learnable) skill too: its name and description.
                    if (const auto* entry = skill_window.shown(under.skill)) {
                        std::vector<std::string> lines{SkillWindow::name_of(*entry)};
                        if (entry->info) {
                            auto more = SkillWindow::description(*entry->info);
                            if (more.size() > 1) {
                                more.erase(more.begin()); // the first line repeats the name
                                if (more.size() > 10) more.resize(10);
                                lines.insert(lines.end(), more.begin(), more.end());
                            }
                        }
                        world.renderer->draw_overlay(ui::tooltip(*text, lines), mouse_x + 14, mouse_y + 14,
                                                     width, height);
                    }
                }
            }
            ui_stack::recorder().tag(ui_stack::over);
            if (aiming) {
                world.renderer->draw_overlay(
                    ui::tooltip(*text, {aiming->name, aiming->ground ? "點地面施放（Esc 取消）"
                                                                     : "點目標施放（Esc 取消）"}),
                    mouse_x + 14, mouse_y + 14, width, height);
            }
            if (const auto aim = game_windows.aiming(window_context())) {
                world.renderer->draw_overlay(
                    ui::tooltip(*text, {aim->name, aim->ground ? "點地面（Esc、右鍵取消）"
                                                               : "點目標（Esc、右鍵取消）"}),
                    mouse_x + 14, mouse_y + 14, width, height);
            }
        }
        if (cart_window.visible && online) {
            tag_layer(MainLayer::cart);
            world.renderer->draw_overlay(cart_window.image(*text), std::round(cart_window.x),
                                         std::round(cart_window.y), width, height);
        }
        if (storage_window.visible && online) {
            tag_layer(MainLayer::storage);
            world.renderer->draw_overlay(storage_window.image(*text), std::round(storage_window.x),
                                         std::round(storage_window.y), width, height);
        }
        // Inventory window on top, then the tooltip of the slot under the mouse.
        if (inventory.visible && online) {
            tag_layer(MainLayer::inventory);
            world.renderer->draw_overlay(inventory.image(*text), std::round(inventory.x), std::round(inventory.y),
                                         width, height);
            const auto under = inventory.pick(mouse_x, mouse_y);
            ui_stack::recorder().tag(ui_stack::over); // ui-finish: only for the slot that is not covered
            if (under.part == InventoryWindow::Pick::Part::slot && on_top(MainLayer::inventory, mouse_x, mouse_y)) {
                if (const auto* entry = inventory.entry(under.index)) draw_item_tip(*entry, false);
            }
        }
        if (equip_window.place.visible && online) {
            tag_layer(MainLayer::equip);
            world.renderer->draw_overlay(equip_window.image(*text), std::round(equip_window.place.x),
                                         std::round(equip_window.place.y), width, height);
            // item tooltip: the worn item under the mouse (its inventory row).
            if (on_top(MainLayer::equip, mouse_x, mouse_y)) {
                if (const auto index = equip_window.item_at(mouse_x, mouse_y)) {
                    if (const auto* entry = inventory.entry(*index)) {
                        ui_stack::recorder().tag(ui_stack::over);
                        draw_item_tip(*entry, true);
                    }
                }
            }
        }
        ui_stack::recorder().tag(ui_stack::over); // ui-finish: the dragged icons over every window
        if (dragged_skill && online && db && std::hypot(mouse_x - drag_from_x, mouse_y - drag_from_y) > 6) {
            const auto* info = db->skill(*dragged_skill);
            if (const auto* icon = info ? skill_icon(info->aegis) : nullptr) {
                ro::RasterImage image;
                image.image = *icon;
                world.renderer->draw_overlay(image, mouse_x - 12, mouse_y - 12, width, height);
            }
        }
        // The dragged item follows the mouse.
        if (dragged_item && online && std::hypot(mouse_x - drag_from_x, mouse_y - drag_from_y) > 6) {
            if (const auto* entry = inventory.entry(*dragged_item); entry && entry->icon) {
                ro::RasterImage icon;
                icon.image = *entry->icon;
                world.renderer->draw_overlay(icon, mouse_x - 12, mouse_y - 12, width, height);
            }
        }
        if (shop.place.visible && online) {
            tag_layer(MainLayer::shop);
            if (!shop.placed) {
                shop.placed = true;
                shop.place.x = float(std::max(0, (width - shop.width()) / 2));
                shop.place.y = float(std::max(0, height / 2 - 250));
            }
            world.renderer->draw_overlay(shop.image(*text), std::round(shop.place.x), std::round(shop.place.y),
                                         width, height);
            // shoptip56: the row under the mouse (NPC buy / sell, vending,
            // buying store, store search).
            if (on_top(MainLayer::shop, mouse_x, mouse_y)) {
                if (const auto source = shop.item_at(mouse_x, mouse_y)) draw_source_tip(*source);
            }
        }
        if (amount_prompt.visible && online) {
            tag_layer(MainLayer::amount);
            world.renderer->draw_overlay(amount_prompt.image(*text), amount_prompt.x, amount_prompt.y, width,
                                         height);
        }
        // NPC illustration: data/texture/유저인터페이스/illust/<name>(.bmp),
        // magenta as transparent, placed by the packet's type (as
        // roBrowserLegacy src/Engine/MapEngine/NPC.js onCutin does).
        if (online && online->cutin_version != cutin_shown) {
            cutin_shown = online->cutin_version;
            cutin_image = {};
            auto name = online->cutin.image;
            if (!name.empty() && name.find('.') == std::string::npos) name += ".bmp";
            if (!name.empty()) {
                const auto path = "data/texture/\uc720\uc800\uc778\ud130\ud398\uc774\uc2a4/illust/" + name;
                if (const auto bytes = files.read(path)) {
                    try {
                        cutin_image.image = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
                    } catch (const std::exception& error) {
                        std::cerr << "cutin " << name << ": " << error.what() << '\n';
                    }
                } else {
                    std::cerr << "cutin " << name << ": not found\n";
                }
            }
        }
        if (online && cutin_image.image.width) {
            ui_stack::recorder().tag(ui_stack::under); // ui-finish: NPC.js onCutin z-index 40, under the windows (50+)
            const int w = cutin_image.image.width, h = cutin_image.image.height;
            float cx = 0, cy = float(height - h);
            switch (online->cutin.type) {
            case 0: cx = 0; break;
            case 1: cx = float(width - w) / 2; break;
            case 2: cx = float(width - w); break;
            default: cx = float(width - w) / 2, cy = float(height - h) / 2; break;
            }
            world.renderer->draw_overlay(cutin_image, std::round(cx), std::round(cy), width, height);
        }
        // The chat room the hero is in: title, members (owner first), leave.
        if (online && text) {
            if (online->room.id && online->room.version != room_shown) {
                room_shown = online->room.version;
                std::vector<std::string> lines;
                for (const auto& member : online->room.members) {
                    lines.push_back((member.owner ? "\u2605 " : "") + member.name);
                }
                if (online->room_owner()) lines.push_back("/roomkick、/roomowner、/roomlimit、/roompass");
                room_window.show("聊天室：" + online->room.title + "  (" + std::to_string(online->room.members.size()) +
                                     "/" + std::to_string(online->room.limit) + ")",
                                 std::move(lines), "離開");
                room_window.x = 300;
                room_window.y = 120;
                if (options.room_test) room_test_leave = double(SDL_GetTicks()) + 8000;
            }
            if (!online->room.id && room_window.visible) {
                room_window.hide();
                room_shown = ~0u;
            }
            if (options.buystore_sell_test && buystore_sell_step == 0 && vend_role == 0 && !shop.place.visible) {
                for (const auto& sign : sign_hits) {
                    if (!sign.buying || buystore_sign_clicked) continue;
                    if (buystore_sign_seen == 0) buystore_sign_seen = double(SDL_GetTicks());
                    if (double(SDL_GetTicks()) >= buystore_sign_seen + 3000) {
                        push_click({sign.x + sign.w / 2, sign.y + sign.h / 2}, 1);
                        vend_test_next = double(SDL_GetTicks()) + 1500;
                        buystore_sign_clicked = true;
                    }
                    break;
                }
            }
            if (options.vend_buy_test && vend_buy_step == 0 && vend_role == 0 && !shop.place.visible) {
                for (const auto& sign : sign_hits) {
                    if (!sign.vend || sign.buying || vend_sign_clicked) continue;
                    if (vend_sign_seen == 0) vend_sign_seen = double(SDL_GetTicks());
                    if (double(SDL_GetTicks()) >= vend_sign_seen + 3000) {
                        push_click({sign.x + sign.w / 2, sign.y + sign.h / 2}, 1);
                        vend_test_next = double(SDL_GetTicks()) + 1500;
                        vend_sign_clicked = true;
                    }
                    break;
                }
            }
            if (sign_hits.empty()) room_sign_seen = 0;
            else if (room_sign_seen == 0) room_sign_seen = double(SDL_GetTicks());
            if (options.room_test && !online->room.id && !sign_hits.empty() && room_test_leave == 0 &&
                double(SDL_GetTicks()) >= room_sign_seen + 3000) {
                push_click({sign_hits.front().x + sign_hits.front().w / 2, sign_hits.front().y + sign_hits.front().h / 2}, 1);
                room_test_leave = -1;
            }
            if (room_test_leave > 0 && !online->room.id) room_test_leave = -2;
            if (room_test_leave > 0 && double(SDL_GetTicks()) >= room_test_leave) {
                push_click(room_window.button_centre(), 1);
                room_test_leave = -2;
            }
            if (room_window.visible) {
                tag_layer(MainLayer::room);
                world.renderer->draw_overlay(room_window.image(*text), room_window.x, room_window.y, width, height);
            }
            if (vend_box.visible) {
                tag_layer(MainLayer::vend_box);
                world.renderer->draw_overlay(vend_box.image(*text), vend_box.x, vend_box.y, width, height);
            }
            if (buystore_box.visible) {
                tag_layer(MainLayer::buystore_box);
                world.renderer->draw_overlay(buystore_box.image(*text), buystore_box.x, buystore_box.y, width,
                                             height);
            }
        }
        // Trade window, the request box, and --trade-test.
        if (online && text) {
            auto& deal = online->trade;
            if (deal.open && !trade_window.place.visible) {
                trade_window.open(deal.partner);
                trade_shown = ~0u;
            }
            if (!deal.open) trade_window.close();
            if (deal.open && trade_shown != deal.version) {
                trade_shown = deal.version;
                const auto describe = [&](const ro::protocol::InventoryItem& item, std::uint32_t amount) {
                    TradeWindow::Entry entry{{}, icon_of(item.item_id), amount};
                    if (const auto info = db ? db->item_appearance(item.item_id) : std::nullopt) {
                        entry.name = info->display_name;
                    }
                    if (entry.name.empty()) entry.name = "item " + std::to_string(item.item_id);
                    if (item.refine) entry.name = "+" + std::to_string(item.refine) + " " + entry.name;
                    return entry;
                };
                trade_window.theirs = {{}, deal.their_zeny, deal.their_lock};
                for (const auto& item : deal.theirs) trade_window.theirs.items.push_back(describe(item, item.amount));
                trade_window.mine = {{}, deal.my_zeny, deal.my_lock};
                for (const auto& [index, item] : deal.offered) trade_window.mine.items.push_back(describe(item, item.amount));
                trade_window.committed = deal.committed;
                trade_window.changed();
            }
            if (online->trade_request && !trade_box.visible) {
                trade_box.show("交易請求", {online->trade_request->name + " 想跟你交易"}, "接受", "拒絕");
                if (options.trade_test >= 0) trade_test_at = double(SDL_GetTicks()) + 1500;
            } else if (!online->trade_request) {
                trade_box.hide();
            }
            if (trade_box.visible) {
                trade_box.centre(width, height);
                if (trade_test_at > 0 && double(SDL_GetTicks()) >= trade_test_at) {
                    push_click(trade_box.button_centre(), 1);
                    trade_test_at = 0;
                }
                tag_layer(MainLayer::trade_box);
                world.renderer->draw_overlay(trade_box.image(*text), trade_box.x, trade_box.y, width, height);
            }
            // --trade-test: offer the item, then OK, then trade once both are locked.
            if (options.trade_test >= 0 && deal.open && double(SDL_GetTicks()) >= trade_test_at) {
                if (trade_test_step == 0) {
                    trade_test_step = 1;
                    for (const auto& [index, item] : online->inventory()) {
                        if (options.trade_test <= 0 || item.item_id != std::uint32_t(options.trade_test) ||
                            item.wear_state) {
                            continue;
                        }
                        inventory.set_tab(InventoryWindow::tab_of(item));
                        if (const auto at = inventory.slot_centre(index)) push_click(*at, 2);
                        break;
                    }
                } else if (trade_test_step == 1 && deal.pending.empty()) {
                    push_click(trade_window.button_centre(TradeWindow::Part::lock), 1);
                    trade_test_step = 2;
                } else if (trade_test_step == 2 && deal.my_lock && deal.their_lock) {
                    push_click(trade_window.button_centre(TradeWindow::Part::commit), 1);
                    trade_test_step = 3;
                }
                trade_test_at = double(SDL_GetTicks()) + 1500;
            }
            if (amount_prompt.visible && options.trade_test > 0 && amount_prompt.purpose() == 4) {
                for (int i = 0; i < 8; ++i) amount_prompt.backspace();
                amount_prompt.type("1");
                push_click(amount_prompt.ok_centre(), 1);
            }
            if (trade_window.place.visible) {
                tag_layer(MainLayer::trade);
                world.renderer->draw_overlay(trade_window.image(*text), std::round(trade_window.place.x),
                                             std::round(trade_window.place.y), width, height);
            }
        }
        // Party window and a pending invitation.
        if (online && party_window.place.visible) {
            // The hero's own row takes its HP from the character sheet.
            const auto me = online->party.members.find(online->self());
            if (me != online->party.members.end()) {
                const auto hp = std::int32_t(online->sheet().get(ro::protocol::sp_hp));
                const auto max_hp = std::int32_t(online->sheet().get(ro::protocol::sp_max_hp));
                if (me->second.hp != hp || me->second.max_hp != max_hp) {
                    me->second.hp = hp;
                    me->second.max_hp = max_hp;
                    ++online->party.version;
                }
            }
            tag_layer(MainLayer::party);
            world.renderer->draw_overlay(party_window.image(*text, online->party),
                                         std::round(party_window.place.x), std::round(party_window.place.y),
                                         width, height);
        }
        // Guild window and a pending guild invitation.
        if (online && text && guild_window.place.visible && options.guild_skill_test && !guild_skill_clicked &&
            online->guild.skill_points) {
            for (const auto& skill : online->guild.skills) {
                if (skill.id != options.guild_skill_test || !skill.upgradable) continue;
                if (const auto at = guild_window.skill_plus_centre(skill.id, online->guild)) {
                    push_click(*at, 1);
                    guild_skill_clicked = true;
                }
            }
        }
        if (online && text && guild_window.place.visible) {
            tag_layer(MainLayer::guild);
            world.renderer->draw_overlay(guild_window.image(*text, online->guild), std::round(guild_window.place.x),
                                         std::round(guild_window.place.y), width, height);
            // The guild's emblem at the right of the header row.
            if (const auto* emblem = online->emblem_for(online->guild.id, online->guild.emblem)) {
                world.renderer->draw_overlay(*emblem,
                                             std::round(guild_window.place.x) + float(guild_window.width() - 8 - 24),
                                             std::round(guild_window.place.y) + 28, width, height);
            }
        }
        if (online && online->ally_invite && !ally_box.visible && text) {
            ally_box.show("結盟邀請", {"公會「" + online->ally_invite->guild + "」想和我們結盟"}, "同意", "拒絕");
            if (options.guild_test >= 0) ally_test_at = double(SDL_GetTicks()) + 1500;
        } else if (online && !online->ally_invite) {
            ally_box.hide();
        }
        if (ally_box.visible) {
            ally_box.centre(width, height);
            if (ally_test_at > 0 && double(SDL_GetTicks()) >= ally_test_at) {
                push_click(options.guild_test ? ally_box.button_centre() : ally_box.second_centre(), 1);
                ally_test_at = 0;
            }
            tag_layer(MainLayer::ally_box);
            world.renderer->draw_overlay(ally_box.image(*text), ally_box.x, ally_box.y, width, height);
        }
        if (online && online->guild_invite && !guild_box.visible && text) {
            guild_box.show("公會邀請", {"邀請你加入公會", online->guild_invite->name}, "加入", "拒絕");
            if (options.guild_test >= 0) guild_test_at = double(SDL_GetTicks()) + 1500;
        } else if (online && !online->guild_invite) {
            guild_box.hide();
        }
        if (guild_box.visible) {
            guild_box.centre(width, height);
            if (guild_test_at > 0 && double(SDL_GetTicks()) >= guild_test_at) {
                push_click(options.guild_test ? guild_box.button_centre() : guild_box.second_centre(), 1);
                guild_test_at = 0;
            }
            tag_layer(MainLayer::guild_box);
            world.renderer->draw_overlay(guild_box.image(*text), guild_box.x, guild_box.y, width, height);
        }
        // Friends window and a pending friend request.
        if (online && text && friend_window.place.visible) {
            tag_layer(MainLayer::friends);
            world.renderer->draw_overlay(friend_window.image(*text, online->friends),
                                         std::round(friend_window.place.x), std::round(friend_window.place.y),
                                         width, height);
        }
        if (online && online->friend_request && !friend_box.visible && text) {
            friend_box.show("好友邀請", {online->friend_request->name + " 想和你成為好友"}, "同意", "拒絕");
            if (options.friend_test >= 0) friend_test_at = double(SDL_GetTicks()) + 1500;
        } else if (online && !online->friend_request) {
            friend_box.hide();
        }
        if (friend_box.visible) {
            friend_box.centre(width, height);
            if (friend_test_at > 0 && double(SDL_GetTicks()) >= friend_test_at) {
                push_click(options.friend_test ? friend_box.button_centre() : friend_box.second_centre(), 1);
                friend_test_at = 0;
            }
            tag_layer(MainLayer::friend_box);
            world.renderer->draw_overlay(friend_box.image(*text), friend_box.x, friend_box.y, width, height);
        }
        // fx-family: a proposal (ZC_REQ_COUPLE) or adoption offer (ZC_REQ_BABY).
        if (online && online->family.invite && !family_box.visible && text) {
            auto [title, lines] = online->family.invite_text();
            family_box.show(title, lines, "同意", "拒絕");
            if (options.family_test >= 0) family_test_at = double(SDL_GetTicks()) + 1500;
        } else if (online && !online->family.invite) {
            family_box.hide();
        }
        if (family_box.visible) {
            family_box.centre(width, height);
            if (family_test_at > 0 && double(SDL_GetTicks()) >= family_test_at) {
                push_click(options.family_test ? family_box.button_centre() : family_box.second_centre(), 1);
                family_test_at = 0;
            }
            tag_layer(MainLayer::family_box);
            world.renderer->draw_overlay(family_box.image(*text), family_box.x, family_box.y, width, height);
        }
        if (online && online->party_invite && !invite_box.visible && text) {
            invite_box.show("組隊邀請", {"邀請你加入隊伍", online->party_invite->party_name}, "加入", "拒絕");
            if (options.party_test >= 0) party_test_at = double(SDL_GetTicks()) + 1500;
        } else if (online && !online->party_invite) {
            invite_box.hide();
        }
        if (invite_box.visible) {
            invite_box.centre(width, height);
            if (party_test_at > 0 && double(SDL_GetTicks()) >= party_test_at) {
                push_click(options.party_test ? invite_box.button_centre() : invite_box.second_centre(), 1);
                party_test_at = 0;
            }
            tag_layer(MainLayer::invite_box);
            world.renderer->draw_overlay(invite_box.image(*text), invite_box.x, invite_box.y, width, height);
        }
        // Dead: a notice with the way back (CZ_RESTART 0, as R does).
        if (online && online->dead() && !death_notice.visible) {
            death_notice.show("死亡", {"你倒下了。", "可以回到儲存點，或等待復活。"}, "回到儲存點");
            // pc_dead ends the dialog on the server without a packet (rathena
            // pc_close_npc(sd, 2), pc.cpp:9871): the window has nothing left to
            // answer, so it goes too (no packet is sent here).
            npc_window.reset();
            if (options.respawn_test) respawn_test_at = double(SDL_GetTicks()) + 1500;
            if (options.auto_attack) dead_ms = 0;
        } else if (online && !online->dead()) {
            death_notice.hide();
        }
        if (death_notice.visible) {
            death_notice.centre(width, height);
            if (respawn_test_at > 0 && double(SDL_GetTicks()) >= respawn_test_at) {
                push_click(death_notice.button_centre(), 1);
                respawn_test_at = 0;
            }
            tag_layer(MainLayer::death);
            world.renderer->draw_overlay(death_notice.image(*text), death_notice.x, death_notice.y, width,
                                         height);
        }
        if (!npc_window.place.visible) npc_window.placed = false;
        // A new server step (prompts() moved) brings the dialog in front of the
        // other windows, as a roBrowserLegacy component that opens is focused
        // (GUIComponent.js append -> focus); a window clicked later still
        // comes above it (client_events.cpp raise).
        if (npc_window.place.visible && npc_window.prompts() != npc_raised_prompts) {
            npc_raised_prompts = npc_window.prompts();
            ui_stack::stack().raise(layer_name(MainLayer::npc));
        }
        if (npc_window.place.visible && !npc_window.placed) {
            npc_window.placed = true;
            npc_window.place.x = float(std::max(0, (width - npc_window.width()) / 2));
            npc_window.place.y = float(std::max(0, height / 2 - 260));
        }
        if (npc_window.place.visible && online) {
            tag_layer(MainLayer::npc);
            world.renderer->draw_overlay(npc_window.image(*text), std::round(npc_window.place.x),
                                         std::round(npc_window.place.y), width, height);
        }
        if (online) {
            game_windows.world_info.set_hero(world.name, hero.cell); // world_info
            game_windows.partials.set_map(world.name, double(SDL_GetTicks())); // partials: map name banner
            game_windows.draw(window_context(), std::uint32_t(std::time(nullptr)),
                              [&](const ro::RasterImage& image, float x, float y) {
                                  world.renderer->draw_overlay(image, x, y, width, height);
                              });
            // shoptip56: the market / barter / point shop and the cash shop
            // rows under the mouse, when theirs is the top window there.
            const auto top = top_window_at(mouse_x, mouse_y);
            std::optional<item_tooltip::Source> source;
            if (top && *top == "shops_inv") source = game_windows.shops_inv.item_at(mouse_x, mouse_y);
            else if (top && *top == "shop_enchant") source = game_windows.shop_enchant.item_at(mouse_x, mouse_y);
            if (source) draw_source_tip(*source);
        }
        // ui-finish: every window now, group by group in the stack's order.
        install_window_chrome(width, height); // window-chrome: neon outline, close boxes
        ui_stack::recorder().flush(ui_stack::stack(), [&](const ui_stack::LayerRecorder::Draw& d) {
            game_cursor::probe::note(d.image, d.x - float(d.image.origin_x), d.y - float(d.image.origin_y),
                                     d.clickable);
            world.renderer->draw_overlay_now(d.image, d.x, d.y, width, height);
        });
    }
}

} // namespace client
