// The game client after the login: the session state of the old run() as
// members, one frame split into update, events and draw phases
// (docs/9-archive/94-client-features/refactor.md; refactor stages A and D).
#pragma once

#include "world/scene_clock.hpp"
#include "net/online.hpp"
#include "ui/window_layers.hpp" // bugfix 2
#include "ui/scroll_bar.hpp" // scrollbar-drag
#include "app/lock_on.hpp" // ui-finish
#include "sweep/effect_sweep.hpp" // skill-fx
#include "effects/fx_procedural.hpp" // fx-proc
#include "control/control_events.hpp" // control
#include "control/control_server.hpp" // control
#include "audio/ambient_sound.hpp" // ambient-uv
#include "world/unit_models.hpp" // 318-gr2.md
#include "world/camera_rig.hpp" // hd2d
#include "world/target_snap.hpp" // target-snap
#include "world/head_anchor.hpp" // float57
#include "render/gpu_timer.hpp" // hd2d
#include "app/frame_log.hpp"
#include "app/window_view.hpp"
#include "render/doll_pictures.hpp"
#include "render/recent_cache.hpp"
#include "world/map_cache.hpp"
#include "render/supersample.hpp" // hd-render
#include "ui/minimap_marks.hpp" // minimap-markers
#include "world/mob_elements.hpp"
#include "world/goal_gats.hpp"
#include "ui/minimap_npcs.hpp"  // minimap-markers: map_npcs.tsv, town icons

#include <SDL3/SDL.h>

#include <deque>
#include <fstream>
#include <functional>
#include <limits>
#include <memory>
#include <random>

namespace client {

namespace skill_sweep {
class Driver; // skill-sweep: --skill-sweep (skill_sweep.hpp)
class Partner; // skill-sweep: --sweep-partner
}
class GameApi;       // agent (client_game_api.hpp)
class PluginSession; // agent (plugin_session.hpp)

// What run() (client_run.cpp) set up before the game: the mounted files,
// the window, the login and the fonts. ClientApp keeps references.
struct ClientStartup {
    const Options& options;
    ro::Vfs& files;
    SDL_Window* window;
    LoginScreenOptions& login_options;
    std::optional<ro::AppearanceDb>& db;
    std::optional<ro::net::Account>& login_account;
    bool& save_id;
    ro::protocol::PacketLengths& lengths;
    std::optional<ro::net::Ticket>& ticket;
    std::string& map_name;
    std::optional<ro::ResolvedAppearance>& doll;
    std::optional<TextRenderer>& text;
    const TextRenderer* hud_text;
    // Set when ZC_RESTART_ACK 1 arrived (Escape "char select"): main() runs
    // run() again with it (equip_misc_data.hpp).
    std::optional<ro::protocol::LoginAccepted>& char_select_resume;
};

// Logs in (or opens --map offline), then runs the game until the window
// closes; the old run() of main.cpp (client_run.cpp).
// review client#22: login_account is the account the screens logged in with;
// main() keeps it for the run started from Escape "char select" (options.resume_login).
// plugins: main() keeps it over every run; null without a plugin host.
int run(const Options& options, std::optional<ro::protocol::LoginAccepted>& char_select_resume,
        std::optional<ro::net::Account>& login_account, PluginSession* plugins = nullptr);

class ClientApp {
public:
    explicit ClientApp(const ClientStartup& startup);
    ClientApp(const ClientApp&) = delete;
    ClientApp& operator=(const ClientApp&) = delete;
    // init(), frame() until the window closes, finish(); returns the exit code.
    int run();

    // Stages of run(), in order.
    void init();   // the session state set up before the first frame
    void frame();  // one frame: the phases below in order
    void finish(); // preferences, music off, the closing trace line
    // render_overlays.cpp: an action of emotion.spr/.act at an age; null without it. It loops.
    const ro::RasterImage* emotion_image(int action, double age_ms);
    [[nodiscard]] bool unit_casting(std::uint32_t unit) const;

