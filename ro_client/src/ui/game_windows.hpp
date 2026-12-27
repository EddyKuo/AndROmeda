#pragma once

#include "app/client_module.hpp" // refactor stage C
#include "windows/companion_windows.hpp"
#include "windows/equip_misc_windows.hpp"
#include "windows/homun_window.hpp"
#include "ui/hotkeys.hpp"
#include "windows/item_pick_window.hpp"
#include "app/key_bindings.hpp"
#include "windows/mail_refine_windows.hpp"
#include "windows/partials_windows.hpp"
#include "windows/shop_enchant_windows.hpp"
#include "windows/shops_inv_windows.hpp"
#include "windows/social_windows.hpp"
#include "windows/pet_window.hpp"
#include "windows/quest_window.hpp"
#include "windows/settings_window.hpp"
#include "render/graphics_option.hpp"
#include "ui/shortcut_window.hpp"
#include "ui/ui_polish.hpp"
#include "ui/window_context.hpp"
#include "windows/world_info_windows.hpp"
#include "windows/memorial_window.hpp" // memorial
#include "windows/bg_queue_window.hpp" // bg_queue
#include "windows/plugin_ui_window.hpp" // plugins

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <deque>
#include <filesystem>
#include <functional>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

// The windows added for quests, pets, the homunculus, the mercenary, the item
// selection dialogs, settings, emotions and the command list, with their
// shortcuts, chat commands and mouse handling in one place so main.cpp only
// forwards events (see the calls marked "game_windows" there).
class GameWindows {
public:
    QuestDb quest_db;
    ClientSettings settings;
    // Custom shortcuts (key_bindings.hpp); applying them bumps settings.version.
    KeyBindings bindings;
    // hotkeys: the ShortCuts window (Alt+M) and its macros (Alt+1..Alt+0);
    // an edited macro bumps settings.version (saved as _MACRO_CMD.Num_N).
    hotkeys::MacroWindow macro_window;
    void toggle_macros(WindowData* data) { toggle(macro_id, data); }

    // Before the key handlers: replaces a custom shortcut combination by the
    // initial one (KeyBindings::translate); false: ignore the key. Leaves the
    // key alone while a name box or the shortcut window takes keys.
    // matched: the shortcut found (hotkeys: client_hotkeys.cpp handles some by name).
    bool translate_key(SDL_Keycode& key, SDL_Keymod& mod, std::optional<std::size_t>* matched = nullptr) const;
    // The windows' positions, for the preferences file (preferences.hpp).
    std::vector<std::pair<std::string, ui::Placement*>> placements();
    // RODEX mail and the refine UI (mail_refine_windows.hpp); also takes bag
    // double-clicks while writing a mail or refining.
    MailRefineWindows mail_refine;
    // Escape menu, equipment view / switch / compare / preview, skill
    // description, chat settings, making lists, books (equip_misc_windows.hpp).
    EquipMiscWindows equip_misc;
    // Cash shop, roulette, enchant / grade / reform, Laphine, carts, vending
    // report and the guild dialog (shop_enchant_windows.hpp).
    ShopEnchantWindows shop_enchant;
    // World map, navigation, achievements, bank, clan, ... (world_info_windows.hpp).
    WorldInfoWindows world_info;
    // GraphicsOption window (graphics_option.hpp; entity-fx).
    GraphicsOptionWindow graphics;
    // Memorial Dungeon window (memorial_window.hpp; memorial).
    MemorialWindow memorial;
    // Battleground queue window (bg_queue_window.hpp; bg_queue).
    BgQueueWindow bg_queue;
    // The plugin window, the plugins' panels and map marks (plugin_ui_window.hpp; plugins).
    PluginUi plugin_ui;
    // Announce bar, item obtain box, map name, item information, whisper
    // boxes, Private Airship, prompts, forging materials, slot machine
    // (partials_windows.hpp).
    PartialsWindows partials;
    // Market / barter / point shops, inventory expansion, material list
    // (shops_inv_windows.hpp; shops_inv).
    ShopsInvWindows shops_inv;
    // Context menus, party setup / member frames, chat room creation,
    // titles and guild info (social_windows.hpp).
    SocialWindows social;
    // A command confirmed in a prompt, to run again through send_typed (main.cpp).
    std::optional<std::string> take_replay() { return partials.take_replay(); }
    // Drawn before main.cpp's own windows (status, skills, bag, ...): the
    // cash shop / roulette buttons (CashShopIcon is an ordinary component in
    // roBrowserLegacy, under the windows opened after it).
    void draw_under(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);
    // main.cpp: whether a point is on one of its own windows (the buttons
    // drawn under them take no clicks there).
    std::function<bool(float, float)> covered_by_main;
    // ui-finish (window_stack.hpp): the top window group of all under a
    // point (set by ClientApp); mouse_down and wheel only act when it is one
    // of these groups. Unset: the old fixed order.
    std::function<std::optional<std::string>(float, float)> top_window;
    // ui-finish: the stack keys of these groups ("game_windows" for the
    // panels, then each drawing module, bottom first) and whether a point is
    // on one of them (shop_enchant without its buttons, which sit under
    // every window). game_windows_stack.cpp.
    [[nodiscard]] static std::vector<std::string> layer_keys();
    [[nodiscard]] static bool owns_layer(std::string_view key);
    [[nodiscard]] bool layer_contains(std::string_view key, float x, float y) const;
    // The item a group's top window shows under a point (hover box and
    // right click, client_items.cpp).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(std::string_view key, float x, float y) const;

