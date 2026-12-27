// control: the game-thread side of the control socket (docs/2-dev/21-client/215-mcp-checklist.md MCP-01,
// MCP-02). ClientApp::run_control() runs once a frame before
// handle_events(): input is pushed as SDL events, so it goes through the
// same handle_events() code as the mouse and keyboard (UI hits, focus,
// shortcuts), the same way the --ui-test steps do (run_test_step). Screen
// shots are read in present() after the frame is drawn, before the swap.
#include "app/client_app.hpp"
#include "app/hd_pack.hpp"
#include "world/mount_body.hpp"
#include "control/control_server.hpp"
#include "control/mouse_plan.hpp"
#include "ui/window_stack.hpp"
#include "ui/minimap_column.hpp" // gps

#define STB_IMAGE_WRITE_IMPLEMENTATION
#define STB_IMAGE_WRITE_STATIC
#include <stb_image_write.h>

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <ctime>
#include <iostream>

namespace client {

using control::Json;

void ClientApp::init_control() {
    if (!options.event_log.empty()) {
        control_sink = control_log.set_sink(options.event_log);
        if (!control_sink) std::cerr << "event log: cannot write " << options.event_log << '\n';
    }
    if (options.control_file.empty()) return;
    control_server = std::make_unique<control::Server>(control_log, options.control_mode);
    std::string error;
    if (!control_server->start(options.control_file, &error)) {
        std::cerr << "control: " << error << '\n';
        control_server.reset();
        return;
    }
    std::cerr << "control: 127.0.0.1:" << control_server->port() << " mode " << options.control_mode << " (connection file "
              << options.control_file << ")\n";
}

void ClientApp::stop_control() {
    for (auto& shot : control_shots) shot->fail("closed", "the client is quitting");
    control_shots.clear();
    if (control_server) control_server->stop();
    control_server.reset();
}

std::uint64_t ClientApp::control_event(std::string type, Json data) {
    return control_log.add(std::move(type), std::move(data), double(SDL_GetTicks()), std::uint64_t(frame_count));
}

void ClientApp::control_asset_missing(const std::string& path, const std::string& why) {
    if (control_wanted()) control_event("asset_missing", Json(Json::Object{{"path", path}, {"why", why}}));
}

void ClientApp::run_control() {
    control_texts.clear(); // the text of last frame's TEXT_INPUT events was read in its handle_events()
    // The skill events (online_control.cpp) and missing textures go to the
    // record only while someone reads it (the socket or a JSONL file).
    const bool wanted = control_wanted();
    if (online) {
        online->control_log = wanted ? &control_log : nullptr;
        online->control_frame = std::uint64_t(frame_count);
    }
    if (world.renderer && wanted && !world.renderer->on_missing) {
        world.renderer->on_missing = [this](const std::string& path, const std::string& why) { control_asset_missing(path, why); };
    }
    // A map change ends every wait on this map (EventLog::wait: map_changed).
    if (world.name != control_map) {
        control_map = world.name;
        control_event("map", Json(Json::Object{{"map", world.name}}));
    }
    if (!control_server) return;
    while (auto pending = control_server->take()) {
        const auto& cmd = pending->request["cmd"].as_string();
        if (cmd == "state") pending->answer(control_state(pending->request));
        else if (cmd == "input") {
            std::string error;
            auto result = control_input(pending->request, error);
            if (error.empty()) pending->answer(std::move(result));
            else pending->fail("bad_input", error);
        } else if (cmd == "settings") {
            // hd-toggle: {"cmd":"settings","hd_textures":true|false}, the
            // settings window's switch for tests (the window is online
            // only). Applied with the window's changes in update_session();
            // read the result from state hd_textures on a later frame.
            // weather-switch: also "weather":true|false (state weather).
            const auto& hd = pending->request["hd_textures"];
            const auto& weather_on = pending->request["weather"];
            if ((!hd.is_bool() && !weather_on.is_bool()) || (!hd.is_null() && !hd.is_bool()) ||
                (!weather_on.is_null() && !weather_on.is_bool())) {
                pending->fail("bad_input", "settings takes hd_textures and/or weather: true or false");
            } else {
                auto& s = game_windows.settings;
                if (hd.is_bool() && s.hd_textures != hd.as_bool()) {
                    s.hd_textures = hd.as_bool();
                    ++s.version;
                }
                if (weather_on.is_bool() && s.weather != weather_on.as_bool()) {
                    s.weather = weather_on.as_bool();
                    ++s.version;
                }
                pending->answer(Json(Json::Object{{"hd_textures", s.hd_textures}, {"weather", s.weather}}));
            }
        } else if (cmd == "resources") {
            pending->answer(resource_usage());
        } else if (cmd == "screenshot") {
            control_shots.push_back(std::move(pending)); // read in present()
        } else {
            pending->fail("unknown", "unknown command " + cmd);
        }
    }
}

Json ClientApp::control_state(const Json& request) {
    std::set<std::string> fields;
    for (const auto& f : request["fields"].as_array()) fields.insert(f.as_string());
    const auto want = [&](const char* name) { return fields.empty() || fields.contains(name); };
    Json out;
    out.set("frame_seq", frame_count).set("event_seq", control_log.last_seq());
    if (want("canvas")) {
        // Input and the boxes below are in logical pixels (ui_scale.hpp);
        // a screenshot has pixel_w x pixel_h real pixels.
        out.set("canvas", Json(Json::Object{{"width", width}, {"height", height}, {"pixel_width", pixel_w},
                                            {"pixel_height", pixel_h}, {"scale", ui_scale::current()},
                                            // hd-camera-check: the view the input turned (degrees, world units)
                                            {"camera", Json(Json::Object{{"yaw", double(camera.yaw)},
                                                                         {"pitch", double(camera.pitch)},
                                                                         {"distance", double(camera.distance)},
                                                                         // hd2d: what was drawn (camera_rig.hpp)
                                                                         {"view_pitch", double(camera.view_pitch)},
                                                                         {"view_distance", double(camera.view_distance)},
                                                                         {"fov", double(camera.fov)},
                                                                         {"aim", Json(Json::Array{double(camera_target[0]),
                                                                                                  double(camera_target[1]),
                                                                                                  double(camera_target[2])})},
                                                                         {"close_up", camera_rig.close_up()},
                                                                         // hd2d phase 2: the picked close-up pitch
                                                                         // and the fade (311-hd2d.md §3.2)
                                                                         {"close_up_pitch", close_up_sight.valid ? double(close_up_sight.pitch) : -1.0},
                                                                         {"fade_targets", int(close_up_targets.size())},
                                                                         {"fade_strength", world.renderer ? double(world.renderer->occluder_fade().strength()) : 0.0}})}}));
        // hd2d: the HD-2D switches (graphics_option.hpp).
        const auto& g = game_windows.graphics.options;
        out.set("hd2d", Json(Json::Object{{"preset", g.hd2d}, {"vignette", g.vignette}, {"grading", g.grading},
                                          {"tone_map", g.tone_map}, {"bloom_mips", g.bloom_mips},
                                          {"smooth_camera", g.smooth_camera}, {"dialog_camera", g.dialog_camera},
                                          {"camera_shake", g.camera_shake}, {"fov", double(g.fov)},
                                          {"dof", g.dof}, {"dof_focus", double(post_process.dof_focus())},
                                          {"ambient_dust", g.ambient_dust}, {"ambient_sunbeams", g.ambient_beams},
                                          {"ambient_by_map", g.ambient_auto}}));
        // hd-render: the supersampling setting and the picture it draws (0 x 0 when off).
        out.set("render_scale", Json(Json::Object{{"percent", game_windows.settings.render_scale},
                                                  {"width", supersample.width()}, {"height", supersample.height()},
                                                  {"msaa", supersample.samples()}, {"gpu_ms", supersample.gpu_ms()}}));
    }
    if (want("scene")) {
        out.set("scene", online ? "online" : "offline");
        out.set("map", world.name);
        out.set("loading", online ? !online->ready() : false);
        if (online) out.set("status", online->status());
    }
    if (want("hero")) {
        Json h;
        h.set("cell", Json(Json::Array{int(hero.cell.x), int(hero.cell.y)})).set("name", hero_name).set("hp", hero_hp)
            .set("max_hp", hero_max_hp);
        h.set("world", Json(Json::Array{hero.x, hero.z})); // hd2d: feet in world units (camera aim checks)
        // sit-turn: sitting, sprite direction (0 south, clockwise) and head turn (0-2).
        h.set("sitting", hero.sitting).set("direction", int(hero.direction)).set("head_direction", int(hero.head_direction));
        if (online) h.set("id", online->self()).set("dead", online->dead()).set("target", online->target());
        // The class whose body is drawn (mount_body.hpp: mounts, outfits).
        if (online) {
            h.set("body", int(mount_body::drawn_job(online->hero_look().job, online->self_state.option,
                                                    online->all_riding(online->self()))));
        }
        if (online) { // cooldown fan (cooldowns.hpp)
            Json cooling = Json(Json::Array{});
            for (const auto& c : online->cooldowns.active(double(SDL_GetTicks()))) {
                Json entry;
                entry.set("kind", c.kind).set("passed", double(c.passed)).set("left_ms", int(c.left_ms));
                if (c.kind == "status") entry.set("status", c.status);
                else if (c.kind != "global") entry.set("id", int(c.id));
                cooling.push(entry);
            }
            h.set("cooldowns", cooling);
        }
        if (online) if (const auto cast = online->casts.find(online->self()); cast != online->casts.end()) {
            h.set("casting", Json(Json::Object{{"skill", cast->second.skill}, {"elapsed_ms", cast->second.elapsed_ms},
                                               {"total_ms", cast->second.total_ms}}));
        }
        out.set("hero", h);
    }
    if (want("scrollbars")) {
        // scrollbar-drag (client_scrollbars.cpp): each window's list bar while
        // it has more rows than fit: track, thumb and hit [x, y, w, h] in
        // logical pixels, total / shown / first rows, dragging.
        out.set("scrollbars", scroll_bars_state());
    }
    if (want("gps")) {
        // gps (client_gps.cpp): the GPS state and its route; the small
        // buttons left of the minimap with their rectangles [x, y, w, h].
        out.set("gps", gps_state());
        Json buttons = Json(Json::Array{});
        for (const auto& b : minimap_column::drawn()) {
            buttons.push(Json(Json::Object{{"name", b.name},
                                           {"rect", Json(Json::Array{double(b.x), double(b.y), double(b.w), double(b.h)})},
                                           {"lit", b.lit}}));
        }
        out.set("minimap_buttons", buttons);
    }
    if (want("minimap")) {
        // minimap-markers (client_minimap.cpp): the named marks drawn last
        // frame, centres in logical screen pixels, and whether NPCs are shown.
        const float left = float(width - minimap.width() - 8), top = 8;
        Json marks = Json(Json::Array{});
        const auto& places = minimap.named_places();
        const auto& names = minimap.named_names();
        for (std::size_t i = 0; i < places.size() && i < names.size(); ++i) {
            marks.push(Json(Json::Object{{"name", names[i]},
                                         {"x", double(left + float(places[i].first))},
                                         {"y", double(top + float(places[i].second))}}));
        }
        out.set("minimap", Json(Json::Object{{"visible", minimap.visible},
                                             {"npcs", game_windows.settings.minimap_npcs},
                                             {"marks", marks}}));
    }
    if (want("windows")) {
        Json shown = Json(Json::Array{});
        const auto& order = ui_stack::stack().order();
        const auto& drawn = ui_stack::recorder().shown();
        for (const auto& key : order) { // bottom first
            if (drawn.contains(key)) shown.push(key);
        }
        for (const auto& key : drawn) {
            if (std::find(order.begin(), order.end(), key) == order.end()) shown.push(key);
        }
        out.set("windows", shown);
        // window-chrome: each window's outline (logical pixels x, y, w, h);
        // the close box sits 4 px in from its top-right corner.
        Json frames;
        for (const auto& [key, f] : ui_stack::recorder().frames()) {
            frames.set(key, Json(Json::Array{double(f.x), double(f.y), double(f.w), double(f.h)}));
        }
        out.set("window_frames", frames);
        // ui-live-checks (2026-12-08): each window's ui::Panel images and
        // their buttons [x, y, w, h, action, arg] (the window's own Action
        // enum), so a scenario can click a named button.
        Json panels;
        for (const auto& [key, shots] : ui_stack::recorder().panels()) {
            Json list = Json(Json::Array{});
            for (const auto& shot : shots) {
                Json hots = Json(Json::Array{});
                for (const auto& h : shot.hots) {
                    hots.push(Json(Json::Array{double(h[0]), double(h[1]), double(h[2]), double(h[3]), int(h[4]),
                                               int(h[5])}));
                }
                list.push(Json(Json::Object{
                    {"frame", Json(Json::Array{double(shot.frame[0]), double(shot.frame[1]), double(shot.frame[2]),
                                               double(shot.frame[3])})},
                    {"hots", hots}}));
            }
            panels.set(key, list);
        }
        out.set("window_panels", panels);
        // The bag, storage and cart slots on their current tab (centre of
        // each slot in view) and the amount box (purpose: AmountPrompt).
        const auto bag = [&](const InventoryWindow& w, const auto& items) {
            Json slots = Json(Json::Array{});
            if (w.visible) {
                for (const auto& [index, item] : items) {
                    const auto at = w.slot_centre(index);
                    if (!at) continue;
                    slots.push(Json(Json::Object{{"index", int(index)}, {"item_id", int(item.item_id)},
                                                 {"amount", int(item.amount)}, {"x", double((*at)[0])},
                                                 {"y", double((*at)[1])}}));
                }
            }
            return Json(Json::Object{{"visible", w.visible}, {"tab", int(w.tab())}, {"slots", slots}});
        };
        if (online) {
            out.set("bag", bag(inventory, online->inventory()));
            out.set("storage", bag(storage_window, online->storage()));
            out.set("cart", bag(cart_window, online->cart()));
            // item tooltip check: the worn items' rows in the equipment window.
            Json worn = Json(Json::Array{});
            if (equip_window.place.visible) {
                for (const auto& [index, item] : online->inventory()) {
                    if (!item.wear_state) continue;
                    const auto at = equip_window.row_centre(index);
                    if (!at) continue;
                    worn.push(Json(Json::Object{{"index", int(index)}, {"item_id", int(item.item_id)},
                                                {"x", double((*at)[0])}, {"y", double((*at)[1])}}));
                }
            }
            out.set("equip", Json(Json::Object{{"visible", equip_window.place.visible}, {"slots", worn}}));
        }
        Json amount;
        amount.set("visible", amount_prompt.visible);
        if (amount_prompt.visible) {
            const auto ok = amount_prompt.ok_centre();
            amount.set("purpose", amount_prompt.purpose()).set("index", int(amount_prompt.index()))
                .set("ok", Json(Json::Array{double(ok[0]), double(ok[1])}));
        }
        out.set("amount", amount);
        // two-account checks (2026-12-08): the trade window (both sides'
        // items, locks, buttons), the trade request and party invite boxes
        // (accept / decline points) and the party members' HP as this
        // client holds them.
        const auto point = [](std::array<float, 2> p) { return Json(Json::Array{double(p[0]), double(p[1])}); };
        const auto notice = [&](const NoticeWindow& box) {
            Json b;
            b.set("visible", box.visible);
            if (box.visible) b.set("accept", point(box.button_centre())).set("decline", point(box.second_centre()));
            return b;
        };
        out.set("trade_box", notice(trade_box));
        // M4-3 side-by-side (2026-12-12): the NPC shop window, also used for the
        // vending setup (vend 1), a shop being browsed and the store search:
        // mode, rows with their centres (in view) and the buttons.
        {
            static constexpr const char* modes[] = {"none", "choose", "buy", "sell"};
            Json s;
            s.set("visible", shop.place.visible).set("mode", modes[int(shop.mode())]).set("vend", vend_role);
            if (shop.place.visible) {
                Json rows = Json(Json::Array{});
                for (int i = 0; i < int(shop.rows().size()); ++i) {
                    const auto& row = shop.rows()[std::size_t(i)];
                    Json r;
                    r.set("item_id", int(row.item_id)).set("index", int(row.index)).set("price", double(row.price))
                        .set("max", row.max).set("cart", row.cart);
                    if (const auto at = shop.row_centre(i)) r.set("x", double((*at)[0])).set("y", double((*at)[1]));
                    rows.push(r);
                }
                using Part = ShopWindow::Pick::Part;
                s.set("rows", rows).set("buy", point(shop.button_centre(Part::buy)))
                    .set("sell", point(shop.button_centre(Part::sell))).set("ok", point(shop.button_centre(Part::ok)))
                    .set("cancel", point(shop.button_centre(Part::cancel)));
            }
            // the room and shop signs over the heads (a click on a shop sign browses it)
            Json signs = Json(Json::Array{});
            for (const auto& sign : sign_hits) {
                signs.push(Json(Json::Object{{"id", int(sign.id)}, {"vend", sign.vend}, {"buying", sign.buying},
                                             {"x", double(sign.x + sign.w / 2)}, {"y", double(sign.y + sign.h / 2)}}));
            }
            s.set("signs", signs);
            out.set("shop", s);
        }
        out.set("invite_box", notice(invite_box));
        if (online) {
            const auto& deal = online->trade;
            Json t;
            t.set("open", deal.open).set("visible", trade_window.place.visible);
            if (deal.open) {
                Json theirs = Json(Json::Array{}), mine = Json(Json::Array{});
                for (const auto& item : deal.theirs) {
                    theirs.push(Json(Json::Object{{"item_id", int(item.item_id)}, {"amount", int(item.amount)}}));
                }
                for (const auto& [index, item] : deal.offered) {
                    mine.push(Json(Json::Object{{"index", int(index)}, {"item_id", int(item.item_id)},
                                                {"amount", int(item.amount)}}));
                }
                t.set("partner", deal.partner).set("theirs", theirs).set("mine", mine)
                    .set("their_lock", deal.their_lock).set("my_lock", deal.my_lock);
            }
            if (trade_window.place.visible) {
                t.set("buttons", Json(Json::Object{{"zeny", point(trade_window.button_centre(TradeWindow::Part::zeny))},
                                                   {"lock", point(trade_window.button_centre(TradeWindow::Part::lock))},
                                                   {"commit", point(trade_window.button_centre(TradeWindow::Part::commit))},
                                                   {"cancel", point(trade_window.button_centre(TradeWindow::Part::cancel))}}));
            }
            out.set("trade", t);
            Json members = Json(Json::Array{});
            for (const auto& [aid, m] : online->party.members) {
                members.push(Json(Json::Object{{"aid", int(aid)}, {"name", m.info.name}, {"leader", m.info.leader},
                                               {"online", m.info.online}, {"hp", int(m.hp)}, {"max_hp", int(m.max_hp)}}));
            }
            out.set("party", Json(Json::Object{{"name", online->party.name}, {"members", members}}));
        }
        out.set("npc_dialog", npc_window.place.visible);
        {
            // clientfix E: what the NPC window waits for and its menu, so a
            // test can pick an entry with Up / Down / Enter.
            static constexpr const char* waits[] = {"none", "next", "close", "menu", "number", "text"};
            Json options = Json(Json::Array{});
            for (const auto& option : npc_window.options()) options.push(option);
            out.set("npc", Json(Json::Object{{"id", int(npc_window.npc())}, {"wait", waits[int(npc_window.wait())]},
                                             {"selected", npc_window.selected()}, {"options", options},
                                             {"text", npc_window.plain_text()}, {"prompts", int(npc_window.prompts())},
                                             {"frame", Json(Json::Array{double(npc_window.place.x), double(npc_window.place.y),
                                                                        double(npc_window.width()), double(npc_window.height())})}}));
        }
        // npc-links: the clickable link labels of the NPC window, with the
        // point to click (logical pixels).
        Json links = Json(Json::Array{});
        if (npc_window.place.visible) {
            static constexpr const char* kinds[] = {"none", "navi", "item", "url", "tipbox"};
            for (const auto& box : npc_window.links()) {
                links.push(Json(Json::Object{
                    {"label", box.label},
                    {"kind", kinds[int(box.link.kind)]},
                    {"info", box.link.info},
                    {"at", Json(Json::Array{double(npc_window.place.x + float(box.x) + float(box.w) / 2),
                                            double(npc_window.place.y + float(box.y) + float(box.h) / 2)})}}));
            }
        }
        out.set("npc_links", links);
    }
    if (want("focus")) {
        const bool npc_input = npc_window.place.visible &&
                               (npc_window.wait() == NpcWindow::Wait::number || npc_window.wait() == NpcWindow::Wait::text);
        static constexpr const char* names[] = {"none", "game_windows", "chat", "amount", "npc"};
        out.set("focus", names[int(hotkeys::text_focus(game_windows.typing(), chat.typing, amount_prompt.visible, npc_input))]);
        out.set("mouse", Json(Json::Array{mouse_x, mouse_y}));
        // clientfix D: the game cursor's Cursor.ACTION number (game_cursor.hpp
        // Type: 0 DEFAULT, 5 ATTACK, ...), as last set by its controller.
        out.set("cursor_type", cursor_rt.state.type());
    }
    if (want("aim")) {
        if (aiming) out.set("aim", Json(Json::Object{{"skill", aiming->skill}, {"ground", aiming->ground}, {"name", aiming->name}}));
        else out.set("aim", Json());
    }
    if (want("units") && online) {
        Json units = Json(Json::Array{});
        const auto unit_json = [&](const Hit& hit) {
            Json u;
            u.set("id", hit.id).set("box", Json(Json::Array{hit.left, hit.top, hit.right, hit.bottom}));
            u.set("kind", hit.item ? "item" : hit.npc ? "npc" : hit.player ? "player" : "unit");
            if (hit.item) {
                if (const auto it = online->items().find(hit.id); it != online->items().end()) {
                    u.set("cell", Json(Json::Array{int(it->second.spot.cell.x), int(it->second.spot.cell.y)})).set("name", it->second.name);
                }
            } else if (const auto a = online->actors().find(hit.id); a != online->actors().end()) {
                u.set("cell", Json(Json::Array{int(a->second.motion.cell.x), int(a->second.motion.cell.y)}))
                    .set("name", a->second.info.name)
                    .set("server_name", a->second.server_name.empty() ? a->second.info.name : a->second.server_name)
                    .set("type", int(a->second.info.kind))
                    .set("class", int(a->second.info.look.job))
                    .set("is_boss", int(a->second.info.is_boss)) // minimap-markers: rathena e_mob_bosstype
                    .set("body", int(mount_body::drawn_job(a->second.info.look.job, a->second.info.option,
                                                           online->all_riding(hit.id))));
                if (a->second.info.kind == 5) u.set("kind", "monster"); // 5: monster (as run_test_step)
                // ZC_SUMMON_HP_INIT / UPDATE and ZC_TARGET_SPIRITS (world/unit_counters.hpp).
                if (const auto bar = online->summon_hp.find(hit.id); bar != online->summon_hp.end()) {
                    u.set("summon_hp", Json(Json::Array{int(bar->second.hp), int(bar->second.max_hp)}));
                }
                if (const auto scars = online->shadow_scars.find(hit.id); scars != online->shadow_scars.end()) {
                    u.set("shadow_scars", int(scars->second));
                }
            }
            return u;
        };
        for (const auto& hit : hits) units.push(unit_json(hit));
        // The hero's own pet, homunculus and mercenary are not click targets
        // (render_world.cpp keeps them in own_pet_hit / own_companion_hit for
        // their menus); listed here too, with "owner" the hero's ID.
        const auto own = [&](const std::optional<Hit>& hit, const char* kind) {
            if (!hit) return;
            Json u = unit_json(*hit);
            u.set("kind", kind).set("owner", online->self());
            units.push(u);
        };
        own(own_pet_hit, "pet");
        own(own_companion_hit[0], "homunculus");
        own(own_companion_hit[1], "mercenary");
        out.set("units", units);
    }
    if (want("memorial") && online) { // memorial: the instance and its window (memorial_data.hpp)
        const auto& m = online->memorial;
        if (!m.active()) {
            out.set("memorial", Json());
        } else {
            static constexpr const char* phases[] = {"none", "waiting", "made"};
            const auto now = std::uint64_t(std::time(nullptr));
            Json j;
            j.set("phase", phases[int(m.instance.phase)]).set("name", m.instance.name);
            j.set("place", m.instance.place ? Json(int(*m.instance.place)) : Json());
            j.set("time_limit", double(m.instance.time_limit)).set("idle_limit", double(m.instance.idle_limit));
            j.set("time_left", double(memorial::seconds_left(m.instance.time_limit, now)));
            j.set("idle_left", double(memorial::seconds_left(m.instance.idle_limit, now)));
            Json lines = Json(Json::Array{});
            for (auto& line : m.lines(now)) lines.push(std::move(line));
            j.set("lines", lines);
            const auto& w = game_windows.memorial;
            j.set("visible", w.panel.place.visible).set("asking", w.asking());
            Json buttons = Json(Json::Object{});
            for (const auto& [name, action] : {std::pair{"destroy", int(MemorialWindow::destroy)},
                                               std::pair{"yes", int(MemorialWindow::confirm_yes)},
                                               std::pair{"no", int(MemorialWindow::confirm_no)}}) {
                if (const auto at = w.centre_of(action)) buttons.set(name, Json(Json::Array{double((*at)[0]), double((*at)[1])}));
            }
            j.set("buttons", buttons);
            out.set("memorial", j);
        }
    }
    if (want("bg_queue") && online) { // bg_queue: the queue and its window (bg_queue_data.hpp)
        const auto& q = online->bg_queue;
        const auto& w = game_windows.bg_queue;
        Json j;
        Json list = Json(Json::Array{});
        if (q.battlegrounds) {
            for (const auto& bg : *q.battlegrounds) {
                list.push(Json(Json::Object{{"name", bg.name}, {"display", bg.display},
                                            {"alone", bg.applies[0]}, {"party", bg.applies[1]}, {"guild", bg.applies[2]}}));
            }
        }
        j.set("list", list).set("queued", q.queued.empty() ? Json() : Json(q.queued));
        j.set("waiting", q.waiting ? Json(double(*q.waiting)) : Json());
        if (q.lobby) {
            j.set("lobby", Json(Json::Object{{"name", q.lobby->name},
                                             {"left_ms", std::max(0.0, q.lobby->until_ms - double(SDL_GetTicks()))}}));
        } else {
            j.set("lobby", Json());
        }
        j.set("visible", w.panel.place.visible).set("asking", double(w.asking()));
        // batch 10: ZC_BATTLEFIELD_NOTIFY_POINT, camp A then camp B (null: none on this map)
        j.set("score", q.score ? Json(Json::Array{double((*q.score)[0]), double((*q.score)[1])}) : Json());
        j.set("picked", w.picked() ? Json(double(*w.picked())) : Json());
        j.set("picture", w.picture_shown().empty() ? Json() : Json(w.picture_shown())); // battle_field\<file> drawn
        Json buttons = Json(Json::Object{});
        const auto put = [&](const std::string& name, int action, int arg = -1) {
            if (const auto at = w.centre_of(action, arg)) buttons.set(name, Json(Json::Array{double((*at)[0]), double((*at)[1])}));
        };
        if (q.battlegrounds) {
            for (std::size_t i = 0; i < q.battlegrounds->size(); ++i) put("row" + std::to_string(i), BgQueueWindow::row, int(i));
        }
        put("individual", BgQueueWindow::apply, bg_queue::kind_alone);
        put("party", BgQueueWindow::apply, bg_queue::kind_party);
        put("guild", BgQueueWindow::apply, bg_queue::kind_guild);
        put("cancel", BgQueueWindow::cancel);
        put("yes", BgQueueWindow::yes);
        put("no", BgQueueWindow::no);
        put("accept", BgQueueWindow::accept);
        put("decline", BgQueueWindow::decline);
        j.set("buttons", buttons);
        out.set("bg_queue", j);
    }
    if (want("weather")) { // weather-switch: the setting and the weather drawn (Weather::describe)
        out.set("weather", Json(Json::Object{{"enabled", game_windows.settings.weather},
                                             {"active", weather.describe()}}));
    }
    if (want("hd_textures")) {
        // hd_pack.hpp: the setting, the packs found, and whether the current
        // map reads from them (a switch applies to the shown map at once,
        // MapRenderer::switch_hd_layer).
        Json packs = Json(Json::Array{});
        for (const auto& name : hd_pack::packs()) packs.push(name);
        const bool loaded = world.renderer && world.renderer->uses_hd_pack();
        out.set("hd_textures",
                Json(Json::Object{{"enabled", game_windows.settings.hd_textures}, {"packs", packs},
                                  {"map_uses_pack", loaded},
                                  {"textures_from_pack", world.renderer ? int(world.renderer->stats().hd_textures) : 0}}));
    }
    if (want("chat") && online) {
        Json lines = Json(Json::Array{});
        // From the chat box: online->chat_lines is emptied into it every frame
        // (client_update.cpp), so it was nearly always empty here.
        for (auto& line : chat.last_lines(10)) lines.push(std::move(line));
        out.set("chat", lines);
    }
    return out;
}

Json ClientApp::control_input(const Json& request, std::string& error) {
    // The actions: one object, or "actions": [ ... ] pushed in order this frame.
    std::vector<Json> actions;
    if (request["actions"].is_array()) {
        for (const auto& a : request["actions"].as_array()) actions.push_back(a);
    } else {
        actions.push_back(request);
    }
    if (actions.empty() || actions.size() > 32) {
        error = "1 to 32 actions";
        return {};
    }
    // Check everything first: a bad action sends nothing (docs/2-dev/21-client/215-mcp-checklist.md MCP-09).
    for (const auto& a : actions) {
        const auto& kind = a["kind"].as_string();
        const bool xy = a["x"].is_number() && a["y"].is_number();
        if (kind == "click" || kind == "move" || kind == "wheel" || kind == "down" || kind == "up") {
            if (!xy) return error = kind + " needs x and y", Json();
            const double x = a["x"].as_number(), y = a["y"].as_number();
            if (x < 0 || y < 0 || x >= width || y >= height) return error = kind + " outside the canvas", Json();
            // A button for the press and release kinds (control_mouse::parse_button).
            if (a.has("button") && (kind == "move" || kind == "wheel")) return error = kind + " takes no button", Json();
            if (a.has("button") && (!a["button"].is_string() || !control_mouse::parse_button(a["button"].as_string()) ||
                                    a["button"].as_string().empty())) {
                return error = "button is left, right or middle", Json();
            }
            if (a.has("mods")) {
                if (!a["mods"].is_array()) return error = "mods is a list of shift, ctrl, alt", Json();
                for (const auto& m : a["mods"].as_array()) {
                    if (!m.is_string() || !control_mouse::parse_mod(m.as_string())) return error = "mods is a list of shift, ctrl, alt", Json();
                }
            }
        } else if (kind == "key") {
            if (SDL_GetKeyFromName(a["key"].as_string().c_str()) == SDLK_UNKNOWN) return error = "unknown key " + a["key"].as_string(), Json();
        } else if (kind == "text" || kind == "say") {
            if (!a["text"].is_string() || a["text"].as_string().empty() || a["text"].as_string().size() > 255) {
                return error = kind + " needs 1 to 255 bytes of text", Json();
            }
            if (kind == "say" && !online) return error = "say needs the online client", Json();
        } else {
            return error = "kind is click, down, up, move, wheel, key, text or say", Json();
        }
    }
    const auto cursor = control_log.last_seq(); // taken before the input (wait_event after_seq)
    Json echo = Json(Json::Array{});
    for (const auto& a : actions) {
        const auto& kind = a["kind"].as_string();
        const std::array<float, 2> at{float(a["x"].as_number()), float(a["y"].as_number())};
        if (kind == "click" || kind == "down" || kind == "up" || kind == "move" || kind == "wheel") {
            // control_mouse::plan (mouse_plan.hpp): motion with its relative
            // part, then the press / release of the chosen button, all through
            // handle_events() like a real mouse; `mods` held around them.
            // ui-live-checks (2026-12-08) added down / up for dragging items;
            // hd-camera-check (2026-12-09) the right and middle buttons and
            // mods, for the right-drag camera turn and Shift tilt.
            control_mouse::Action action{kind, at};
            action.button = control_mouse::parse_button(a["button"].as_string()).value_or(control_mouse::Button::left);
            action.clicks = int(a["clicks"].as_number(1));
            action.dy = float(a["dy"].as_number(1));
            for (const auto& m : a["mods"].as_array()) action.mods |= control_mouse::parse_mod(m.as_string()).value_or(0);
            if (!control_mods_event) control_mods_event = SDL_RegisterEvents(1);
            for (const auto& step : control_mouse::plan(action, control_cursor)) {
                SDL_Event e{};
                switch (step.kind) {
                case control_mouse::Step::Kind::set_mods:
                case control_mouse::Step::Kind::restore_mods:
                    e.type = control_mods_event;
                    e.user.code = step.kind == control_mouse::Step::Kind::set_mods ? 1 : 0;
                    e.user.data1 = reinterpret_cast<void*>(std::uintptr_t(step.mods));
                    break;
                case control_mouse::Step::Kind::motion:
                    e.type = SDL_EVENT_MOUSE_MOTION;
                    e.motion.x = step.x;
                    e.motion.y = step.y;
                    e.motion.xrel = step.xrel;
                    e.motion.yrel = step.yrel;
                    break;
                case control_mouse::Step::Kind::down:
                case control_mouse::Step::Kind::up:
                    // as push_click / push_release (world.cpp), any button
                    e.type = step.kind == control_mouse::Step::Kind::down ? SDL_EVENT_MOUSE_BUTTON_DOWN : SDL_EVENT_MOUSE_BUTTON_UP;
                    e.button.button = std::uint8_t(step.button);
                    e.button.down = step.kind == control_mouse::Step::Kind::down;
                    e.button.clicks = std::uint8_t(step.clicks);
                    e.button.x = step.x;
                    e.button.y = step.y;
                    break;
                case control_mouse::Step::Kind::wheel:
                    e.type = SDL_EVENT_MOUSE_WHEEL;
                    e.wheel.y = step.dy;
                    e.wheel.mouse_x = step.x;
                    e.wheel.mouse_y = step.y;
                    break;
                }
                e.common.reserved = control_mark;
                SDL_PushEvent(&e);
            }
        } else if (kind == "key") {
            SDL_Keymod mod = SDL_KMOD_NONE;
            for (const auto& m : a["mods"].as_array()) {
                if (m.as_string() == "shift") mod |= SDL_KMOD_LSHIFT;
                if (m.as_string() == "ctrl") mod |= SDL_KMOD_LCTRL;
                if (m.as_string() == "alt") mod |= SDL_KMOD_LALT;
            }
            SDL_Event key{};
            key.type = SDL_EVENT_KEY_DOWN;
            key.common.reserved = control_mark;
            key.key.key = SDL_GetKeyFromName(a["key"].as_string().c_str());
            key.key.scancode = SDL_GetScancodeFromKey(key.key.key, nullptr);
            key.key.mod = mod;
            key.key.down = true;
            key.key.windowID = SDL_GetWindowID(window);
            SDL_PushEvent(&key);
            key.type = SDL_EVENT_KEY_UP;
            key.key.down = false;
            SDL_PushEvent(&key);
        } else if (kind == "text") {
            // SDL keeps only the pointer: the text lives until next frame's run_control().
            control_texts.push_back(a["text"].as_string());
            SDL_Event text{};
            text.type = SDL_EVENT_TEXT_INPUT;
            text.common.reserved = control_mark;
            text.text.text = control_texts.back().c_str();
            text.text.windowID = SDL_GetWindowID(window);
            SDL_PushEvent(&text);
        } else if (kind == "say") {
            // What Enter on the chat line sends (GM @ commands too). It comes with no event that would mark it.
            auto& ui = game_windows.plugin_ui;
            const bool before = ui.scripted();
            ui.set_scripted(!options.control_may_grant);
            send_typed(a["text"].as_string());
            ui.set_scripted(before);
        }
        echo.push(a);
    }
    control_event("input", Json(Json::Object{{"actions", echo}}));
    Json out;
    out.set("accepted", true).set("cursor", cursor).set("frame_seq", frame_count);
    return out;
}

void ClientApp::control_screenshots() {
    control::answer_screenshots(control_shots, width, height, pixel_w, pixel_h, frame_count, control_log.last_seq());
}

// Reads the frame just drawn (before the swap) and answers the screenshot
// requests; the login screen uses it too (login_screen.cpp, char select MCP).
void control::answer_screenshots(std::vector<std::unique_ptr<Pending>>& control_shots, int width, int height, int pixel_w,
                                  int pixel_h, std::uint64_t frame_count, std::uint64_t last_seq) {
    if (control_shots.empty()) return;
    if (pixel_w <= 0 || pixel_h <= 0) {
        for (auto& shot : control_shots) shot->fail("no_frame", "the window has no pixels (minimized)");
        control_shots.clear();
        return;
    }
    std::vector<std::uint8_t> pixels(std::size_t(pixel_w) * pixel_h * 4);
    glPixelStorei(GL_PACK_ALIGNMENT, 1);
    glReadPixels(0, 0, pixel_w, pixel_h, GL_RGBA, GL_UNSIGNED_BYTE, pixels.data()); // as save_screenshot (world.cpp)
    for (auto& shot : control_shots) {
        const auto& req = shot->request;
        // The crop is in logical pixels, like the state's boxes.
        const double k = width > 0 ? double(pixel_w) / width : 1;
        int x0 = 0, y0 = 0, w = pixel_w, h = pixel_h;
        if (req["crop"].is_object()) {
            const auto& c = req["crop"];
            x0 = std::clamp(int(std::floor(c["x"].as_number() * k)), 0, pixel_w - 1);
            y0 = std::clamp(int(std::floor(c["y"].as_number() * k)), 0, pixel_h - 1);
            w = std::clamp(int(std::ceil(c["w"].as_number(width) * k)), 1, pixel_w - x0);
            h = std::clamp(int(std::ceil(c["h"].as_number(height) * k)), 1, pixel_h - y0);
        }
        // The image is in logical pixels times scale (the input's
        // coordinates); "native": true keeps the window's real pixels.
        const double scale = std::clamp(req["scale"].as_number(1), 0.1, 1.0);
        const double unit = req["native"].as_bool() ? 1.0 : k;
        const int ow = std::max(1, int(w / unit * scale)), oh = std::max(1, int(h / unit * scale));
        if (std::size_t(ow) * oh > std::size_t(4096) * 4096) {
            shot->fail("too_big", "image over 4096x4096 pixels");
            continue;
        }
        std::vector<std::uint8_t> rgb(std::size_t(ow) * oh * 3);
        for (int y = 0; y < oh; ++y) {
            const int sy = y0 + std::min(h - 1, int((y + 0.5) * h / oh));
            const auto* row = pixels.data() + std::size_t(pixel_h - 1 - sy) * pixel_w * 4; // GL rows go up
            for (int x = 0; x < ow; ++x) {
                const auto* p = row + std::size_t(x0 + std::min(w - 1, int((x + 0.5) * w / ow))) * 4;
                std::copy_n(p, 3, rgb.data() + (std::size_t(y) * ow + x) * 3);
            }
        }
        std::string png;
        const auto sink = [](void* context, void* data, int size) {
            static_cast<std::string*>(context)->append(static_cast<const char*>(data), std::size_t(size));
        };
        if (!stbi_write_png_to_func(sink, &png, ow, oh, 3, rgb.data(), ow * 3)) {
            shot->fail("encode", "PNG encoding failed");
            continue;
        }
        Json out;
        out.set("png_base64", control::base64(reinterpret_cast<const std::uint8_t*>(png.data()), png.size()))
            .set("width", ow).set("height", oh).set("frame_seq", frame_count).set("event_seq", last_seq)
            .set("canvas", Json(Json::Object{{"width", width}, {"height", height}, {"pixel_width", pixel_w}, {"pixel_height", pixel_h}}));
        shot->answer(std::move(out));
    }
    control_shots.clear();
}

} // namespace client