    // One frame, in order (frame()).
    void update_session(); // Reconnect, --disconnect-test, char select / quit requests, settings, graphics options and music.
    // review full A2: data/msgstringtable.csv into online->messages and the
    // modules that read it; the first login and every reconnect.
    void load_online_messages();
    void give_twro_text(); // twRO's Chinese for the server's words, before its first packet is read
    void update_online(); // Packets, outboxes and every window that follows the session state (when online).
    void begin_frame(); // Window size, camera and --walk-test steps.
    void handle_events(); // SDL events: keys, mouse, windows, text input.
    // bugfix 2: the top one of ClientApp's own windows under a point
    // (client_layers.cpp, window_layers.hpp).
    [[nodiscard]] bool layer_contains(MainLayer layer, float x, float y) const;
    [[nodiscard]] std::optional<MainLayer> top_layer_at(float x, float y) const;
    // ui-finish (client_stack.cpp, window_stack.hpp): one z-order for
    // ClientApp's windows, GameWindows' panels and each window module.
    void init_window_stack();
    [[nodiscard]] bool window_contains(std::string_view key, float x, float y) const;
    // The top window group of all under a point (none: the map).
    [[nodiscard]] std::optional<std::string> top_window_at(float x, float y) const;
    [[nodiscard]] bool on_top(MainLayer layer, float x, float y) const;
    // The item the top window shows under a point, for every window that
    // lists items (client_items.cpp): its hover box (render_windows.cpp) and
    // its right click (show_item_info) both ask here.
    struct PointedItem {
        // bag: the bag window; worn: the equipment window; stored: the
        // storage and the cart; listed: a row of any other window.
        enum class Place { bag, worn, stored, listed } place = Place::listed;
        ro::protocol::InventoryItem item;
        item_tooltip::Source source;
        // item.index is a bag index: only these two show bag items by it.
        [[nodiscard]] bool in_bag() const { return place == Place::bag || place == Place::worn; }
    };
    [[nodiscard]] std::optional<PointedItem> pointed_item(float x, float y) const;
    // info_in_front: as it was before the click brought the clicked window up.
    void show_item_info(const PointedItem& pointed, bool info_in_front);
    // Whether the item information window is open with nothing over it.
    [[nodiscard]] bool item_info_in_front() const;
    // window-chrome (client_chrome.cpp): close boxes and the neon outline.
    void close_layer(MainLayer layer);
    [[nodiscard]] std::optional<MainLayer> close_box_at(float x, float y) const;
    bool click_close_box(float x, float y);
    // scrollbar-drag (client_scrollbars.cpp, ui/scroll_bar.hpp): the bars of
    // the bag, storage, cart, shop and skill windows take a left press on the
    // thumb (drag) or the track (a page); the drag follows the mouse until
    // the button is released anywhere.
    struct ScrollDrag {
        MainLayer layer;
        int grab = 0; // pixels from the thumb top to the mouse
    };
    std::optional<ScrollDrag> scroll_drag;
    [[nodiscard]] std::optional<ui::ScrollBar> layer_scroll_bar(MainLayer layer) const;
    [[nodiscard]] ui::ScrollBar::Part scroll_bar_part(MainLayer layer, float x, float y) const;
    bool scroll_bar_press(float x, float y);
    void scroll_bar_motion(float x, float y);
    void scroll_bar_release() { scroll_drag.reset(); }
    [[nodiscard]] control::Json scroll_bars_state() const;
    // gps (client_gps.cpp, windows/gps.hpp): runs the GPS each frame, hands
    // it the NPC dialog packets, draws its status line under the minimap and
    // reports it (MCP "gps", "minimap_buttons").
    void run_gps();
    void gps_dialog(const ro::protocol::NpcDialog& dialog);
    void gps_player_moved();
    void draw_gps_status();
    void draw_bg_score(); // batch 10: the battleground score under the minimap
    [[nodiscard]] control::Json gps_state() const;
    void install_window_chrome(int width, int height);
    // The mouse is over a button, tab or field of the window (game cursor
    // CLICK for windows that are not ui::Panel; MouseMode.js CLICKABLE_SELECTOR).
    [[nodiscard]] bool layer_clickable(MainLayer layer, float x, float y) const;
    // render_windows.cpp: the following images belong to this window.
    void tag_layer(MainLayer layer);
    // The lock-on arrow over the attack target (lock_on.hpp), after its body.
    void draw_lock_on(const Character& who);
    [[nodiscard]] std::uint32_t lock_on_target() const;
    void advance(); // Time step: the hero, the units, popups and speech age.
    void render_map(); // Draw phase 1: clear, map (terrain, models), cell under the cursor, sky.
    void collect_billboards(); // Draw phase 2: the hero, units and items to draw, far to near.
    void collect_carts(); // Draw phase 3: where each pushcart stands (cart_follow.hpp).
    void collect_companions(); // The same for falcons and wargs (companion_follow.hpp).
    void render_units(); // Draw phase 4: renderBeforeEntities effects, units far to near with their carts.
    void render_water(); // Draw phase 5: water, then the faded occluders.
    void render_effects(); // Draw phase 6: skill effects, auras, spirits, sounds (EffectManager).
    void render_weather(); // Draw phase 7: weather, the scene to the window (post-process), screen effects.
    void render_labels(); // Draw phase 8: names, HP bars, chat bubbles, emotions over the units.
    void render_windows(); // Draw phase 9: minimap and every window.
    void render_numbers(); // Damage, heals, MISS (render_numbers.cpp), the last of render_labels.
    void render_hud(); // Draw phase 10: the top-left read-out and the reconnect banner.
    void update_title(); // Frame counters and the window title.
    void update_companions(); // Homunculus / mercenary follow and the homunculus AI.
    void render_fps(); // Draw phase 11: GraphicsOption FPS read-out.
    void render_cursor(); // Draw phase 12: what the mouse is over, then the game cursor.
    void run_test_step(); // The next --ui-test step.
    // skill-sweep: --skill-sweep (client_skill_sweep.cpp); observe before
    // render_effects, act after the frame is drawn.
    void run_skill_sweep(bool observe);
    std::shared_ptr<skill_sweep::Driver> sweep;
    std::shared_ptr<skill_sweep::Partner> sweep_partner; // --sweep-partner: the idle ally
    // skill-sweep: the chat box lines of this frame (system messages such as
    // "equip arrows first"), true for the error colour.
    std::vector<std::pair<std::string, bool>> sweep_chat;
    bool picture_due();  // Whether this pass is drawn too (frame_pace.hpp).
    void draw_frame();   // Map, units, effects, windows; takes the packets' effects and sounds.
    void present();      // show_picture() of a drawn pass, then the wait for the next one.
    void show_picture(); // Screenshot, buffer swap.
    // control: the test control socket and event record (client_control.cpp, docs/2-dev/21-client/215-mcp-checklist.md).
    void init_control();
    void stop_control();
    void run_control();          // before handle_events(): queued state / input requests
    void control_screenshots();  // in present(), before the swap
    control::Json control_state(const control::Json& request);
    control::Json resource_usage(); // memory, OpenGL objects, caches (client_resources.cpp)
    void log_resources();
    control::Json control_input(const control::Json& request, std::string& error);
    std::uint64_t control_event(std::string type, control::Json data);
    [[nodiscard]] bool control_wanted() const { return control_server || control_sink; }
    bool control_sink = false; // events also go to a JSONL file (--event-log, the sweep's events.jsonl)
    void control_asset_missing(const std::string& path, const std::string& why);
    control::EventLog control_log;
    std::unique_ptr<control::Server> control_server;
    std::vector<std::unique_ptr<control::Pending>> control_shots;
    std::deque<std::string> control_texts; // TEXT_INPUT strings until handle_events() read them
    // Mouse input from the control interface (control/mouse_plan.hpp): where its
    // last motion left the cursor (for xrel/yrel), and the SDL user event that
    // holds Shift / Ctrl / Alt around an action (handled in handle_events()).
    std::array<float, 2> control_cursor{};
    std::uint32_t control_mods_event = 0;
    // In SDL_CommonEvent::reserved of every input event control_input() pushes: not the player's own hands.
    static constexpr std::uint32_t control_mark = 0x43545231;
    unsigned control_saved_mods = 0;
    std::string control_map;