    // --- ui-polish (ui_polish_windows.cpp) ---
    // BasicInfo's menu buttons, under main.cpp's basic information box
    // (basic_info_box, set by main.cpp; w 0: not shown).
    BasicInfoMenu basic_menu;
    ui::Rect basic_info_box{};
    // Plays data/wav/<name> (main.cpp: the whisper alarm).
    std::function<void(const std::string&)> play_sound;
    // A bag item released at (x, y): the mail, refine, switch, enchant /
    // grade / reform / Laphine and forging windows take it as their onDrop
    // does. True when the point is on one of these windows (the item does
    // not go on the ground then).
    bool bag_drop(std::uint16_t index, float x, float y, const WindowContext& ctx);
    // Window.<name>.show for the windows in placements().
    std::vector<ui_polish::ShownWindow> shown_windows();

    // Reads quest_db.tsv (tools/datagen/build_quest_db.py); missing is fine.
    void load_quest_db(const std::filesystem::path& file);

    // A typed chat line: "/quest", "/bgm", ... Returns true when handled;
    // reply is a line for the chat box (may stay empty).
    bool command(const std::string& line, WindowData* data, std::string& reply);
    // Key presses: shortcuts, Escape for the top window, keys for a focused
    // name box. Returns true when used.
    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    // The pet / homunculus name boxes, then module_order().typing (refactor stage C).
    [[nodiscard]] bool typing() const;
    void text_input(const std::string& utf8);
    // Left button. Returns true when the click was on one of these windows.
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    // bugfix 3: the window size in logical pixels (dpi-scale), each frame
    // before drawing; the cash shop / roulette and mail buttons sit at
    // screen_w - 260 (cash_shop_window.cpp, mail_refine_windows.cpp).
    void set_screen_size(int screen_w, int screen_h);
    bool wheel(float x, float y, float dy);
    // Whether a screen point is on one of these windows (hover checks).
    [[nodiscard]] bool contains(float x, float y) const;

    // A companion skill, attack / move order or pet capture waiting for a
    // click on a unit or the ground (companion_windows.hpp). main.cpp hands
    // the click over with aim_unit / aim_cell; Escape cancels.
    [[nodiscard]] std::optional<CompanionAim> aiming(const WindowContext& ctx) const;
    void aim_unit(std::uint32_t gid, const WindowContext& ctx);
    void aim_cell(ro::GridPoint cell, const WindowContext& ctx);
    void cancel_aim(const WindowContext& ctx);

