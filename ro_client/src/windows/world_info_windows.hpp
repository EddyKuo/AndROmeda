#pragma once

#include "windows/achievement_window.hpp"
#include "windows/command_menu.hpp"
#include "windows/drop_window.hpp"
#include "windows/gps.hpp"
#include "windows/info_windows.hpp"
#include "windows/mob_drops.hpp"
#include "windows/navigation.hpp"
#include "windows/quest_window.hpp"
#include "ui/window_context.hpp"
#include "windows/world_info_db.hpp"
#include "windows/world_map_window.hpp"

#include "ro/gat.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <cstdint>
#include <filesystem>
#include <functional>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// The world map, navigation, achievements, bank, attendance, clan,
// reputation, Sense, PvP ranking, Gold PC timer, macro detector and quest
// helper windows (ui-world-info), kept apart from GameWindows so that class
// only forwards to this one (game_windows.cpp, lines marked "world_info").
class WorldInfoWindows {
public:
    WorldInfoDb db;
    MobDropDb drops; // mob_drops.tsv (tools/datagen/build_mob_drops.py)
    Navigator navi;
    // gps: drives navi by itself (gps.hpp; app/client_gps.cpp runs it).
    Gps gps;
    // Player names for the macro detector picker (main.cpp sets it).
    std::function<std::string(std::uint32_t)> unit_name;
    std::string hero_name; // for "/cl" (CZ_CLAN_CHAT carries "name : text")

    // Reads world_info.tsv (tools/datagen/build_world_info.py); missing is fine.
    void load(const std::filesystem::path& file);
    // Chat lines the windows want sent as typed (the world map's "@warp").
    std::vector<std::string> take_commands() { return std::exchange(commands_, {}); }
    // A command menu pick that needs an argument: the text for the chat box.
    std::optional<std::string> take_prefill() { return std::exchange(prefill_, std::nullopt); }
    // Where the hero is, each frame before draw (main.cpp).
    void set_hero(const std::string& map, ro::GridPoint cell);
    // The cells of the walk to the current navigation step on this map, for
    // the minimap (empty when navigation is off or the route is elsewhere).
    const std::vector<ro::GridPoint>& route_on_map(const ro::GatMap& gat);
    // The current step's goal on this map (the portal / NPC / target cell).
    [[nodiscard]] std::optional<ro::GridPoint> route_goal() const;
    // An NPC dialog line: returns it without the <NAVI> / <ITEM> tags and
    // keeps its navigation links for the Navigation window.
    std::string npc_line(const std::string& line);
    // npc-links: a <NAVI> link clicked in the NPC window (NpcBox.js ->
    // Navigation.setNaviInfo): shows the Navigation window and routes to
    // map x,y. The same target again while the window is open hides it
    // (NpcBox.js: Navigation.uid === naviInfo). Returns whether a route runs.
    bool navigate_link(const std::string& map, int x, int y, const std::string& display);

    // "/navi", "/worldmap", "/achievement", "/bank", "/clan", "/cl", ...
    bool command(const std::string& line, std::string& reply);
    bool key(SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return nav_.typing() || bank_.typing() || answer_.typing() || drop_.typing(); }
    void text_input(const std::string& utf8);
    bool mouse_down(float x, float y, int clicks, const WindowContext& ctx);
    // A right click on a map of the world map: its drops.
    bool right_down(float x, float y);
    // The item drawn there, for its hover box and information (GameWindows::item_at).
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float x, float y) const;
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    bool wheel(float x, float y, float dy);
    [[nodiscard]] bool contains(float x, float y) const;
    // The world_info windows only, without the buttons left of the minimap
    // (the window stack's world_info group, game_windows_stack.cpp).
    [[nodiscard]] bool windows_contain(float x, float y) const;
    // The GPS / 取消 / 指令 buttons: GameWindows::mouse_down calls this after
    // every window group, so a window over them takes the click.
    bool buttons_mouse_down(float x, float y, const WindowContext& ctx);
    // gps: the GPS button in the column left of the minimap
    // (minimap_column.hpp), under the windows (module draw_under).
    void draw_under(const WindowContext& ctx, const std::function<void(const ro::RasterImage&, float, float)>& put);
    void set_screen_width(int screen_w) { screen_w_ = screen_w; }
    // minimap-markers: the NPC button under 指令 shows npcs_shown (GameWindows
    // copies ClientSettings::minimap_npcs here before draw_under);
    // take_npc_click() is true once after a click on it.
    bool npcs_shown = true;
    [[nodiscard]] bool take_npc_click() { return std::exchange(npc_clicked_, false); }
    // The GPS button (four states, see gps_button in the .cpp): without a
    // route it opens the navigation window (find); with one it starts or
    // resumes GPS; while GPS runs it pauses (the route stays). Also "/gps".
    void gps_button(double now_ms);
    // 取消: stops GPS and clears the navigation route (the 取消 button next
    // to GPS, "/gps stop").
    void stop_gps_and_route();
    [[nodiscard]] bool gps_armed() const { return gps_armed_; }
    // quest / quest_db: the quest window's selection, for the quest helper.
    void draw(const WindowContext& ctx, const QuestDb& quest_db, std::uint32_t quest,
              const std::function<void(const ro::RasterImage&, float, float)>& put);

    // --ui-test helpers (game_windows.cpp): window names "worldmap", "navi",
    // "achievement", "bank", "attendance", "clan", "reputation", "sense",
    // "goldpc", "captcha", "captchapreview", "captchaselect", "questhelp", "drops".
    [[nodiscard]] bool knows(const std::string& name) const;
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;
    void open(const std::string& name);
    void enter();
    void backspace();