    // From run() (ClientStartup).
    const Options& options;
    ro::Vfs& files;
    SDL_Window* window;
    LoginScreenOptions& login_options;
    std::optional<ro::AppearanceDb>& db;
    std::optional<ro::net::Account>& login_account;
    bool& save_id;
    ro::protocol::PacketLengths& lengths;
    std::optional<ro::net::Ticket>& ticket;
    std::string& map_name;
    std::optional<ro::ResolvedAppearance>& doll;
    std::optional<TextRenderer>& text;
    const TextRenderer* hud_text;
    std::optional<ro::protocol::LoginAccepted>& char_select_resume;
    int result = 0; // run()'s exit code (1: a screenshot failed)

    // Session state: the locals of the old run(), in their order. Former
    // lambdas are member functions declared where the lambda stood.
    World world;

    Character hero;
    ro::GridPoint centre{};
    std::optional<Online> online;
    // Logging back in after a lost map connection: the same account and
    // character, and the PIN that passed.
    std::optional<Reconnect> reconnect;
    SessionHud session_hud;
    double disconnect_test_at = 0;
    Camera camera{options.yaw, options.pitch, options.distance, {}, {}};
    ActorSprites actor_sprites;
    UnitModels unit_models; // 318-gr2.md: jobs drawn as Granny models
    // --gr2-preview: offline stand-ins placed by the hero, each with its model.
    std::vector<std::pair<Character, std::uint32_t>> gr2_preview_units;
    ItemSprites item_sprites;
    // Inventory window and its icons: data/texture/유저인터페이스/item/<resource>.bmp,
    // magenta transparent (the folder roBrowserLegacy's inventory reads).
    InventoryWindow inventory;
    unsigned inventory_shown = ~0u;
    std::map<std::uint32_t, ro::TextureImage> icons;
    const ro::TextureImage* icon_of(std::uint32_t item_id);
    bool dragging_inventory = false, use_test_done = false, stat_test_done = false, windows_placed = false;
    BasicInfo basic_info;
    ChatBox chat;
    bool chat_test_done = false;
    std::deque<std::string> chat_test_queue;
    double chat_test_next = 0;
    PartyWindow party_window;
    NoticeWindow invite_box;
    GuildWindow guild_window;
    bool guild_skill_clicked = false;
    NoticeWindow guild_box, ally_box;
    double ally_test_at = 0;
    double guild_test_at = 0;
    FriendWindow friend_window;
    NoticeWindow friend_box;
    double friend_test_at = 0;
    NoticeWindow family_box; // fx-family: a proposal or an adoption offer
    double family_test_at = 0;
    unsigned cutin_shown = 0;
    unsigned npc_map_moves_seen = 0; // clientfix E: Online::map_moves last closed for
    std::string caches_map;         // the map the caches of what was read were last told of
    double units_forgotten_ms = 0;
    void forget_units(); // What is kept for units that are gone.
    Minimap minimap;
    std::string minimap_for;
    // minimap-markers (client_minimap.cpp): the map-wide NPC / warp spots of the
    // shown map (map_npcs.tsv, else twRO Navi_Npc / Navi_Link), the marks of this frame, and the tooltip.
    std::vector<minimap_marks::Spot> minimap_navi;
    void set_minimap_navi();
    std::vector<Minimap::Dot> minimap_dots();
    void draw_minimap_tip();
    // minimap-markers (2026-12-19): the NPCs and warps of the server's NPC
    // scripts (map_npcs.tsv; empty: twRO's Navi_Npc as before), and the
    // Towninfo.lub icons of the shown map with their pictures (loaded once).
    MapNpcs map_npcs;
    std::vector<minimap_npcs::TownIcon> minimap_towns;
    std::map<int, ro::TextureImage> town_icon_images;
    bool town_icons_loaded = false;
    ro::RasterImage cutin_image;
    NoticeWindow room_window;
    unsigned room_shown = ~0u;
    struct SignHit {
        float x, y, w, h;
        std::uint32_t id;
        bool locked;
        bool vend = false;   // a shop sign: id is the owner's AID
        bool buying = false; // with vend: a buying store
    };
    double room_sign_seen = 0;
    std::vector<SignHit> sign_hits;
    double room_test_leave = 0;
    TradeWindow trade_window;
    unsigned trade_shown = ~0u;
    NoticeWindow trade_box;
    double trade_test_at = 0;
    int trade_test_step = 0;
    EquipWindow equip_window;
    NoticeWindow death_notice;
    double party_test_at = 0;
    HotkeyBar hotbar;
    // The push cart behind the hero: data/sprite/이팩트/손수레1.spr/.act
    // (roBrowserLegacy EquipmentRules.getCartPath, cart 1).
    struct CartArt {
        std::optional<ro::Sprite> sprite;
        std::optional<ro::Animation> animation;
    };
    std::map<int, CartArt> cart_art; // by cart type
    cart_follow::Follower cart_carts; // cart_follow.hpp: where each owner's cart stands
    std::map<std::tuple<int, std::size_t, std::size_t>, ro::RasterImage> cart_frames;
    companion_follow::Follower companions;
    struct CompanionArt : CartArt {
        int below = 0; // pixels its idle pictures reach under the point it hangs at
    };
    std::map<std::string, CompanionArt> companion_art; // by the path of the ACT
    std::map<std::tuple<const CartArt*, std::size_t, std::size_t>, ro::RasterImage> companion_frames;
    bool emotion_art_loaded = false;
    std::optional<EntityShadow> entity_shadow; // loaded on first use
    std::optional<ro::Sprite> emotion_sprite;
    std::optional<ro::Animation> emotion_animation;
    std::map<std::pair<int, std::size_t>, ro::RasterImage> emotion_frames;
    // Sprites over sleeping and stunned heads (roBrowserLegacy
    // EntityState.js attachments status-sleep / status-stun, from
    // data/sprite/이팩트/); nullopt when the files are missing.
    // Skill effects playing: one entry per effect row, anchored to a unit
    // (followed while it lives) or a world point. STR files and SPR art
    // are loaded once per path; nullptr marks a missing file.
    // One 3D particle (ThreeDEffect.js), its random values drawn at spawn.
    struct Particle {
        std::array<float, 3> from{}, to{}; // cells from the anchor: x, y (map), z (up)
        std::array<bool, 3> smooth{};
        std::array<float, 2> size_from{100, 100}, size_to{100, 100};
        bool size_smooth = false;
        float alpha_max = 1, angle = 0, to_angle = 0, arc = 0, retreat = 0;
        double duration = 1000;
        // rotateLate (+ rotateLateDelta per duplicate) and sparkNumber
        // (or one drawn from sparkNumberRand), ThreeDEffect.js constructor.
        float rotate_late = 0, spark_number = 1;
        // QuadHorn: height, base half-size, offsets (cells), turns (degrees).
        float horn_height = 0, horn_bottom = 0;
        std::array<float, 3> horn_offset{0.5f, 0.5f, 0.5f}, horn_turn{};
    };
    // BoltRainSim.js: one bolt of Cold Bolt / Fire Bolt, in client units
    // (5 to a cell, world units here) and ticks (60 a second).
    struct Bolt {
        int spawn = 0, flight = 0;
        std::array<float, 3> start{}, step{}; // x, y (map), up
    };
    struct BoltPlan {
        std::vector<Bolt> bolts;
    };
    // IceSpikesSim.js: four-sided spikes pushing out of the ground.
    struct Spike {
        int spawn = 0;
        float x = 0, y = 0, size = 0, height = 0, alpha = 254;
        std::array<std::array<float, 3>, 3> axes{}; // along, side, other
    };
    struct SpikePlan {
        std::vector<Spike> spikes;
        int life = 0; // ticks
    };
    struct PlayingEffect {
        const ro::EffectRow* row = nullptr;
        std::string path;
        std::uint32_t unit = 0, skill_unit = 0;
        float x = 0, z = 0;
        double start_ms = 0;
        std::shared_ptr<const Particle> particle;
        bool endless = false;               // EffectEvent::endless
        std::uint32_t owner = 0, status = 0;
        std::shared_ptr<const BoltPlan> bolts; // FUNC BoltRain
        std::shared_ptr<const SpikePlan> spikes; // FUNC IceSpikes
        std::shared_ptr<prim_effects::State> prim_state; // WATERFALL, AREA_SPAWN (prim_effects.hpp)
        std::shared_ptr<const FuncPlay> func;    // FUNC rows drawn by func_effects.cpp
        // EF_Init_Par duration: LockOnTarget's life; for a row without a
        // duration of its own (a cast aura's cylinders), its duration.
        double lifetime_ms = 0;
        std::optional<float> height;  // EffectEvent::height
        std::uint32_t map_effect = 0; // EffectEvent::map_effect
        float scale = 1;              // EffectEvent::scale
        bool hat = false;             // a hat STR (entity_fx.cpp "hat:" rows; str_layout.hpp)
        effect_fields::Instance fields; // effect_row_fields.hpp: picked when it starts
        effect_order::Tag order;        // effect_order.hpp: uid, repeats, cast end
        std::uint64_t control_seq = 0;  // control (MCP-05): its "effect" event, until it first draws
        // Loops instead of ending: a ground unit's or an endless effect.
        [[nodiscard]] bool loops() const { return skill_unit || endless; }
    };
    std::vector<PlayingEffect> playing_effects;
    effect_order::Deferred effects_before_units; // renderBeforeEntities draws (effect_order.hpp)
    FuncEffects func_effects;
    TrackEffects track_effects; // fx-family: Endure, Soul Strike, Frost Joke / Scream lines
    // fx-proc: effects drawn in code after rustnarok-client (fx_procedural.hpp,
    // render_effects_procedural.cpp) and the body copies they ask for.
    ProceduralFx procedural_fx;
    BodyGlowDraw body_glow_draw;
    static constexpr std::uint32_t procedural_hero = 0xfffffffeu; // the hero offline
    // True when the effect is drawn in code and started (on a unit or cell in sight).
    bool start_procedural_effect(const EffectEvent& event, double now_ms);
    // Where a ground skill unit stands, if it does.
    [[nodiscard]] std::optional<std::array<float, 2>> ground_unit_at(std::uint32_t id) const;
    void draw_procedural_effects(double now_ms);
    void draw_procedural_sprites(double now_ms, std::array<float, 2> right, float yaw, bool on_top);
    // fx-rest: the statuses that came on or went off, for the effects drawn in code.
    void take_procedural_statuses(std::vector<EffectEvent>& events, double now_ms);
    std::minstd_rand shake_rng_{0x5eed}; // fx-rest: the shakes' rand (src/draw.rs pick)
    // What the effects do to a unit's composed image: its colour multiplied
    // in, and the copies drawn after it (true: the body itself was drawn).
    void procedural_body_tint(std::uint32_t unit, ro::RasterImage& image, double now_ms);
    bool draw_procedural_body(std::uint32_t unit, bool player, const ro::RasterImage& tinted, Vec3 feet, float scale,
                              double now_ms);
    void draw_procedural_copies(std::uint32_t unit, bool player, const ro::RasterImage& plain, Vec3 feet, float scale,
                                double now_ms);
    RsmEffects rsm_effects{files, options.trace};
    MapEffects map_effects;
    AmbientSounds ambient_sounds; // ambient-uv: the RSW's sound objects (ambient_sound.hpp)
    // Effect events without a session (offline: --effect-test and the
    // map's RSW effect objects); online ones use online->effect_events.
    std::vector<EffectEvent> offline_effect_events;
    GoalGats goal_gats;                 // for routes to other maps (Navigator::gat_of)
    Weather weather{files};             // weather.cpp (rain, snow, sakura, fireworks, clouds)
    ScreenEffects screen_effects;       // screen_effects.cpp (poison, blind, illusion)
    PostProcess post_process;           // entity-fx: GraphicsOption effects and scene resolution
    Supersample supersample;            // hd-render: the world drawn bigger and averaged down
    FpsCounter fps_counter;             // entity-fx: GraphicsOption "FPS" (UI/Components/FPS)
    unsigned graphics_applied = ~0u;    // entity-fx: the GraphicsOptions version last applied
    game_cursor::Runtime cursor_rt;     // cursor: GraphicsOption "cursor", the animated game cursor
    // Effect sounds waiting for their time: name, when, where (world).
    struct PendingSound {
        std::string name;
        double at_ms = 0;
        float x = 0, z = 0;
    };
    std::vector<PendingSound> pending_sounds;
    Audio audio{
        [&](const std::string& path) -> std::optional<std::vector<std::byte>> {
            try {
                return files.read(path);
            } catch (const std::exception&) {
                return std::nullopt;
            }
        },
        options.mute};
    std::unique_ptr<Bgm> bgm;
    WeatherExtra weather_extra{audio.device()}; // weather_extra_hooks.hpp (sky, night, lightning, rain sounds, /weather)
    // Quest, pet, homunculus, mercenary, item dialog, settings, emotion
    // and command windows (game_windows.hpp); quest_db.tsv sits beside
    // appearance_db.json (tools/datagen/build_quest_db.py).
    GameWindows game_windows;
    const ui_polish::ScopedHintFilter hint_filter{&game_windows.bindings}; // title hints follow custom shortcuts (cleared when the run ends: live-verify2)
    unsigned settings_applied = 0;
    // Preferences (preferences.hpp): the saved settings, shortcuts and
    // camera distance; flags given on the command line win.
    Preferences prefs;
    unsigned prefs_version = 0; // settings.version last saved
    unsigned chat_tabs_seen = ~0u; // chat.tabs.version() (chat_tabs.hpp), saved with the settings
    // shop_enchant_db.tsv beside appearance_db.json (tools/datagen/build_shop_enchant_db.py).
    const std::filesystem::path shop_db_path =
        options.appearance.empty()
            ? std::filesystem::path{}
            : table_file(options, "shop_enchant_db.tsv");
    // What the windows read; callers check online && text first.
    WindowContext window_context();
    std::mt19937 effect_random{client::scene_clock::seed()};
    // ThreeDEffect.js constructor: positions, sizes and angles of one
    // particle, with its duplicate index for the *Delta fields.
    std::shared_ptr<const Particle> make_particle(const ro::EffectRow& row, int duplicate, std::optional<std::array<float, 3>> other, double start_ms = 0);
    // QuadHorn.js constructor: each value a number or a [min, max] range.
    std::shared_ptr<const Particle> make_horn(const ro::EffectRow& row);
    struct EffectArt {
        ro::Sprite sprite;
        ro::Animation animation;
        std::map<std::pair<std::size_t, std::size_t>, ro::RasterImage> frames;
        // fx-rest: composed with every ACT layer white and opaque, for the
        // draws whose colour takes the layers' place (SpriteDraw::plain).
        std::map<std::pair<std::size_t, std::size_t>, ro::RasterImage> plain_frames;
    };
    std::map<std::string, std::shared_ptr<const ro::StrFile>> str_files;
    std::map<std::string, std::string> str_texture_folders; // clientfix C: a fallback STR's own folder
    // Client batch 12: per "STR path\nrow folder", the folder its textures are read from.
    std::map<std::string, std::string> str_texture_picks;
    MapCache<std::string, EffectArt> effect_art;
    // An effect sprite (path without .spr/.act), loaded once; nullptr if missing.
    EffectArt* effect_sprite(const std::string& path);
    // One frame of an effect sprite, rasterized once.
    static const ro::RasterImage* effect_frame(EffectArt& art, std::size_t action, std::size_t frame);
    double effect_test_at = 0;
    double effect_test_started = -1; // when --effect-test first played (--effect-shot-ms)
    EffectSweep effect_sweep; // skill-fx: --effect-sweep (effect_sweep.hpp)
    bool effect_sweep_opened = false;
    struct HeadArt {
        ro::Sprite sprite;
        ro::Animation animation;
        std::map<std::size_t, ro::RasterImage> frames;
    };
    std::map<std::string, std::optional<HeadArt>> head_art;
    // Status icon pictures by EFST type (data/texture/effect/<icon>, TGA);
    // an empty image when the file is missing.
    std::map<std::uint16_t, ro::RasterImage> status_pictures;
    std::optional<std::uint16_t> dragged_skill;
    int hotkey_test_step = 0;
    double hotkey_test_next = 0;
    bool skill_scroll_done = false;
    int skill_hotkey_step = 0;
    double skill_hotkey_next = 0;
    double respawn_test_at = 0;
    AmountPrompt amount_prompt;
    double typed_ms = -1e18; // SDL_GetTicks of the player's last key or typed text (player_input::typing_now)
    InventoryWindow storage_window;
    unsigned storage_shown = ~0u;
    bool dragging_storage = false;
    // 1 setting up the hero's shop, 2 buying from someone's, 3 setting up
    // the hero's buying store, 4 selling to someone's buying store, 5 store
    // search results.
    std::vector<ro::protocol::StoreSearchHit> search_hits;
    bool store_search_clicked = false;
    // review full A4: the results shown have a next page ("下一頁"); kept here
    // because online->store_search_result is reset once the rows are shown.
    bool store_search_more = false;
    int vend_role = 0;
    std::uint32_t buystore_from = 0, buystore_id = 0;
    int buystore_test_step = 0, buystore_sell_step = 0;
    double buystore_sign_seen = 0;
    bool buystore_sign_clicked = false;
    NoticeWindow buystore_box;
    unsigned buystore_box_shown = ~0u;
    std::uint32_t vend_from = 0, vend_id = 0;
    std::optional<int> vend_price_row; // the setup row whose price to ask next
    int vend_test_step = 0, vend_buy_step = 0;
    double vend_sign_seen = 0;
    bool vend_sign_clicked = false;
    double vend_test_next = 0;
    NoticeWindow vend_box;
    unsigned vend_box_shown = ~0u;
    InventoryWindow cart_window;
    bool cart_wanted = options.cart_test != 0 || options.storage_cart_test != 0;
    unsigned cart_shown = ~0u;
    bool dragging_cart = false;
    // An item dragged out of the cart or the storage window (its index there).
    std::optional<std::uint16_t> dragged_cart_slot, dragged_storage_slot;
    int storage_cart_step = 0;
    double storage_cart_next = 0;
    int cart_test_step = 0;
    double cart_test_next = 0;
    int storage_test_step = 0;
    double storage_test_next = 0;
    ShopWindow shop;
    int shop_test_step = 0;
    double shop_test_next = 0;
    // The amount prompt's answer: drop that many, or put them in the cart.
    void confirm_amount();
    // review cr-1205 P1 / refactor-review P1: the item the amount prompt was
    // opened on, noted before the next packets (frame start); confirm_amount
    // sends nothing when that slot holds another item by then.
    void note_amount_item();
    [[nodiscard]] const std::map<std::uint16_t, ro::protocol::InventoryItem>* amount_items() const;
    unsigned amount_noted = 0; // AmountPrompt::serial() of amount_item
    std::optional<ro::protocol::InventoryItem> amount_item;
    // The shop's main button: send the whole cart.
    void shop_confirm();
    unsigned hero_look_shown = 0;
    unsigned equip_doll_shown = 0; // the hero look the equipment window's character was drawn from
    bool equip_doll_drawn = false;
    std::size_t equip_doll_frame = 0;
    // An inventory item being dragged: released outside every window it
    // is dropped on the ground.
    std::optional<std::uint16_t> dragged_item;
    // review cr-1205 P1: the item id in that bag slot when the drag began.
    std::uint32_t dragged_item_id = 0;
    float drag_from_x = 0, drag_from_y = 0;
    bool equip_test_on = false, equip_test_off = false, drop_test_done = false;
    double equip_test_next = 0;
    NpcWindow npc_window;
    double npc_quiet_since = 0; // when the window last had a text or a button
    std::uint32_t npc_raised_prompts = 0; // render_windows.cpp: the dialog was raised for this prompt
    TwroText twro_text; // twro_text.tsv: twRO Chinese names and dialogue
    std::optional<bool> twro_loaded; // read once, for every session of this run
    bool npc_test_started = false;
    std::size_t npc_test_choice = 0;
    std::size_t npc_test_input = 0;
    double npc_test_wait = 0;
    // Answers to the dialog window: the button, a menu choice, Esc.
    void npc_button();
    void npc_cancel();
    // npc-links: a click on link `index` of the NPC window (NpcBox.js):
    // NAVI routes there, ITEM opens the item information, URL copies the
    // address (never opens a browser).
    void npc_link(int index);
    // A typed line: "/w name text" whispers, anything else is said aloud.
    void send_typed(const std::string& line);
    // Commands the windows queued from this frame's clicks (a confirmed
    // /leave, a context menu entry). Sent from frame() between
    // handle_events() and the draw calls: drawing never sends packets.
    void send_window_commands();
    SkillWindow skill_window;
    unsigned skills_shown = ~0u;
    bool skill_tab_done = false, skill_toggle_done = false;
    std::uint32_t skill_tree_job = ~0u; // the job whose tree pages the skill window has
    unsigned skill_tree_skills = ~0u;   // the skill list its "other" page was made from
    bool skill_up_done = false, skill_use_done = false, skill_aim_done = false;
    std::size_t skill_ground_at = 0; // --skill-ground-test: read position in the option
    double skill_ground_next = 0;
    // A skill picked in the window that still needs a target click.
    struct Aim {
        std::uint16_t skill = 0;
        bool ground = false;
        std::string name;
        std::uint16_t level = 0; // entity-fx: an item skill's level (ZC_AUTORUN_SKILL)
        std::uint16_t range = 0; // and its range; it need not be a learned skill
    };
    std::optional<Aim> aiming;
    // Where the skill of an item goes that a plugin has used (use_item with a target or a cell): it is not left to the
    // mouse. The server's ZC_AUTORUN_SKILL answers within a moment, or not at all.
    struct ItemAim {
        std::uint32_t unit = 0;
        std::optional<ro::GridPoint> cell;
        double until_ms = 0;
    };
    std::optional<ItemAim> item_aim;
    std::map<std::string, ro::TextureImage> skill_icons;
    const ro::TextureImage* skill_icon(const std::string& aegis);
    // Double-click on a skill row: self skills go off at once, the
    // others wait for a click on a unit or the ground.
    void start_skill(std::uint16_t id);
    // F1..F9 and the other rows' keys (ui-polish): use what the slot
    // holds (an item from the bag, or a skill). Returns false for an empty slot.
    bool use_hotkey(int slot);
    StatusWindow status_window;
    // Window positions in the preferences (preferences.hpp), by
    // roBrowserLegacy component name where there is one.
    std::vector<WindowSlot> window_slots{
        {"Inventory", &inventory.x, &inventory.y},
        {"WinStats", &status_window.place.x, &status_window.place.y},
        {"SkillList", &skill_window.place.x, &skill_window.place.y},
        {"Equipment", &equip_window.place.x, &equip_window.place.y},
        {"Party", &party_window.place.x, &party_window.place.y},
        {"Friends", &friend_window.place.x, &friend_window.place.y},
        {"Guild", &guild_window.place.x, &guild_window.place.y},
        {"CartItems", &cart_window.x, &cart_window.y},
        {"Storage", &storage_window.x, &storage_window.y},
    };
    // ui-polish: which windows were open (_preferences.show), the bar's
    // rows (ShortCut size), the bag tab and the BasicInfo menu.
    std::vector<ui_polish::ShownWindow> shown_windows{
        {"Inventory", &inventory.visible},       {"WinStats", &status_window.place.visible},
        {"SkillList", &skill_window.place.visible}, {"Equipment", &equip_window.place.visible},
        {"Party", &party_window.place.visible},  {"Friends", &friend_window.place.visible},
        {"Guild", &guild_window.place.visible},
    };
    void save_prefs();
    // hotkeys (client_hotkeys.cpp): the shortcuts handled by their
    // ShortCutControls.js name (ShortCuts, BasicInfo, ChatSize, WorldMap,
    // Macro1..10, Flag1..9, ScreenShot); true when used.
    bool hotkey_by_name(std::size_t index);
    void toggle_basic_info();
    // ScreenShot.js (Alt+P): taken in present(), before the buffer swap.
    bool screenshot_pending = false;
    void take_screenshot();
    float drag_dx = 0, drag_dy = 0, mouse_x = 0, mouse_y = 0;
    // mouse-walk: hold to walk, smooth camera, --walk-test / --walk-trace (mouse_walk.hpp).
    mouse_walk::HoldWalk hold_walk;
    mouse_walk::WalkTest walk_test;
    mouse_walk::CameraFollow camera_follow;
    Vec3 camera_target{};
    // hd2d (camera_rig.hpp): the HD-2D camera, used only while one of its
    // options is on; otherwise the camera is set exactly as before.
    // `classic_aim` is the classic follow's aim this frame (with quake);
    // dt_ms < 0: the pose without moving (begin_frame).
    camera_rig::Rig camera_rig;
    std::uint32_t camera_map_serial = 0;
    std::string camera_map_name;
    void aim_camera(Vec3 classic_aim, double dt_ms);
    [[nodiscard]] Vec3 view_focus() const; // the depth of field and the see-through walls: the hero
    // hd2d (311-hd2d.md §3.2): the close-up pitch and screen drop picked by
    // camera_rig::clear_close_up_pitch / fit_drop for this dialog pose (worked out
    // again only when one of these changes), and the points the occluder
    // fade keeps in sight while the close-up is on (empty: the hero only).
    struct CloseUpSight {
        std::array<float, 10> key{};
        bool valid = false;
        float pitch = 0, drop = 0;
    } close_up_sight;
    std::vector<Vec3> close_up_targets;
    GpuTimer gpu_timer; // hd2d: --gpu-timing
    FrameLog frame_log; // --frame-log
    std::ofstream resource_log; // --resource-log (client_resources.cpp)
    std::uint64_t resource_log_next = 0;
    double post_bench_from_ms = -1; // hd2d phase 2: --post-bench
    // MapEngine.js walkIntervalProcess: ask to walk towards the cell under
    // the window pixel (mx, my), if any (mouse_walk::walk_goal).
    void walk_to_cursor(float mx, float my, int w, int h);
    void turn_to_cursor(float mx, float my, int w, int h); // sit-turn (look_to.hpp)
    const ro::RasterImage monster_marker = marker({220, 60, 60, 255}), npc_marker = marker({240, 200, 40, 255}),
               other_marker = marker({160, 160, 160, 255});