    // Rebuilds what changed and hands each visible window to put (top last).
    void draw(const WindowContext& ctx, std::uint32_t now_s,
              const std::function<void(const ro::RasterImage&, float, float)>& put);

    // --ui-test: a script of steps separated by ';' (see game_windows.cpp).
    void set_test_script(const std::string& script);
    struct TestStep {
        enum class Kind { none, say, click, use, shot, quit, target, cursor, cast } kind = Kind::none; // cursor: "cursor N"
        // skill-flow: "cast ID self|monster|cell DX DY" uses learned skill ID on the hero, the
        // nearest monster or the cell at the hero + (DX, DY) (item = ID, text = the target).
        std::string text;               // say: the line; shot: the file
        std::array<float, 2> at{};      // click
        int clicks = 1;
        std::uint32_t item = 0;         // use: item ID to double-click in the bag
        // target: click the nearest monster (text "monster"), or the cell
        // at the hero + (dx, dy) (text "cell"), with Alt for "alt" steps.
        std::array<int, 2> offset{};
        bool alt = false, right = false;
        bool hover = false; // cursor: "hover WHAT": only move the mouse there
    };
    // The step due at now_ms, if any (one per frame).
    std::optional<TestStep> next_test_step(double now_ms);

private:
    enum Id {
        quest_id,
        pet_id,
        homun_id,
        merc_id,
        pick_id,
        options_id,
        emotion_id,
        help_id,
        shortcut_id,
        homun_skill_id,
        merc_skill_id,
        capture_id,
        evolve_id,
        macro_id, // hotkeys
        count
    };
    ui::Panel& panel(int id);
    void toggle(int id, WindowData* data);
    void raise(int id);
    void on_hot(int id, const ui::Hot& hot, int clicks, const WindowContext& ctx);
    // ui-polish (ui_polish_windows.cpp).
    bool polish_mouse_down(float x, float y, const WindowContext& ctx);
    void polish_after_click(const WindowContext& ctx);
    // refactor stage C: what mouse_down did after a click the social or
    // equip_misc windows took (their requests to open other windows).
    void after_social_click(const WindowContext& ctx);
    // HomunState Alt+T / MercState Ctrl+T and the companion menu's
    // Assist / Stand By (verify-companions.md, companion-menu.md).
    void toggle_companion_ai(bool homun, const WindowContext& ctx);
    void after_equip_misc_click(const WindowContext& ctx);
    // ui-finish (game_windows_stack.cpp): these groups' keys top first (the
    // stack's order; the old order before the stack is set up), and the
    // click on GameWindows' own panels.
    [[nodiscard]] std::vector<std::string> layers_top_first() const;
    bool panels_mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    friend struct client::ModuleAccess; // client_modules.cpp
    void polish_draw(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);
    bool hint_filter_installed_ = false;

    QuestWindow quest_;
    PetWindow pet_;
    HomunWindow homun_;
    MercWindow merc_;
    ItemPickWindow pick_;
    SettingsWindow options_;
    EmotionMenu emotion_;
    CommandHelp help_;
    ShortcutWindow shortcuts_;
    CompanionSkillWindow homun_skill_{CompanionData::homun};
    CompanionSkillWindow merc_skill_{CompanionData::merc};
    CaptureWindow capture_;
    PetEvolutionWindow evolve_;
    std::optional<CompanionAim> aim_;
    unsigned capture_seen_ = 0;
    std::vector<int> order_{quest_id, pet_id, homun_id, merc_id, options_id, emotion_id, help_id, shortcut_id,
                            homun_skill_id, merc_skill_id, capture_id, evolve_id, macro_id, pick_id};

    std::optional<WindowContext> last_ctx_; // equip_misc: for chat commands
    std::deque<std::string> script_;
    double script_at_ = -1;
    double click_wait_ = -1;
};
