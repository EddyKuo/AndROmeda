// ClientApp: construction, init() (the set-up part of the old run()), frame(), finish().
// Moved out of main.cpp run() (refactor stages A and D).
#include "app/client_app.hpp"
#include "app/client_game_api.hpp"
#include "app/hd_pack.hpp"
#include "render/map_city.hpp" // --screenshot-city
#include "ui/window_chrome.hpp" // glow-styles

#include <algorithm>
#include <cmath>
#include <ctime>
#include <iostream>
#include <sstream>

namespace client {

ClientApp::ClientApp(const ClientStartup& startup)
    : options(startup.options), files(startup.files), window(startup.window), login_options(startup.login_options),
      db(startup.db), login_account(startup.login_account), save_id(startup.save_id), lengths(startup.lengths),
      ticket(startup.ticket), map_name(startup.map_name), doll(startup.doll), text(startup.text),
      hud_text(startup.hud_text), char_select_resume(startup.char_select_resume) {}

int ClientApp::run() {
    init();
    while (running) frame();
    finish();
    return result;
}

void ClientApp::init() {
    if (!options.appearance.empty()) world.cells.load(table_file(options, "server_cells.tsv"));
    enter(world, files, map_name);
    centre = ro::GridPoint{world.map->altitude.width() / 2, world.map->altitude.height() / 2};
    hero.place(nearest_walkable(world.map->altitude, options.start.value_or(centre)));
    // --gr2-preview (318-gr2.md): offline stand-ins in a row three cells south of
    // the hero, four cells apart, facing --gr2-preview-dir.
    if (!ticket) {
        const auto count = int(options.gr2_preview.size());
        for (int i = 0; i < count; ++i) {
            Character unit;
            const int x = std::max(0, int(hero.cell.x) + 4 * i - 2 * (count - 1));
            unit.place(nearest_walkable(world.map->altitude, ro::GridPoint{std::uint32_t(x), hero.cell.y >= 3 ? hero.cell.y - 3 : 0}));
            unit.direction = options.gr2_preview_dir;
            gr2_preview_units.emplace_back(std::move(unit), options.gr2_preview[std::size_t(i)]);
        }
    }
    if (options.walk_to && !options.online) {
        hero.path = world.map->altitude.find_path(hero.cell, *options.walk_to);
        hero.step = 0;
    }
    if (ticket) {
        if (ticket->character.speed) hero.speed = ticket->character.speed;
        online.emplace(options, lengths, *ticket);
        if (db) online->db = &*db;
    }
    if (ticket && options.reconnect) {
        auto account = login_account.value_or(options.account);
        account.ask_pincode = {}; // as before the login screen: no prompt while playing
        account.character = ticket->character.name;
        if (!ticket->pincode.empty()) account.pincode = ticket->pincode;
        reconnect.emplace(std::move(account), lengths, options.trace);
    }
    inventory.visible = (options.inventory || options.equip_test || options.drop_test || options.hotkey_test ||
                         options.storage_test || options.cart_test || options.trade_test > 0) &&
                        online && text;
    party_window.place.visible = online && text && options.party_test >= 0;
    guild_window.place.visible = online && text && options.guild_test >= 0;
    friend_window.place.visible = online && text && options.friend_test >= 0;
    func_effects.body().trace = options.trace;
    track_effects.read_file = [&](const std::string& path) -> std::optional<std::string> {
        const auto bytes = files.read(path);
        if (!bytes) return std::nullopt;
        return std::string(reinterpret_cast<const char*>(bytes->data()), bytes->size());
    };
    if (options.trace) std::cerr << "audio " << (audio.open() ? "device open" : "no device") << '\n';
    if (!options.no_bgm) bgm = make_bgm(options.bgm_dir, files, audio.device(), options.trace);
    // ui-polish: the BasicInfo menu sits under this box (game_windows).
    game_windows.basic_info_box = {int(basic_info.x), int(basic_info.y), basic_info.width(), basic_info.height()};
    game_windows.settings.bgm = !options.no_bgm;
    game_windows.settings.aura = options.aura;
    game_windows.settings.fog = options.fog;
    game_windows.settings.shadows = options.shadows;
    game_windows.settings.map_effects = options.map_effects;
    game_windows.settings.weather = options.weather; // weather-switch
    if (options.homun_ai >= 0) game_windows.settings.homun_ai = options.homun_ai; // homun_ai.hpp
    game_windows.settings.ui_scale = ui_scale::setting(); // dpi-scale: --ui-scale or the early read
    game_windows.settings.window_opacity = ui::window_opacity(); // window-alpha: --window-opacity or the early read
    game_windows.settings.window_glow = window_chrome::glow_on(); // glow-styles: the flags or the early read
    game_windows.settings.glow_style = int(window_chrome::glow_style());
    game_windows.settings.hd_textures = hd_pack::enabled(); // hd_pack.hpp: --hd-pack or the early read
    if (options.render_scale) game_windows.settings.render_scale = *options.render_scale; // hd-render
    supersample.set_timing(options.gpu_timing);
    if (!options.no_prefs) {
        if (!options.prefs_file.empty()) {
            prefs = Preferences(std::filesystem::path(reinterpret_cast<const char8_t*>(options.prefs_file.c_str())));
        } else if (const auto file = Preferences::default_file()) {
            prefs = Preferences(*file);
        }
        const bool found = prefs.load();
        std::cerr << "preferences: " << utf8(prefs.file()) << (found ? "" : " (not there yet)") << '\n';
        load_settings(prefs, game_windows.settings, options.given);
        graphics_option::load(prefs, game_windows.graphics.options); // entity-fx
        game_windows.bindings.load(prefs);
        chat.tabs.load(prefs); // chat_tabs.hpp
        // hotkeys: macros, chat box height (ChatBox.js _preferences.height), BasicInfo size.
        game_windows.macro_window.load(prefs);
        chat.set_height_index(prefs.get_int("ChatBox.height", hotkeys::chat_height_default));
        basic_info.small = prefs.get_bool("BasicInfoV5.reduce", false);
        game_windows.basic_info_box = {int(basic_info.x), int(basic_info.y), basic_info.width(), basic_info.height()};
        prefs_version = game_windows.settings.version;
        if (!options.given.contains("--distance")) {
            camera.distance = std::clamp(float(prefs.get_double("Camera.distance", camera.distance)), 100.f, 1500.f);
        }
    }
    // hd2d: --graphics "vignette on;fov 24" (client_options.hpp), over the preferences.
    for (const auto& line : options.sky) {
        std::string reply;
        weather_extra.city_sky.command("/sky " + line, game_windows.graphics.options.city_sky, reply);
        std::cerr << reply << '\n';
    }
    for (const auto& line : options.graphics) {
        std::string reply;
        if (!graphics_option::apply_command("/graphics " + line, game_windows.graphics.options, reply)) {
            std::cerr << "--graphics: not understood: " << line << '\n';
        }
    }
    if (options.gpu_timing) gpu_timer.enable();
    if (!options.frame_log.empty() && !frame_log.open(options.frame_log)) std::cerr << "--frame-log: cannot write " << options.frame_log << '\n';
    // --on-disconnect login (reconnect.hpp): the login screens again.
    if (reconnect && options.disconnect_to_login) {
        reconnect->use_login_screen([&](const std::string& reason) -> std::optional<ro::net::Ticket> {
            bgm.reset(); // the screen plays 01.mp3; the map music comes back with the settings below
            auto screen = login_options;
            // review client#22: a run started from Escape "char select" has the
            // old login answer here; the screens must log in, not reuse it.
            screen.resume.reset();
            screen.auto_login = false;
            screen.auto_select = false;
            screen.script = options.disconnect_script;
            screen.initial_message = "與伺服器的連線中斷。\n" + reason;
            screen.control = control_server.get(); // G: the login screens answer the socket meanwhile
            auto account = login_account.value_or(options.account);
            screen.saved_user = account.user; // ui-polish: shown when the save box is on
            const ro::net::Log log = [](const std::string& line) { std::cerr << line << '\n'; };
            auto result = login_on_screen(window, account, lengths, options.trace ? log : ro::net::Log{}, screen);
            ++game_windows.settings.version;
            if (result) login_account = account;
            const bool own = !(login_options.plugins && login_options.plugins->plugin_account); // agent
            if (result && own && prefs.enabled()) ui_polish::store_login(prefs, {save_id, account.user}); // ui-polish
            return result;
        });
    }
    if (!options.appearance.empty()) {
        game_windows.load_quest_db(table_file(options, "quest_db.tsv"));
        if (options.trace) std::cerr << "quest_db.tsv: " << game_windows.quest_db.size() << " quests\n";
        // world_info: world map, navigation and achievement tables (tools/datagen/build_world_info.py).
        game_windows.world_info.load(table_file(options, "world_info.tsv"));
        const auto drop_rows = game_windows.world_info.drops.load(table_file(options, "mob_drops.tsv")); // build_mob_drops.py
        if (options.trace) std::cerr << "mob_drops.tsv: " << drop_rows << " rows\n";
        if (options.trace) std::cerr << "world_info.tsv: " << game_windows.world_info.db.achievements.size() << " achievements" << std::endl;
        // minimap-markers: every NPC and warp the server loads (tools/datagen/build_map_npcs.py).
        map_npcs.load(table_file(options, "map_npcs.tsv"));
        if (options.trace) std::cerr << "map_npcs.tsv: " << map_npcs.size() << " rows" << std::endl;
        // partials: item descriptions, map names, airship tables (tools/datagen/build_ui_partials.py).
        game_windows.partials.load(table_file(options, "ui_partials.tsv"));
    }
    // gps-regions: the planner reads the area of the hero's cell from the
    // loaded map (windows/navigation.hpp gat_of) and that of the goal from
    // the game files: prt_in has many rooms, each with its own door.
    game_windows.world_info.navi.gat_of = [this](const std::string& map) -> const ro::GatMap* {
        return world.map && normalize_map(world.name) == map ? &world.map->altitude : goal_gats.find(files, map, world.cells);
    };
    game_windows.world_info.navi.warps_of = [this](const std::string& map) {
        std::vector<Navigator::Warp> out;
        if (const auto* known = map_npcs.map(map)) {
            for (const auto& w : known->warps) out.push_back({int(w.x), int(w.y), w.rx, w.ry});
        }
        return out;
    };
    game_windows.set_test_script(options.ui_test);
    storage_window.title = "倉庫";
    storage_window.hint = "Esc 關閉";
    storage_window.x = 330;
    storage_window.y = 140;
    cart_window.title = "手推車";
    cart_window.hint = "Alt+W";
    cart_window.x = 330;
    cart_window.y = 420;
    cart_window.visible = false;
    load_online_messages();
    skill_window.place.visible = options.skills && online && text;
    status_window.place.visible = options.status && online && text;
    for (const auto& [name, place] : game_windows.placements()) window_slots.push_back({name, &place->x, &place->y});
    for (const auto& w : game_windows.shown_windows()) shown_windows.push_back(w);
    game_windows.play_sound = [&](const std::string& name) {
        pending_sounds.push_back({name, double(SDL_GetTicks()), float(hero.x), float(hero.z)});
    };
    if (prefs.enabled()) {
        int screen_w = 0, screen_h = 0;
        SDL_GetWindowSizeInPixels(window, &screen_w, &screen_h);
        screen_w = ui_scale::logical(screen_w, ui_scale::current()); // dpi-scale
        screen_h = ui_scale::logical(screen_h, ui_scale::current());
        const auto restored = restore_windows(prefs, window_slots, screen_w, screen_h);
        if (restored.contains("Inventory")) windows_placed = true; // keep it off the top-right default
        if (!restored.empty()) std::cerr << "preferences: " << restored.size() << " window position(s)\n";
        if (online && text) ui_polish::restore_shown(prefs, shown_windows); // ui-polish
        hotbar.set_size(prefs.get_int("ShortCut.size", hotbar.size()));
        if (const int hx = prefs.get_int("ShortCut.x", -1), hy = prefs.get_int("ShortCut.y", -1); hx >= 0 && hy >= 0) {
            hotbar.x = float(hx), hotbar.y = float(hy), hotbar.placed = true;
        }
        inventory.set_tab(InventoryWindow::Tab(std::clamp(prefs.get_int("Inventory.tab", 0), 0, 2)));
        game_windows.basic_menu.open = prefs.get_bool("BasicInfoV5.buttons", true);
    }
    if (options.hover_at) mouse_x = float(options.hover_at->x), mouse_y = float(options.hover_at->y);
    if (options.hover_at) cursor_rt.inside = true; // cursor
    walk_test.set_script(options.walk_test);
    camera_follow.set_smooth(options.smooth_camera);
    if (!options.walk_trace.empty() && !mouse_walk::trace().open(options.walk_trace)) {
        std::cerr << "walk trace: cannot write " << options.walk_trace << '\n';
    }
    // partials: the cash shop / roulette buttons take no clicks under these windows.
    game_windows.covered_by_main = [&](float mx, float my) {
        return inventory.pick(mx, my).part != InventoryWindow::Pick::Part::none || equip_window.contains(mx, my) ||
               status_window.contains(mx, my) || skill_window.pick(mx, my).part != SkillWindow::Pick::Part::none ||
               npc_window.pick(mx, my).part != NpcWindow::Pick::Part::none || trade_window.contains(mx, my);
    };
    init_window_stack(); // ui-finish: one z-order for every window group
    init_control(); // control: --control / --event-log
    if (online && login_options.plugins) game_api = std::make_shared<GameApi>(*this, *login_options.plugins); // agent
    last = SDL_GetTicksNS();
}

void ClientApp::load_online_messages() {
    if (!online) return;
    if (const auto csv = files.read("data/msgstringtable.csv")) {
        online->messages = read_message_table(std::string_view(reinterpret_cast<const char*>(csv->data()), csv->size()));
        online->extras.messages = &online->messages; // coverage
        online->social.messages = &online->messages; // social
        online->family.messages = &online->messages; // fx-family
        online->memorial.messages = &online->messages; // memorial
        online->bg_queue.messages = &online->messages; // bg_queue
    }
}

void ClientApp::frame() {
    frame_log.begin();
    note_amount_item(); // review cr-1205 P1: before this frame's packets
    update_session();
    // review client#21: the reconnect's map did not load (the world may have
    // no renderer); end the loop here so finish() and run()'s clean-up run.
    if (session_failed) return;
    update_online();
    begin_frame();
    frame_log.plugins_begin();
    if (game_api) game_api->pump(), game_api->before_input(); // agent
    frame_log.plugins_end();
    run_control(); // control: queued requests as SDL events, before this frame's events
    handle_events();
    frame_log.plugins_begin();
    if (game_api) game_api->after_input(); // agent: the player's own acts end a plugin's in this frame
    frame_log.plugins_end();
    send_window_commands(); // after this frame's clicks, before anything is drawn
    advance();
    drawn = picture_due();
    if (drawn) draw_frame();
    else skipped_ms += anim_ms, title_timer += ms; // for the next picture
    update_companions();
    run_test_step();
    run_skill_sweep(false); // skill-sweep: commands, casts, the screenshot of this frame
    present();
}

// frame_pace.hpp: a window that nobody sees is drawn less often than the game goes on.
bool ClientApp::picture_due() {
    using frame_pace::View;
    const auto& g = game_windows.graphics.options;
    // Runs that count their frames or measure them.
    bool counted = !options.screenshot.empty() || !options.effect_test.empty() || !options.effect_sweep.empty() ||
                   !options.skill_sweep.empty() || !options.ui_test.empty() || options.gpu_timing || options.post_bench > 0;
    const auto view = counted ? View::played : window_view.look(window);
    rates = frame_pace::rates(view, g.fps_limit, g.background_fps);
    if (!rates.passes && !counted && (!swap_waits || sync_watch.broken())) {
        // The swap does not wait for the screen, so present() does.
        rates.passes = rates.pictures = std::max(int(std::ceil(window_view.refresh())), 60);
    }
    if (options.trace && view != seen_as) {
        std::cerr << "window: " << (view == View::played ? "played" : view == View::beside ? "beside others" : "hidden")
                  << ", " << rates.passes << " passes and " << rates.pictures << " pictures a second (0: the screen's)\n";
    }
    seen_as = view;
    if (rates.pictures == rates.passes) return true;
    const bool asked = screenshot_pending || !control_shots.empty(); // somebody waits for this very picture
    return picture_beat.due(SDL_GetTicksNS(), rates.pictures) || asked;
}

void ClientApp::draw_frame() {
    render_map();
    collect_billboards();
    collect_carts();
    render_units();
    render_water();
    run_skill_sweep(true); // skill-sweep: this frame's effect events, before render_effects takes them
    render_effects();
    render_weather();
    render_labels();
    render_windows();
    render_hud();
    update_title();
    render_fps();
    render_cursor();
}

bool ClientApp::unit_casting(std::uint32_t unit) const {
    if (online) return online->casts.contains(unit);
    return false;
}

void ClientApp::finish() {
    stop_control(); // control: wake waiters, close the socket
    save_prefs(); // window positions and the camera distance (preferences.hpp)
    // Stop the music as soon as the loop ends (window closed, Escape,
    // --screenshot-frame), before the rest of the scene is torn down.
    bgm.reset();
    if (online) {
        std::cerr << "Left " << world.name << " at (" << hero.cell.x << ", " << hero.cell.y << ") with "
                  << online->actors().size() << " units in sight; " << online->status() << '\n';
    }
}

void ClientApp::run_test_step() {
    // --ui-test steps (game_windows.cpp).
    if (const auto step = game_windows.next_test_step(double(SDL_GetTicks()))) {
        using Kind = GameWindows::TestStep::Kind;
        if (step->kind == Kind::target && online) {
            // The nearest monster's on-screen box, or a cell's centre.
            std::optional<std::array<float, 2>> at;
            if (step->text.starts_with("player") || step->text == "pet" || step->text == "homun" || step->text == "merc") {
                // social: rtarget player [NAME] / pet; companion-menu: rtarget homun / merc
                const Hit* found = step->text == "pet" && own_pet_hit ? &*own_pet_hit : nullptr;
                if (step->text == "homun" && own_companion_hit[0]) found = &*own_companion_hit[0];
                if (step->text == "merc" && own_companion_hit[1]) found = &*own_companion_hit[1];
                const std::string wanted = step->text.size() > 7 ? step->text.substr(7) : std::string{};
                for (const auto& hit : hits) {
                    if (!step->text.starts_with("player") || !hit.player || hit.id == online->self()) continue;
                    const auto info = online->name_info.find(hit.id);
                    if (wanted.empty() || (info != online->name_info.end() && info->second.name == wanted)) found = &hit;
                }
                if (found) at = std::array<float, 2>{(found->left + found->right) / 2, (found->top + found->bottom) / 2};
            } else if (step->text.starts_with("party")) { // social: rtarget party ROW
                const int row = step->offset[0];
                if (party_window.place.visible) {
                    at = std::array<float, 2>{party_window.place.x + 60,
                                              party_window.place.y + float(ui::title_h + 6 + row * 40 + 20)};
                }
            } else if (step->text == "npc" || step->text == "item") { // cursor: the nearest NPC / item
                int nearest = 1 << 30;
                for (const auto& hit : hits) {
                    if (step->text == "npc" ? !hit.npc : !hit.item) continue;
                    const auto& c = (hit.item ? online->items().at(hit.id).spot : online->actors().at(hit.id).motion).cell;
                    const int d = std::max(std::abs(int(c.x) - int(hero.cell.x)), std::abs(int(c.y) - int(hero.cell.y)));
                    if (d < nearest) nearest = d, at = std::array<float, 2>{(hit.left + hit.right) / 2, (hit.top + hit.bottom) / 2};
                }
            } else if (step->text == "monster") {
                int nearest = 1 << 30;
                for (const auto& hit : hits) {
                    const auto found = online->actors().find(hit.id);
                    if (found == online->actors().end() || found->second.info.kind != 5) continue; // 5: monster
                    const auto c = found->second.motion.cell;
                    const int d = std::max(std::abs(int(c.x) - int(hero.cell.x)), std::abs(int(c.y) - int(hero.cell.y)));
                    if (d < nearest) nearest = d, at = std::array<float, 2>{(hit.left + hit.right) / 2, (hit.top + hit.bottom) / 2};
                }
            } else {
                const ro::GridPoint cell{hero.cell.x + step->offset[0], hero.cell.y + step->offset[1]};
                const float wx = (float(cell.x) + 0.5f) * float(cell_size), wz = (float(cell.y) + 0.5f) * float(cell_size);
                const float wy = world.map->altitude.height_at(wx, wz).value_or(0);
                if (const auto screen = to_screen(transform(camera.view, {wx, wy, wz, 1}), width, height)) at = *screen;
            }
            if (!at) std::cerr << "ui-test: no target for " << step->text << '\n';
            if (at) {
                test_alt_click = step->alt;
                if (step->hover) { // cursor: only the mouse moves
                    SDL_Event move{};
                    move.type = SDL_EVENT_MOUSE_MOTION;
                    move.motion.x = (*at)[0];
                    move.motion.y = (*at)[1];
                    SDL_PushEvent(&move);
                    std::cerr << "ui-test: hover " << step->text << " at " << (*at)[0] << "," << (*at)[1] << '\n';
                } else if (step->right) {
                    SDL_Event click{};
                    click.type = SDL_EVENT_MOUSE_BUTTON_DOWN;
                    click.button.button = SDL_BUTTON_RIGHT;
                    click.button.down = true;
                    click.button.clicks = 1;
                    click.button.x = (*at)[0];
                    click.button.y = (*at)[1];
                    SDL_PushEvent(&click);
                    click.type = SDL_EVENT_MOUSE_BUTTON_UP;
                    click.button.down = false;
                    SDL_PushEvent(&click);
                } else {
                    push_click(*at, 1), push_release(*at);
                }
            }
        }
        if (step->kind == Kind::cast && online) { // skill-flow: cast ID self|monster|cell DX DY
            const auto id = std::uint16_t(step->item);
            if (step->text == "cell") {
                online->use_skill_ground(id, {std::uint16_t(int(hero.cell.x) + step->offset[0]),
                                              std::uint16_t(int(hero.cell.y) + step->offset[1])},
                                          hero, world);
            } else {
                std::uint32_t target = online->self();
                if (step->text == "monster") {
                    target = 0;
                    int nearest = 1 << 30;
                    for (const auto& [unit, actor] : online->actors()) {
                        if (actor.info.kind != 5) continue; // 5: monster
                        const auto c = actor.motion.cell;
                        const int d = std::max(std::abs(int(c.x) - int(hero.cell.x)), std::abs(int(c.y) - int(hero.cell.y)));
                        if (d < nearest) nearest = d, target = unit;
                    }
                }
                if (target) online->use_skill(id, target, hero, world);
                else std::cerr << "ui-test: no monster for cast " << id << '\n';
            }
            std::cerr << "ui-test: cast " << id << ' ' << step->text << '\n';
        }
        if (step->kind == Kind::cursor) cursor_rt.state.set_type(int(step->item), double(SDL_GetTicks())); // cursor
        if (step->kind == Kind::say) send_typed(step->text);
        if (step->kind == Kind::click && step->clicks == 0) { // skill-flow: "move X Y"
            SDL_Event move{};
            move.type = SDL_EVENT_MOUSE_MOTION;
            move.motion.x = step->at[0];
            move.motion.y = step->at[1];
            SDL_PushEvent(&move);
        } else if (step->kind == Kind::click) {
            push_click(step->at, step->clicks), push_release(step->at);
        }
        if (step->kind == Kind::use && online) {
            for (const auto& [index, item] : online->inventory()) {
                if (item.item_id == step->item) {
                    if (item.type != ro::protocol::it_card && Online::can_wear(item) && !item.wear_state) online->equip(index); // entity-fx: wear equipment
                    else online->use_item(index);
                    break;
                }
            }
        }
        if (step->kind == Kind::shot && !save_screenshot(step->text, pixel_w, pixel_h)) {
            std::cerr << "screenshot failed: " << SDL_GetError() << '\n';
        }
        if (step->kind == Kind::shot) std::cerr << "ui-test shot " << step->text << '\n';
        if (step->kind == Kind::quit) running = false;
    }
}

void ClientApp::present() {
    if (drawn) show_picture();
    // entity-fx: GraphicsOption FPS limit (Renderer.frameLimit), without vsync; and frame_pace.hpp.
    if (const auto wait = pass_beat.wait(SDL_GetTicksNS(), rates.passes)) {
        // The precise wait keeps a processor busy at its end: only for a window that is looked at.
        if (seen_as == frame_pace::View::played) SDL_DelayPrecise(wait);
        else SDL_DelayNS(wait);
    }
    (void)pass_beat.due(SDL_GetTicksNS(), rates.passes);
}

void ClientApp::show_picture() {
    const bool shot_due =
        options.effect_shot_ms >= 0
            ? effect_test_started >= 0 && double(SDL_GetTicks()) >= effect_test_started + options.effect_shot_ms
            : (options.screenshot_city > 0 && MapCity::frames_drawn() >= options.screenshot_city) ||
                  frame_count == (options.screenshot_frame > 0  ? options.screenshot_frame
                                  : options.screenshot_city > 0 ? 6000
                                  : options.online              ? 300
                                                                : 60);
    if (!options.screenshot.empty() && shot_due) {
        if (!save_screenshot(options.screenshot, pixel_w, pixel_h)) {
            std::cerr << "screenshot failed: " << SDL_GetError() << '\n';
            result = 1;
        }
        running = false;
    }
    // skill-fx --effect-sweep: read the frame just drawn when it is due.
    if (effect_sweep.active()) {
        const double now = double(SDL_GetTicks());
        if (effect_sweep.wants_pixels(now) && pixel_w > 0 && pixel_h > 0) {
            std::vector<std::uint8_t> pixels(std::size_t(pixel_w) * pixel_h * 4);
            glPixelStorei(GL_PACK_ALIGNMENT, 1);
            glReadPixels(0, 0, pixel_w, pixel_h, GL_RGBA, GL_UNSIGNED_BYTE, pixels.data());
            effect_sweep.give_pixels(now, std::move(pixels), pixel_w, pixel_h);
        }
        if (effect_sweep.finished()) running = false;
    }
    if (screenshot_pending) take_screenshot(); // hotkeys: Alt+P
    control_screenshots(); // control: the frame just drawn
    if (frame_log.on()) {
        const auto monsters = online ? std::ranges::count_if(online->actors(), [](const auto& unit) { return unit.second.info.kind == 5; }) : 0;
        frame_log.end(std::size_t(monsters), game_api ? game_api->host().snapshot_cost() : game_api::SnapshotCost{});
    }
    log_resources();
    SDL_GL_SwapWindow(window);
    if (swap_waits && !rates.passes) sync_watch.swapped(SDL_GetTicksNS(), window_view.refresh());
}

const ro::TextureImage* ClientApp::icon_of(std::uint32_t item_id) {
    auto found = icons.find(item_id);
    if (found == icons.end()) {
        ro::TextureImage image;
        const auto info = db ? db->item_appearance(item_id) : std::nullopt;
        if (info && !info->resource_name.empty()) {
            const auto path = "data/texture/\uc720\uc800\uc778\ud130\ud398\uc774\uc2a4/item/" + info->resource_name + ".bmp";
            if (const auto bytes = files.read(path)) {
                try {
                    image = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
                } catch (const std::exception& error) {
                    std::cerr << "icon " << item_id << ": " << error.what() << '\n';
                }
            }
        }
        found = icons.emplace(item_id, std::move(image)).first;
    }
    return found->second.width ? &found->second : nullptr;
}

const ro::TextureImage* ClientApp::skill_icon(const std::string& aegis) {
    if (aegis.empty()) return nullptr;
    auto found = skill_icons.find(aegis);
    if (found == skill_icons.end()) {
        ro::TextureImage image;
        const auto path = "data/texture/\uc720\uc800\uc778\ud130\ud398\uc774\uc2a4/item/" + aegis + ".bmp";
        if (const auto bytes = files.read(path)) {
            try {
                image = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
            } catch (const std::exception& error) {
                std::cerr << "skill icon " << aegis << ": " << error.what() << '\n';
            }
        }
        found = skill_icons.emplace(aegis, std::move(image)).first;
    }
    return found->second.width ? &found->second : nullptr;
}

void ClientApp::save_prefs() {
    if (!prefs.enabled()) return;
    store_settings(prefs, game_windows.settings, options.given);
    graphics_option::store(prefs, game_windows.graphics.options); // entity-fx
    game_windows.bindings.store(prefs);
    chat.tabs.store(prefs);
    game_windows.macro_window.store(prefs); // hotkeys
    prefs.set("ChatBox.height", std::to_string(chat.height_index()));
    prefs.set("BasicInfoV5.reduce", basic_info.small ? "true" : "false");
    store_windows(prefs, window_slots);
    ui_polish::store_shown(prefs, shown_windows); // ui-polish
    prefs.set("ShortCut.size", std::to_string(hotbar.size()));
    prefs.set("ShortCut.x", std::to_string(hotbar.placed ? int(hotbar.x) : -1));
    prefs.set("ShortCut.y", std::to_string(hotbar.placed ? int(hotbar.y) : -1));
    prefs.set("Inventory.tab", std::to_string(int(inventory.tab())));
    prefs.set("BasicInfoV5.buttons", game_windows.basic_menu.open ? "true" : "false");
    if (!options.given.contains("--distance")) {
        float distance = camera.distance;
        prefs.set("Camera.distance", std::to_string(int(std::lround(distance))));
    }
    prefs_version = game_windows.settings.version;
    if (prefs.save()) std::cerr << "preferences: saved\n";
}

} // namespace client