    // Sprite size and origin as drawn, in sprite pixels.
    struct Drawn {
        int origin_x, origin_y;
        unsigned width, height;
    };
    // Screen rectangles of the units drawn last frame, for clicking
    // (target-snap: world/target_snap.hpp Box, built from the standing frame).
    using Hit = target_snap::Box;
    std::vector<Hit> hits;
    target_snap::IdleFrames idle_frames; // target-snap: standing frame per unit
    // The standing frame of a doll for its click box (render_world.cpp).
    Drawn idle_frame(const ro::ResolvedAppearance& art, const Character& who, bool player_body, std::uint32_t unit, const DollPictures::Doll* shared = nullptr);
    // target-snap: what a click at (x, y) takes now (the aim, /snap, /itemsnap).
    // aim: aim_kind() for the current skill / companion aim.
    [[nodiscard]] std::optional<target_snap::Choice> snap_choice(float x, float y, bool shift, target_snap::Aim aim);
    // target-snap: the aim's kind from the skill's (or companion skill's) target flags.
    [[nodiscard]] target_snap::Aim aim_kind(const std::optional<CompanionAim>& companion) const;
    // target-snap: the unit the aim would hit, for the lock-on arrow (0: none).
    std::uint32_t aim_preview = 0;
    std::optional<Hit> own_pet_hit; // social: the hero's pet, for its context menu
    // companion-menu: the hero's homunculus [0] and mercenary [1]; like the
    // pet, only for the right-click menu (never attack targets).
    std::optional<Hit> own_companion_hit[2];
    // Colour and opacity for a unit's state, after roBrowserLegacy
    // src/Renderer/Entity/EntityState.js: stone 0.1 grey, stone wait 0.3,
    // freeze (0, 0.4, 0.8); poison x (0.9, 0.4, 0.8), curse x (0.5, 0.15,
    // 0.1). Hidden units (hide, cloak, chase walk, invisible) are not drawn;
    // the hero stays at 40 % so the player can still see where they are
    // (this project's choice).
    using Tint = std::array<float, 4>;
    static constexpr std::uint32_t hidden_options = 0x2 | 0x4 | 0x40 | 0x4000; // hide, cloak, invisible, chase walk
    static Tint tint_of(std::uint16_t body, std::uint16_t health, std::uint32_t option, bool self);
    static void apply_tint(ro::RasterImage& image, const Tint& tint);
    // The body frame the last draw_doll drew (for its ACT sound).
    std::optional<ro::ResolvedAppearance::Sounded> drawn_body;
    // EntitySound.js: the last (action, frame, sound) played per unit.
    std::map<std::uint32_t, std::tuple<std::size_t, std::size_t, std::string, unsigned>> body_sounds;
    Drawn draw_doll(const ro::ResolvedAppearance& art, const Character& who, unsigned head_direction, bool player_body, const Tint& tint = Tint{1, 1, 1, 1}, bool still = false, std::uint32_t unit = 0, const DollPictures::Doll* shared = nullptr);
    DollPictures doll_pictures; // of the units that share a doll
    Drawn draw_marker(const ro::RasterImage& image, const Character& who);
    Drawn draw_unit_model(const unit_model::Prepared& model, const Character& who, const Tint& tint);
    // Name images, rendered once per text and colour.
    RecentCache<std::tuple<std::string, std::uint32_t, int>, ro::RasterImage> name_images; // trimmed between two passes
    const ro::RasterImage& name_image(const std::string& name, ro::Rgba color, int size = 13);
    // Eye-space point to window pixels; nothing when behind the camera.
    std::optional<std::array<float, 2>> to_screen(const std::array<float, 4>& eye, int width, int height);