private:
    std::vector<std::string> commands_;
    bool drop_placed_ = false;
    std::uint32_t looked_at_ = 0; // DropWindow::item of the last frame
    std::optional<std::string> prefill_;
    enum Id {
        world_id,
        nav_id,
        ach_id,
        bank_id,
        attend_id,
        clan_id,
        repute_id,
        sense_id,
        goldpc_id,
        answer_id,
        preview_id,
        select_id,
        helper_id,
        cmd_id,
        drop_id,
        count
    };
    ui::Panel& panel(int id);
    [[nodiscard]] const ui::Panel& panel(int id) const { return const_cast<WorldInfoWindows*>(this)->panel(id); }
    void raise(int id);
    void show(int id, bool visible);
    void toggle(int id);
    void close(int id);
    void stop_typing();
    bool key_shortcut(SDL_Keycode key, bool alt, bool ctrl);
    void navigate(const std::string& map, int x, int y, bool services, const std::string& display);
    void on_hot(int id, const ui::Hot& hot, const WindowContext& ctx);
    void follow_server(const WindowContext& ctx);

    WorldMapWindow world_;
    NavigationWindow nav_;
    AchievementWindow ach_;
    BankWindow bank_;
    AttendanceWindow attend_;
    ClanWindow clan_;
    ReputationWindow repute_;
    SenseWindow sense_;
    GoldPcWindow goldpc_;
    CaptchaAnswerWindow answer_;
    CaptchaPreviewWindow preview_;
    CaptchaSelectorWindow select_;
    QuestHelperWindow helper_;
    CommandMenu cmd_;
    DropWindow drop_;
    // Not windows: the PvP ranking / timer and the achievement banner.
    ui::Panel pvp_, banner_;
    ui::Panel gps_panel_; // gps: the GPS button (action 1) and, left of it while there is a route, 取消 (action 2)
    ui::Panel cmd_panel_; // the 指令 button under the GPS one (action 1)
    ui::Panel npc_panel_; // minimap-markers: the NPC button under 指令 (action 1)
    bool npc_lit_ = false, npc_clicked_ = false;
    bool gps_armed_ = false, gps_lit_ = false, gps_cancel_ = false, cmd_lit_ = false;
    unsigned pvp_drawn_ = ~0u;
    int pvp_second_ = -1;
    double banner_until_ = -1;

    std::vector<int> order_{world_id, nav_id, ach_id, bank_id, attend_id, clan_id, repute_id, sense_id, goldpc_id,
                            helper_id, select_id, preview_id, answer_id, cmd_id, drop_id};
    WorldInfoData* data_ = nullptr; // from the last draw (commands have no context)
    std::optional<WindowContext> last_ctx_;
    std::string hero_map_;
    ro::GridPoint hero_{};
    int screen_w_ = 1024, screen_h_ = 768;
    // Server state already acted on.
    unsigned seen_bank_ = 0, seen_ui_ = 0, seen_attend_ = 0, seen_sense_ = 0, seen_goldpc_ = 0, seen_navi_ = 0,
             seen_captcha_ = 0;
    std::size_t preview_bytes_ = 0;
};
