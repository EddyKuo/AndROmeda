// Command-line options of ro_client (moved out of main.cpp: refactor stage A).
#include "app/client_options.hpp"

#include "app/hd_pack.hpp"

#include "render/supersample_plan.hpp"
#include "ro/data_files.hpp"
#include "ui/ui_scale.hpp"
#include "ui/window_chrome.hpp"

#include <SDL3/SDL.h>

#include <algorithm>
#include <cctype>
#include <cmath>
#include <filesystem>
#include <iostream>
#include <sstream>
#include <stdexcept>

namespace client {

void usage() {
    std::cerr << "usage: ro_client [--map NAME] [--appearance appearance_db.json]\n"
                 "                 [--doll job,hair,hat_top,hat_mid,hat_bottom,weapon,shield,robe[,female]]\n"
                 "                 [--cell X,Y] [--walk-to X,Y] [--yaw DEG] [--pitch DEG] [--distance UNITS]\n"
                 "                 [--screenshot FILE.bmp] [ARCHIVE_OR_DIRECTORY...]\n"
                 "                 [--online [--host 127.0.0.1] [--port 6900] [--user tester] [--password tester]\n"
                 "                  [--char NAME] [--packet-lengths FILE] [--trace] [--web-server HOST:PORT]]\n"
                 "                  [--pincode NNNN] [--new-pincode NNNN] [--no-reconnect] [--disconnect-test SECONDS]\n"
                 "                  [--on-disconnect reconnect|login] [--on-disconnect-script STEPS]\n"
                 "                  [--prefs FILE] [--no-prefs] [--ui-scale auto|1.25|150]\n"
                 "                  [--window-opacity 10..100] [--no-window-glow] [--window-glow 0..7]\n"
                 "                  [--render-scale 1|1.5|2|3] [--render-scale-msaa 0|2|4|8] [--gpu-timing]\n"
                 "                 [--no-hud] [--pincode-console] [--pincode-ui-test SEED[:STATE[:DIGITS]]]\n"
                 "                  [--char-select] [--login-script STEPS] [--resume-script STEPS] [--server-list-test]\n"
                 "                  [--mount-check OUT.tsv] [--gr2-preview JOB[,JOB...] [--gr2-preview-dir 0..7]]\n"
                 "                  [--mute] [--bgm-dir DIR] [--no-bgm] [--no-models]\n"
                 "                 [--font FILE.ttf|.ttc] [--no-labels] [--auto-attack] [--screenshot-frame N]\n"
                 "                 [--screenshot-city N]\n"
                 "                 [--sit-test SECONDS] [--auto-pickup] [--inventory] [--use-test ITEM_ID]\n"
                 "                 [--status] [--stat-test 13..18|219..224] [--skills] [--skill-up-test SKILL_ID]\n"
                 "                 [--skill-use-test SKILL_ID] [--chat-test TEXT] [--whisper-test NAME:TEXT]\n"
                 "                 [--npc-test NAME[:1,2,...]] [--equip-test ITEM_ID] [--drop-test ITEM_ID]\n"
                 "                 [--respawn-test] [--hotkey-test ITEM_ID]\n"
                 "                 [--shop-test buy|sell:ITEM_ID:AMOUNT] [--storage-test ITEM_ID]\n"
                 "                 [--map-time MS] [--chrome-time SECONDS] [--no-fog] [--no-shadows] [--occluder-fade off|dither|alpha]\n"
                 "                 [--effect-test ID [--effect-shot-ms MS] [--effect-cast-ms MS]] [--aura 0|1|2]\n"
                 "                 [--effect-test ID [--effect-cell X,Y]] [--no-map-effects] [--no-weather] [--homun-ai 0|1|2]\n"
                 "                 [--effect-sweep LIST [--effect-sweep-dir DIR] [--effect-sweep-ms 100,300,600,1000]\n"
                 "                  [--effect-sweep-settle-ms 4000]]\n"
                 "                 [--blur-test 1|3|4|5] [--status-test EFST[,EFST...]] [--lock-on-test]\n"
                 "                 [--skill-ground-test ID:DX,DY[|ID:DX,DY...]]\n"
                 "                 [--ui-test \"say /quest;wait 2000;shot q.bmp;quit\"]\n"
                 "                 [--skill-sweep PLAN.tsv [--sweep-out DIR] [--sweep-jobs 4,8] [--sweep-spot MAP,X,Y]\n"
                 "                  [--sweep-mob ID] [--sweep-mob-at DX,DY] [--sweep-ally NAME] [--sweep-skills 41,50]\n"
                 "                  [--sweep-limit N] [--sweep-stay 1]] [--sweep-partner MAP,X,Y (a sweep's idle ally)]\n"
                 "                 [--control FILE] [--control-mode observe|input] [--event-log FILE]\n"
                 "                 [--walk-trace FILE] [--walk-test \"down X,Y;wait MS;move X,Y;up;click X,Y;quit\"]\n"
                 "                 [--no-smooth-camera] [--no-msaa] [--graphics \"vignette on;fov 24\"] [--gpu-timing] [--post-bench N] [--frame-log FILE] [--resource-log FILE]\n"
                 "                 [--hd-pack on|off] [--hd-pack-dir DIR] [--city-dir DIR] [--sky \"18:30;rain\"]\n"
                 "                 [--no-plugins | [--plugin-dir DIR] [--plugin ID]... [--plugin-attach FILE]\n"
                 "                  [--plugin-allow-active ID]... [--control-may-grant] [--instance NAME]]\n"
                 "Sources are mounted in increasing priority. Without sources, assets/twro/*.grf and\n"
                 "data/tables/appearance_db.json (or build/appearance_db.json) are looked up beside the\n"
                 "program, in its parent folders and in the working directory. ro_client.ini beside the\n"
                 "program may name other places: grf = DIR, hd = DIR, city = DIR or FILE.\n"
                 "HD texture packs (*.grf in assets/hd, or --hd-pack-dir) are read before every other\n"
                 "source for map and model textures when switched on (--hd-pack on, or the settings\n"
                 "window, which switches the shown map at once); they are off by default.\n"
                 "Remade 3D cities (<map>.glb in assets/city, or --city-dir) are drawn in place of the\n"
                 "map's own models; /city or the graphics window switches them.\n"
                 "--online logs in to rathena and enters the selected character's map instead of --map;\n"
                 "the packet length table (packet_lengths_20260219.txt beside the other tables)\n"
                 "is looked up the same way. Left click walks, right drag rotates, the wheel zooms,\n"
                 "Escape quits.\n";
}

std::vector<std::string> split(const std::string& text) {
    std::vector<std::string> parts;
    std::stringstream stream(text);
    for (std::string part; std::getline(stream, part, ',');) parts.push_back(part);
    return parts;
}

std::optional<ro::GridPoint> point(const std::string& text) {
    const auto parts = split(text);
    if (parts.size() != 2) return std::nullopt;
    return ro::GridPoint{std::uint32_t(std::stoul(parts[0])), std::uint32_t(std::stoul(parts[1]))};
}

namespace {

// review client#18 / full A9: values that would break the camera, the
// --shop-test steps or the emblem upload are refused here, with the reason.
std::uint32_t whole_number(const std::string& text, const std::string& what) {
    if (text.empty() || text.size() > 10 || !std::ranges::all_of(text, [](unsigned char c) { return std::isdigit(c); })) {
        throw std::invalid_argument(what);
    }
    const auto value = std::stoull(text);
    if (value > 0xffffffffull) throw std::invalid_argument(what);
    return std::uint32_t(value);
}

void check(Options& options) {
    // Pitch 90 looks straight down the camera's up vector (look_at in
    // world.hpp has no basis); distance 0 puts the eye on the target.
    if (!(options.pitch > -90 && options.pitch < 90)) throw std::invalid_argument("--pitch: more than -90 and less than 90");
    if (!(options.distance > 0) || !std::isfinite(options.distance)) throw std::invalid_argument("--distance: more than 0");
    if (!std::isfinite(options.yaw)) throw std::invalid_argument("--yaw: a number");
    if (!options.shop_test.empty()) {
        const auto& text = options.shop_test;
        const auto first = text.find(':'), second = text.rfind(':');
        const auto mode = text.substr(0, first);
        const char* format = "--shop-test: buy|sell:ITEM_ID:AMOUNT";
        if (first == std::string::npos || second == first || (mode != "buy" && mode != "sell")) {
            throw std::invalid_argument(format);
        }
        whole_number(text.substr(first + 1, second - first - 1), format);
        whole_number(text.substr(second + 1), format);
    }
    if (const auto& name = options.instance; !name.empty()) { // plugins: shown in lists, written to a file
        if (name.size() > 64 || std::ranges::any_of(name, [](unsigned char c) { return c < 0x20 || c == 0x7f; })) {
            throw std::invalid_argument("--instance: at most 64 bytes, no control characters");
        }
    }
    const auto colon = options.web_server.rfind(':');
    const char* web_format = "--web-server: HOST:PORT (PORT 1..65535)";
    if (colon == std::string::npos || colon == 0) throw std::invalid_argument(web_format);
    const auto port = whole_number(options.web_server.substr(colon + 1), web_format);
    if (port < 1 || port > 65535) throw std::invalid_argument(web_format);
    options.web_host = options.web_server.substr(0, colon);
    options.web_port = std::uint16_t(port);
}

} // namespace

std::optional<Options> parse(int argc, char** argv) {
    Options options;
    // Started with no arguments (double-clicked, or a shortcut without any):
    // a game client, so online from the login screen, as Ragexe and
    // roBrowserLegacy start. The offline map viewer and every test pass
    // arguments and keep the old default.
    if (argc <= 1) options.online = true;
    for (int i = 1; i < argc; ++i) {
        const std::string arg = argv[i];
        const auto value = [&]() -> std::string {
            if (i + 1 >= argc) throw std::invalid_argument("missing value for " + arg);
            return argv[++i];
        };
        if (arg.starts_with("--")) options.given.insert(arg);
        // hd-render: own statements, outside the else-if chain below (MSVC C1061
        // limits how deep that chain may nest).
        if (arg == "--render-scale") {
            options.render_scale = supersample::parse(value());
            if (!options.render_scale) throw std::invalid_argument("--render-scale: 1, 1.5, 2 or 3");
            continue;
        }
        if (arg == "--no-weather") { // weather-switch
            options.weather = false;
            continue;
        }
        if (arg == "--no-window-glow") { // glow-styles
            options.window_glow = false;
            continue;
        }
        if (arg == "--window-glow") {
            options.window_glow_style = std::stoi(value());
            if (*options.window_glow_style < 0 || *options.window_glow_style >= window_chrome::style_count) {
                throw std::invalid_argument("--window-glow: 0..7");
            }
            continue;
        }
        if (arg == "--render-scale-msaa") {
            options.render_scale_msaa = std::clamp(std::stoi(value()), 0, 16);
            continue;
        }
        if (arg == "--no-plugins") { // plugins
            options.no_plugins = true;
            continue;
        }
        if (arg == "--control-may-grant") {
            options.control_may_grant = true;
            continue;
        }
        if (arg == "--plugin-dir" || arg == "--plugin-attach" || arg == "--plugin-ipc-file" || arg == "--instance") {
            auto text = value();
            if (text.empty()) throw std::invalid_argument(arg + ": a value");
            (arg == "--plugin-dir" ? options.plugin_dir : arg == "--instance" ? options.instance : options.plugin_attach) = std::move(text);
            if (arg == "--plugin-ipc-file") options.plugin_ipc_folder = true;
            continue;
        }
        if (arg == "--plugin-policy") {
            options.plugin_policy = value();
            if (options.plugin_policy.empty()) throw std::invalid_argument(arg + ": a value");
            continue;
        }
        if (arg == "--plugin") {
            options.plugins.push_back(value());
            continue;
        }
        if (arg == "--plugin-allow-active") {
            options.plugin_allow_active.insert(value());
            continue;
        }
        if (arg == "--map") options.map = value();
        else if (arg == "--on-disconnect") options.disconnect_to_login = value() == "login";
        else if (arg == "--on-disconnect-script") options.disconnect_script = value();
        else if (arg == "--prefs") options.prefs_file = value();
        else if (arg == "--no-prefs") options.no_prefs = true;
        else if (arg == "--screenshot-dir") options.screenshot_dir = value(); // hotkeys: Alt+P
        else if (arg == "--ui-scale") { // dpi-scale
            options.ui_scale = ui_scale::parse(value());
            if (!options.ui_scale) throw std::invalid_argument("--ui-scale: auto, 0.5..4 or 50..400");
        }
        else if (arg == "--window-opacity") { // window-alpha
            options.window_opacity = std::stoi(value());
            if (*options.window_opacity < 10 || *options.window_opacity > 100) {
                throw std::invalid_argument("--window-opacity: 10..100");
            }
        }
        else if (arg == "--appearance") options.appearance = value();
        else if (arg == "--mount-check") options.mount_check = value();
        else if (arg == "--gr2-preview") { // 318-gr2.md
            std::stringstream list(value());
            for (std::string job; std::getline(list, job, ',');) options.gr2_preview.push_back(std::uint32_t(std::stoul(job)));
        } else if (arg == "--gr2-preview-dir") options.gr2_preview_dir = unsigned(std::stoul(value())) % 8;
        else if (arg == "--doll") {
            const auto parts = split(value());
            for (std::size_t j = 0; j < parts.size() && j < options.doll.size(); ++j) options.doll[j] = std::stoi(parts[j]);
            options.female = parts.size() > options.doll.size() && parts[options.doll.size()] == "female";
        } else if (arg == "--cell") options.start = point(value());
        else if (arg == "--walk-to") options.walk_to = point(value());
        else if (arg == "--hover-at") options.hover_at = point(value());
        else if (arg == "--yaw") options.yaw = std::stof(value());
        else if (arg == "--pitch") options.pitch = std::stof(value());
        else if (arg == "--distance") options.distance = std::stof(value());
        else if (arg == "--screenshot") options.screenshot = value();
        else if (arg == "--online") options.online = true;
        else if (arg == "--host") options.account.host = value();
        else if (arg == "--port") options.account.port = std::uint16_t(std::stoul(value()));
        else if (arg == "--user") options.account.user = value(), options.login_given = true;
        else if (arg == "--password") options.account.password = value(), options.login_given = true;
        else if (arg == "--char-select") options.char_select = true;
        else if (arg == "--login-script") options.login_script = value();
        else if (arg == "--resume-script") options.resume_script = value();
        else if (arg == "--server-list-test") options.server_list_test = true;
        else if (arg == "--char") options.account.character = value();
        else if (arg == "--packet-lengths") options.packet_lengths = value();
        else if (arg == "--web-server") options.web_server = value(); // social: emblem upload
        else if (arg == "--trace") options.trace = true;
        else if (arg == "--mute") options.mute = true;
        else if (arg == "--no-models") options.no_models = true;
        else if (arg == "--no-bgm") options.no_bgm = true;
        else if (arg == "--bgm-dir") options.bgm_dir = value();
        else if (arg == "--font") options.font = value();
        else if (arg == "--no-labels") options.labels = false;
        else if (arg == "--auto-attack") options.auto_attack = true;
        else if (arg == "--auto-pickup") options.auto_pickup = true;
        else if (arg == "--inventory") options.inventory = true;
        else if (arg == "--use-test") options.use_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--status") options.status = true;
        else if (arg == "--stat-test") options.stat_test = std::uint16_t(std::stoul(value()));
        else if (arg == "--skills") options.skills = true;
        else if (arg == "--chat-test") options.chat_test = value();
        else if (arg == "--party-test") options.party_test = std::stoi(value());
        else if (arg == "--family-test") options.family_test = std::stoi(value());
        else if (arg == "--trade-test") options.trade_test = std::stoi(value());
        else if (arg == "--room-test") options.room_test = true;
        else if (arg == "--friend-test") options.friend_test = std::stoi(value());
        else if (arg == "--guild-test") options.guild_test = std::stoi(value());
        else if (arg == "--room-pass-test") options.room_pass_test = value();
        else if (arg == "--whisper-test") options.whisper_test = value();
        else if (arg == "--npc-test") options.npc_test = value();
        else if (arg == "--npc-input") options.npc_input = value();
        else if (arg == "--equip-test") options.equip_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--drop-test") options.drop_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--respawn-test") options.respawn_test = true;
        else if (arg == "--hotkey-test") options.hotkey_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--skill-scroll-test") options.skill_scroll_test = true;
        else if (arg == "--skill-hotkey-test") options.skill_hotkey_test = std::uint16_t(std::stoul(value()));
        else if (arg == "--shop-test") options.shop_test = value();
        else if (arg == "--storage-test") options.storage_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--cart-test") options.cart_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--storage-cart-test") options.storage_cart_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--vend-test") options.vend_test = std::uint32_t(std::stoul(value()));
        else if (arg == "--vend-buy-test") options.vend_buy_test = std::stoi(value());
        else if (arg == "--buystore-test") {
            const auto text = value();
            const auto comma = text.find(',');
            options.buystore_test_item = std::uint32_t(std::stoul(text.substr(0, comma)));
            options.buystore_test = comma == std::string::npos ? 1 : std::uint32_t(std::stoul(text.substr(comma + 1)));
        }
        else if (arg == "--buystore-sell-test") options.buystore_sell_test = std::stoi(value());
        else if (arg == "--store-search-test") options.store_search_test = true;
        else if (arg == "--guild-skill-test") options.guild_skill_test = std::uint16_t(std::stoul(value()));
        else if (arg == "--effect-test") options.effect_test = value();
        else if (arg == "--aura") options.aura = std::stoi(value());
        else if (arg == "--ui-test") options.ui_test = value();
        else if (arg == "--skill-sweep") options.skill_sweep = value(); // skill-sweep
        else if (arg.starts_with("--sweep-")) options.sweep_args[arg.substr(8)] = value(); // skill-sweep
        else if (arg == "--effect-shot-ms") options.effect_shot_ms = std::stod(value());
        else if (arg == "--effect-cast-ms") options.effect_cast_ms = std::stod(value());
        else if (arg == "--effect-sweep") options.effect_sweep = value(); // skill-fx
        else if (arg == "--effect-sweep-dir") options.effect_sweep_dir = value();
        else if (arg == "--effect-sweep-settle-ms") options.effect_sweep_settle_ms = std::stod(value());
        else if (arg == "--effect-sweep-ms") {
            options.effect_sweep_ms.clear();
            for (const auto& part : split(value())) options.effect_sweep_ms.push_back(std::stod(part));
        }
        else if (arg == "--effect-cell") options.effect_cell = point(value());
        else if (arg == "--no-map-effects") options.map_effects = false;
        else if (arg == "--homun-ai") options.homun_ai = std::clamp(std::stoi(value()), 0, 2);
        else if (arg == "--blur-test") options.blur_test = std::stoi(value());
        else if (arg == "--lock-on-test") options.lock_on_test = true; // ui-finish
        else if (arg == "--skill-ground-test") options.skill_ground_test = value();
        else if (arg == "--status-test") {
            const auto text = value();
            for (std::size_t at = 0; at < text.size();) {
                const auto comma = std::min(text.find(',', at), text.size());
                options.status_test.insert(std::uint32_t(std::stoul(text.substr(at, comma - at))));
                at = comma + 1;
            }
        }
        else if (arg == "--skill-tree") options.skill_tree = true;
        else if (arg == "--skill-tab-test") options.skill_tab_test = std::stoi(value());
        else if (arg == "--skill-toggle-test") options.skill_toggle_test = true;
        else if (arg == "--skill-up-test") options.skill_up_test = std::uint16_t(std::stoul(value()));
        else if (arg == "--skill-use-test") options.skill_use_test = std::uint16_t(std::stoul(value()));
        else if (arg == "--sit-test") options.sit_test_s = std::stod(value());
        else if (arg == "--disconnect-test") options.disconnect_test_s = std::stod(value());
        else if (arg == "--no-reconnect") options.reconnect = false;
        else if (arg == "--no-hud") options.hud = false;
        else if (arg == "--control") options.control_file = value(); // control (docs/2-dev/21-client/215-mcp-checklist.md)
        else if (arg == "--control-mode") options.control_mode = value();
        else if (arg == "--event-log") options.event_log = value();
        else if (arg == "--walk-trace") options.walk_trace = value(); // mouse-walk
        else if (arg == "--walk-test") options.walk_test = value();   // mouse-walk
        else if (arg == "--no-smooth-camera") options.smooth_camera = false; // mouse-walk
        else if (arg == "--no-msaa") options.msaa = false; // hd_pack.hpp coverage_cutoff checks
        else if (arg == "--graphics" || arg == "--sky") { // hd2d; city_sky.hpp
            std::stringstream lines(value());
            for (std::string line; std::getline(lines, line, ';');) {
                if (!line.empty()) (arg == "--sky" ? options.sky : options.graphics).push_back(line);
            }
        } else if (arg == "--gpu-timing" || arg == "--post-bench" || arg == "--frame-log" || arg == "--resource-log") { // hd2d; frame_log.hpp
            if (arg == "--post-bench") options.post_bench = std::stoi(value()); // hd2d phase 2
            else if (arg == "--frame-log") options.frame_log = value();
            else if (arg == "--resource-log") options.resource_log = value();
            else options.gpu_timing = true;
        }
        else if (arg == "--pincode") options.account.pincode = value();
        else if (arg == "--new-pincode") options.account.new_pincode = value();
        else if (arg == "--pincode-ui-test") options.pincode_ui_test = value();
        else if (arg == "--pincode-console") options.pincode_console = true;
        else if (arg == "--screenshot-frame" || arg == "--screenshot-city") // one branch: MSVC's nesting limit
            (arg == "--screenshot-city" ? options.screenshot_city : options.screenshot_frame) = std::stoi(value());
        else if (arg == "--map-time") options.map_time_ms = std::stod(value());
        else if (arg == "--chrome-time") options.chrome_time_s = std::stod(value());
        else if (arg == "--no-fog") options.fog = false;
        else if (arg == "--no-shadows") options.shadows = false;
        else if (arg == "--occluder-fade") {
            const auto mode = value();
            options.occluder_fade = mode == "dither" ? OccluderFadeSetting::dither
                                    : mode == "alpha" ? OccluderFadeSetting::alpha
                                                      : OccluderFadeSetting::off;
        }
        else if (arg == "--hd-pack") { // hd_pack.hpp
            const auto mode = value();
            if (mode != "on" && mode != "off") throw std::invalid_argument("--hd-pack: on or off");
            options.hd_pack = mode == "on";
        }
        // One branch for both: MSVC allows no deeper else-if chain (C1061).
        else if (arg == "--hd-pack-dir" || arg == "--city-dir") (arg == "--city-dir" ? options.city_dir : options.hd_pack_dir) = value();
        else if (arg == "--help" || arg == "-h") return std::nullopt;
        else options.sources.push_back(arg);
    }
    check(options);
    return options;
}