    // Alt + click on the map orders a companion (roBrowserLegacy MapControl.js:
    // the AI gets "3,<GID>" to attack a unit or "1,<x>,<y>" to move there).
    bool test_alt_click = false; // --ui-test "alt" steps (synthetic clicks carry no key state)
    void companion_order(CompanionData::Who who, std::uint32_t unit, std::optional<ro::GridPoint> cell);
    bool running = true, rotating = false, walk_requested = false;
    double dead_ms = 0, ms_since_last = 0, auto_click_cooldown = 0, sit_test_ms = 0;
    int sit_presses = 0;
    Uint64 last = 0; // set just before the first frame (init())
    // review full A9: the FPS limit's next frame time (was a function static).
    // frame_pace.hpp: how often this window's game goes on and is drawn.
    WindowView window_view;
    frame_pace::View seen_as = frame_pace::View::played;
    frame_pace::Rates rates;
    frame_pace::Beat pass_beat, picture_beat;
    frame_pace::SyncWatch sync_watch;
    bool swap_waits = false; // the driver took "wait for the screen"
    bool drawn = true;       // this pass
    double skipped_ms = 0;   // of the passes since the last picture, for the map's clock
    // review client#21: a reconnect could not load its map; frame() stops.
    bool session_failed = false;
    double title_timer = 0;
    int frames = 0, frame_count = 0;
    double fps_shown = 0;

