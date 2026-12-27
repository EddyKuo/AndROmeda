// Command-line options of ro_client (moved out of main.cpp: refactor stage A).
#pragma once

#include "render/map_occluder_fade.hpp"

#include "ro/gat.hpp"
#include "ro/net.hpp"
#include "ro/protocol.hpp"


#include <cstdint>
#include <filesystem>
#include <map>
#include <memory>
#include <optional>
#include <set>
#include <string>
#include <vector>

namespace client {

struct Options {
    // Back to the character screen after Escape "char select" (main()).
    std::optional<ro::protocol::LoginAccepted> resume_login;
    std::vector<std::string> sources;
    std::string map = "prontera";
    std::string appearance;
    std::string mount_check; // --mount-check OUT.tsv (mount_check.hpp)
    // --gr2-preview JOB[,JOB...] [--gr2-preview-dir 0..7]: offline, the jobs'
    // Granny models stand in a row south of the hero (nearer the camera), facing that direction (318-gr2.md).
    std::vector<std::uint32_t> gr2_preview;
    unsigned gr2_preview_dir = 0;
    std::vector<int> doll{0, 1, 0, 0, 0, 0, 0, 0};
    bool female = false;
    std::optional<ro::GridPoint> start, walk_to;
    std::optional<ro::GridPoint> hover_at; // --hover-at X,Y: start with the mouse at this window pixel
    float yaw = 0, pitch = 50, distance = 400;
    std::string screenshot;
    bool online = false, trace = false, labels = true, auto_attack = false;
    bool mute = false; // --mute: no sound device (sounds are still traced)
    bool no_models = false; // --no-models: do not draw the map's models (sweep screenshots)
    bool no_bgm = false;  // --no-bgm: no background music
    std::string bgm_dir;  // --bgm-dir DIR: folder of NN.mp3 (default: the installed client's BGM)
    bool auto_pickup = false; // --auto-pickup: click items on screen before monsters
    bool inventory = false;   // --inventory: open the inventory window at start
    std::uint32_t use_test = 0; // --use-test ITEM_ID: double-click that item in the window once
    bool status = false;        // --status: open the status window at start
    std::uint16_t stat_test = 0; // --stat-test SP_ID: click that stat's "+" once (13 STR .. 18 LUK, 219 POW .. 224 CRT)
    bool skills = false;               // --skills: open the skill window at start
    std::uint16_t skill_up_test = 0;   // --skill-up-test SKILL_ID: click that skill's "+" once
    std::uint16_t skill_use_test = 0;  // --skill-use-test SKILL_ID: double-click it, then the nearest monster
    std::string chat_test;             // --chat-test TEXT: type and send chat lines ("||" between lines, 2 s apart)
    int party_test = -1;               // --party-test 0|1: answer a party invitation (0 decline, 1 accept)
    int family_test = -1;              // --family-test 0|1: answer a proposal / adoption offer (fx-family)
    int trade_test = -1;               // --trade-test ITEM_ID|0: accept a trade, offer one of ITEM_ID, OK, trade
    bool room_test = false;            // --room-test: click the first chat room sign seen for 3 s, leave 8 s later
    std::string room_pass_test;        // --room-pass-test PASSWORD: the password --room-test uses
    int friend_test = -1;              // --friend-test 0|1: answer a friend request (0 refuse, 1 accept)
    int guild_test = -1;               // --guild-test 0|1: answer a guild invitation, show the guild window
    std::string whisper_test;          // --whisper-test NAME:TEXT: send one whisper
    std::string npc_test;              // --npc-test NAME[:CHOICES]: talk to an NPC, answer menus in order
    std::string npc_input;             // --npc-input A|B: what --npc-test types into input boxes, in order ("1")
    std::uint32_t equip_test = 0;      // --equip-test ITEM_ID: double-click it to wear it, then take it off
    std::uint32_t drop_test = 0;       // --drop-test ITEM_ID: drag it out of the window, drop one
    bool respawn_test = false;         // --respawn-test: click the death notice's button once it shows
    std::uint32_t hotkey_test = 0;     // --hotkey-test ITEM_ID: drag it onto F1, then press F1
    bool skill_scroll_test = false;     // --skill-scroll-test: turn the wheel down once over the skill window
    std::uint16_t skill_hotkey_test = 0; // --skill-hotkey-test SKILL_ID: drag it from the skill window onto F1, press F1
    std::string shop_test;             // --shop-test buy|sell:ITEM_ID:AMOUNT, after --npc-test opens a shop
    std::uint32_t storage_test = 0;    // --storage-test ITEM_ID: once storage is open, put one in, take it back, close
    std::uint32_t cart_test = 0;       // --cart-test ITEM_ID: open the cart, put one in, take it back
    std::uint32_t storage_cart_test = 0; // --storage-cart-test ITEM_ID: drag one cart -> storage -> cart
    std::uint32_t vend_test = 0;       // --vend-test PRICE: in the vending setup, sell all of the first cart item
    int vend_buy_test = 0;             // --vend-buy-test AMOUNT: open the first vending sign, buy of its first item
    std::uint32_t buystore_test = 0;   // --buystore-test ITEM,PRICE: in the buying store setup, want 2 of ITEM
    std::uint32_t buystore_test_item = 0;
    int buystore_sell_test = 0;        // --buystore-sell-test AMOUNT: open the first buying store sign, sell its first item
    bool store_search_test = false;    // --store-search-test: click the first store search result once
    std::uint16_t guild_skill_test = 0; // --guild-skill-test ID: click that guild skill's "+" once it shows
    bool skill_tree = false;            // --skill-tree: open the skill window in the tree view
    int skill_tab_test = -1;            // --skill-tab-test N: click tree tab N once (with --skill-tree)
    bool skill_toggle_test = false;     // --skill-toggle-test: click the list/tree button once
    std::string effect_test;            // --effect-test ID: play that effect on the hero, again each time it ends
    double effect_shot_ms = -1; // --effect-shot-ms MS: with --effect-test, take --screenshot MS after it first starts
    // skill-fx --effect-sweep LIST [--effect-sweep-dir DIR] [--effect-sweep-ms 100,300,600,1000]
    // [--effect-sweep-settle-ms 4000]: play each effect ID in LIST in turn offline and
    // measure what it draws (effect_sweep.hpp, tools/testing/effect_scan.py).
    std::string effect_sweep, effect_sweep_dir = "effect_sweep";
    std::vector<double> effect_sweep_ms;
    double effect_sweep_settle_ms = 4000;
    double effect_cast_ms = 0;  // --effect-cast-ms MS: with --effect-test, a cast time (castLoop rows; effect_order.hpp)
    int aura = 1; // --aura 0|1|2: level 99 aura off, EF_LEVEL99_3 only, all three (roBrowserLegacy /aura, /aura2)
    std::string ui_test; // --ui-test STEPS: scripted steps for the added windows (game_windows.cpp)
    // skill-sweep: --skill-sweep PLAN.tsv and the --sweep-NAME VALUE options (skill_sweep.hpp).
    std::string skill_sweep;
    std::map<std::string, std::string> sweep_args;
    std::optional<ro::GridPoint> effect_cell; // --effect-cell X,Y: play --effect-test on that cell instead
    bool map_effects = true;            // --no-map-effects: do not play the RSW's effect objects
    int homun_ai = -1;                  // --homun-ai 0|1|2: the homunculus AI (homun_ai.hpp); -1 the saved one
    bool lock_on_test = false;          // --lock-on-test: the lock-on arrow over the hero (ui-finish, lock_on.hpp)
    std::optional<int> blur_test;       // --blur-test 1|3|4|5: the hero's after-images of that blur type (second_body.hpp)
    std::set<std::uint32_t> status_test; // --status-test EFST[,EFST]: draw the hero as if these statuses were on
    // --skill-ground-test ID:DX,DY[|ID:DX,DY...]: once in the map, use each
    // ground skill on the hero's cell + (DX, DY), 3 s apart (traps).
    std::string skill_ground_test;
    double sit_test_s = 0; // --sit-test: press Insert once ready, again this many seconds later
    std::string pincode_ui_test;  // --pincode-ui-test SEED[:STATE[:DIGITS]]: offline PIN keypad check (login_screen.hpp)
    bool pincode_console = false; // --pincode-console: log in before the window, PIN from the console
    // Login screens (login_screen.hpp): --user / --password given log in at
    // once; --char-select stays on the character screen after an automatic
    // login; --login-script drives the screens; --server-list-test adds an
    // unreachable second char server.
    bool login_given = false, char_select = false, server_list_test = false;
    std::string login_script;
    std::string resume_script; // --resume-script: the login script after Escape "char select"
    double disconnect_test_s = 0; // --disconnect-test SECONDS: close the map socket once, that long after entering
    bool reconnect = true;        // --no-reconnect: stay disconnected
    bool disconnect_to_login = false; // --on-disconnect login: back to the login screen (reconnect.hpp)
    std::string disconnect_script;    // --on-disconnect-script STEPS: --login-script for that screen
    std::string prefs_file;           // --prefs FILE: preferences file (default: SDL_GetPrefPath)
    bool no_prefs = false;            // --no-prefs: neither read nor write preferences
    std::string screenshot_dir;       // --screenshot-dir DIR: where Alt+P writes (hotkeys; default <Pictures>/ro_client)
    std::optional<int> ui_scale;      // --ui-scale auto|1.5|150: interface scale (ui_scale.hpp)
    std::optional<int> window_opacity; // --window-opacity 10..100: window backgrounds (ui.hpp window-alpha)
    // hd-render (supersample.hpp): --render-scale 1|1.5|2|3, the world drawn
    // that much bigger per axis and averaged down; percent, 100 is off.
    std::optional<int> render_scale;
    int render_scale_msaa = -1; // --render-scale-msaa 0|2|4|8: MSAA inside the supersampled picture; -1 as the window
    std::set<std::string> given;      // every "--" flag on the command line (preferences.hpp)
    bool hud = true;              // --no-hud: no top-left read-out
    // control (docs/2-dev/21-client/215-mcp-checklist.md): --control FILE opens the loopback control socket and
    // writes its port and token to FILE; --control-mode observe|input;
    // --event-log FILE appends every control event as JSON lines.
    std::string control_file, control_mode = "input", event_log;
    std::string walk_trace, walk_test; // mouse-walk: --walk-trace FILE, --walk-test STEPS (mouse_walk.hpp)
    bool smooth_camera = true;         // mouse-walk: --no-smooth-camera (Camera.js Preferences.smooth off)
    bool msaa = true;                  // --no-msaa: a window without multisampling (the driver-refused fallback)
    // hd2d: --graphics "vignette on;fov 24" applies "/graphics ..." lines at
    // start (after the preferences), for offline screenshots; --gpu-timing
    // prints GPU times (gpu_timer.hpp).
    std::vector<std::string> graphics;
    bool gpu_timing = false;
    std::string frame_log; // --frame-log FILE (frame_log.hpp)
    std::string resource_log; // --resource-log FILE (client_resources.cpp)
    bool weather = true; // weather-switch: --no-weather (settings window 天氣)
    // glow-styles: --no-window-glow, --window-glow 0..7 (settings window 視窗光框; window_chrome::Style).
    bool window_glow = true;
    std::optional<int> window_glow_style;
    // hd2d phase 2: --post-bench N, once 5 s after the first map is in: the
    // post-process passes N times in a row, GPU ms per run (gpu_timer.hpp measure).
    int post_bench = 0;
    int screenshot_frame = 0; // 0: 60 offline, 300 online
    int screenshot_city = 0;  // --screenshot-city N: take --screenshot N frames after the 3D city is first drawn
                              // (--screenshot-frame, if given, still ends the run when the map has no city)
    std::optional<double> map_time_ms; // --map-time MS: start the map clock (model and water animation) here
    std::optional<double> chrome_time_s; // --chrome-time SECONDS: hold the window neon outline at this phase (baselines)
    bool fog = true;                   // --no-fog: ignore fogparametertable.txt
    bool shadows = true;               // --no-shadows: no ground shadows under units
    OccluderFadeSetting occluder_fade = OccluderFadeSetting::off; // --occluder-fade off|dither|alpha
    // HD texture packs (app/hd_pack.hpp): --hd-pack on|off (else the
    // preferences, else off); --hd-pack-dir DIR instead of assets/hd. discover()
    // fills hd_packs.
    std::optional<bool> hd_pack;
    std::string hd_pack_dir;
    std::vector<std::string> sky; // --sky "18:30;rain": /sky lines (weather/city_sky.hpp)
    std::string city_dir; // --city-dir DIR, else assets/city: remade 3D cities (render/map_city.hpp)
    std::vector<std::string> hd_packs;
    std::string font;
    ro::net::Account account;
    std::string packet_lengths;
    std::string web_server = "127.0.0.1:8888"; // --web-server HOST:PORT (social: emblem upload)
    // review full A9: --web-server split and checked once by parse().
    std::string web_host = "127.0.0.1";
    std::uint16_t web_port = 8888;
    std::vector<std::filesystem::path> bases; // filled by discover()
    // plugins (docs/2-dev/26-agent/262-client-plugin-platform.md, plugins/make_plugin_host.hpp).
    bool no_plugins = false;                // --no-plugins: no scan, no socket, no child programs
    std::string plugin_dir;                 // --plugin-dir DIR: holds <id>/plugin.json (default: plugins/ beside the program)
    std::vector<std::string> plugins;       // --plugin ID: switched on at start
    std::string plugin_attach;              // --plugin-attach FILE (or --plugin-ipc-file): wait for the plugin to connect
                                            // by itself, with the connection details in FILE
    bool plugin_ipc_folder = false;         // --plugin-ipc-file: whoever started this client made the folder of FILE
                                            // for it alone, so it goes at the end when nothing else is in it
    std::string plugin_policy;              // --plugin-policy FILE: what the player allows, from the settings file of the
                                            // program that started this client (plugins/plugin_policy.hpp). Read again
                                            // when it changes; the game then has no plugin window, only the plugin's panel
    std::set<std::string> plugin_allow_active; // --plugin-allow-active ID: may play in this run without asking again
    bool control_may_grant = false;         // --control-may-grant: --control clicks may allow, permit and raise limits
                                            // in the plugin window (tests)
    std::string instance;                   // --instance NAME: this client's label for programs started outside
};

void usage();
std::vector<std::string> split(const std::string& text);
std::optional<ro::GridPoint> point(const std::string& text);
std::optional<Options> parse(int argc, char** argv);
// Why this run has no plugins (a test mode, offline, --no-plugins), or null when it may have them.
const char* plugins_off(const Options& options);
std::string utf8(const std::filesystem::path& path);
std::string lower(std::string text);
// Fills in missing sources and appearance table so the program also starts by
// double-clicking it in dist/ (the same search as ro_studio).
void discover(Options& options);
// Another table of the folder appearance_db.json was found in (after discover(); ro/data_files.hpp).
[[nodiscard]] std::filesystem::path table_file(const Options& options, const char* name);

} // namespace client