const char* plugins_off(const Options& options) {
    if (options.no_plugins) return "--no-plugins";
    if (!options.online) return "offline";
    // Every flag that plays by itself or ends the run after a check: a plugin would change its result.
    static constexpr const char* tests[]{
        "--ui-test", "--skill-sweep", "--sweep-partner", "--effect-sweep", "--effect-test", "--mount-check",
        "--pincode-ui-test", "--screenshot", "--walk-test", "--auto-attack", "--auto-pickup", "--use-test",
        "--stat-test", "--skill-up-test", "--skill-use-test", "--skill-ground-test", "--chat-test", "--party-test",
        "--family-test", "--trade-test", "--room-test", "--friend-test", "--guild-test", "--whisper-test",
        "--npc-test", "--equip-test", "--drop-test", "--respawn-test", "--hotkey-test", "--skill-scroll-test",
        "--skill-hotkey-test", "--shop-test", "--storage-test", "--cart-test", "--storage-cart-test", "--vend-test",
        "--vend-buy-test", "--buystore-test", "--buystore-sell-test", "--store-search-test", "--guild-skill-test",
        "--skill-tab-test", "--skill-toggle-test", "--lock-on-test", "--blur-test", "--status-test", "--sit-test",
        "--disconnect-test", "--post-bench",
    };
    for (const char* flag : tests) {
        if (options.given.contains(flag)) return flag;
    }
    return nullptr;
}