    // Frame state: locals of the frame loop that a later phase reads.
    // Billboards far to near so their transparent edges blend.
    struct Billboard {
        float depth;
        const Character* who;
        const ro::ResolvedAppearance* art;
        const ro::RasterImage* image;
        unsigned head_direction;
        bool player_body;
        std::string name;
        ro::Rgba name_color;
        std::int64_t hp, max_hp; // max_hp <= 0: no bar
        bool self;
        std::uint32_t id; // 0 for units that cannot be clicked
        bool monster;
        bool item = false;
        bool npc = false;
        const unit_model::Prepared* model = nullptr; // 318-gr2.md: drawn instead of art / image
        std::uint32_t element_of = 0; // monster ID for the element icon (mob_elements.hpp), 0: none
        const DollPictures::Doll* shared = nullptr; // art's owner, when other units have the same: its pictures are kept
    };
    mob_elements::Table mob_element_table; // mob_element_db.tsv
    const ro::RasterImage& element_icon(mob_elements::Element element); // cached per scale
    std::map<int, ro::RasterImage> element_icons;
    float element_icon_scale = 0;
    // Pushcarts: each trails its owner as roBrowserLegacy's cart entity
    // does (cart_follow.hpp: Entity.setCart, EntityWalk.js).
    struct CartDraw {
        float depth, x, z;
        const ro::RasterImage* image;
        float lift = 0;   // a falcon, above the ground
        float shadow = 0; // a warg, in shadows of a body
        float pull = 0;   // nearer the camera, so that the ground does not cut off its paws
    };
    // cart_follow.hpp: owner, its ID, cart picture (Entity.js setCart:
    // 0 for a Super Novice, else the EFST_ON_PUSH_CART type or the
    // CART1-5 option bits), mounted.
    struct CartOwner {
        const Character* who;
        std::uint32_t id;
        int picture;
        bool mounted;
    };
    int width = 0, height = 0; // window size in logical pixels
    int pixel_w = 0, pixel_h = 0;     // window size in real pixels (dpi-scale)
    float quake = 0;
    double ms = 0; // this frame's time step
    double anim_ms = 0; // ms capped for what only animates (frame_step.hpp, review client#11)
    std::vector<Billboard> billboards;
    std::string hero_name;
    std::int64_t hero_hp = 0, hero_max_hp = 0;
    const ro::Rgba white{255, 255, 255, 255}, npc_color{150, 220, 255, 255}, monster_color{255, 190, 190, 255};
    std::vector<CartDraw> cart_draws;
    std::vector<CartOwner> cart_owners;
    std::size_t carts_drawn = 0;
    std::vector<int> heights;
    // float57: a dying unit's labels keep the height it had alive (world/head_anchor.hpp).
    head_anchor::Held held_heights;
    std::map<std::uint32_t, std::array<float, 2>> heads;
    struct LabelStack {
        int head = 0;     // sprite pixels over the feet
        float pixels = 0; // on the screen, above that
    };
    // Where the pictures of the numbers lie in their one texture (render_numbers.cpp).
    struct NumberArt {
        struct Piece {
            std::array<float, 4> uv{}; // left, top, right, bottom
            float left = 0, top = 0, width = 0, height = 0; // sprite pixels from the anchor, top upward
        };
        std::vector<Piece> digits, burst, lucky; // digits lie round their own middle
        std::optional<Piece> miss;
        ro::TextureImage sheet; // kept: every map has a renderer of its own, which knows no picture yet
    };
    std::optional<NumberArt> number_art; // made on first use
    std::map<std::uint32_t, LabelStack> label_stacks; // players: a falcon hangs above them (collect_companions)
    std::map<std::uint32_t, std::array<float, 2>> hidden_sign_heads; // hidden NPCs with a waiting room: only its sign shows
    // Unit ID -> where its emotion bubble hangs (world/emotion_anchor.hpp).
    std::map<std::uint32_t, std::array<float, 2>> emotion_spots;
    float depth_of(const Character& who);
    void draw_cart(float depth = std::numeric_limits<float>::infinity());
    LockOnArrow lock_on; // ui-finish
    // agent: null without a plugin host. The last member: it lets go of the Online before that goes.
    std::shared_ptr<GameApi> game_api;
};

} // namespace client