std::string utf8(const std::filesystem::path& path) {
    const auto text = path.u8string();
    return {text.begin(), text.end()};
}

std::string lower(std::string text) {
    std::ranges::transform(text, text.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    return text;
}

std::filesystem::path table_file(const Options& options, const char* name) {
    return std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str())).parent_path() / name;
}

void mount_folder(Options& options, const std::filesystem::path& folder) {
    std::error_code error;
    std::vector<std::filesystem::path> grfs;
    for (const auto& entry : std::filesystem::directory_iterator(folder, error)) {
        const auto extension = lower(utf8(entry.path().extension()));
        if (entry.is_regular_file() && (extension == ".grf" || extension == ".gpf")) grfs.push_back(entry.path());
    }
    // Last mount wins: data0.grf first, data.grf last, others between.
    for (const auto& grf : hd_pack::order_base_grfs(std::move(grfs))) options.sources.push_back(utf8(grf));
}

// Fills in missing sources and appearance table so the program also starts by
// double-clicking it in dist/ (the same search as ro_studio).
void discover(Options& options) {
    const char* program = SDL_GetBasePath();
    const auto bases = ro::data::bases(program ? std::filesystem::path(reinterpret_cast<const char8_t*>(program)) : std::filesystem::path{});
    options.bases = bases;
    // What the command line leaves open, ro_client.ini may say (ro/data_files.hpp), and the search is last.
    const auto places = ro::data::find_places(bases);
    if (!places.file.empty()) std::cerr << "places: " << utf8(places.file) << '\n';
    for (const auto& line : places.mistakes) std::cerr << "places: not understood, left out: " << line << '\n';
    std::error_code error;
    const auto usable = [&](const char* key, const std::filesystem::path& place) {
        if (place.empty() || std::filesystem::exists(place, error)) return !place.empty();
        std::cerr << "places: " << key << " is not there, looking elsewhere: " << utf8(place) << '\n';
        return false;
    };
    if (options.sources.empty() && usable("grf", places.grf)) mount_folder(options, places.grf);
    if (options.hd_pack_dir.empty() && usable("hd", places.hd)) options.hd_pack_dir = utf8(places.hd);
    if (options.city_dir.empty() && usable("city", places.city)) options.city_dir = utf8(places.city);
    if (!options.hd_pack_dir.empty()) {
        const auto dir = std::filesystem::path(reinterpret_cast<const char8_t*>(options.hd_pack_dir.c_str()));
        for (const auto& pack : hd_pack::find_packs(dir)) options.hd_packs.push_back(utf8(pack));
    }
    for (const auto& base : bases) {
        if (options.sources.empty()) mount_folder(options, base / "assets" / "twro");
        // HD texture packs: the first base with any *.grf in assets/hd.
        if (options.hd_packs.empty() && options.hd_pack_dir.empty()) {
            for (const auto& pack : hd_pack::find_packs(base / std::filesystem::path(hd_pack::folder))) {
                options.hd_packs.push_back(utf8(pack));
            }
        }
        if (options.city_dir.empty() && std::filesystem::is_directory(base / "assets" / "city", error)) {
            options.city_dir = utf8(base / "assets" / "city");
        }
    }
    const std::filesystem::path given(reinterpret_cast<const char8_t*>(options.appearance.c_str()));
    options.appearance = utf8(given.empty() ? ro::data::find_table(bases, "appearance_db.json") : ro::data::moved(given));
}

} // namespace client
