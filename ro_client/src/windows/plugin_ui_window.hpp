#pragma once

#include "game_api/host_api.hpp"
#include "plugins/plugin_overlay.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <SDL3/SDL_keycode.h>

#include <array>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// The player's side of the plugin platform (docs/2-dev/26-agent/262-client-plugin-platform.md §3): the
// 外掛 window (which plugins there are, start / pause / stop, what each may do, how much it may spend,
// the question before it plays by itself), the panels the plugins fill (266 §16) and the button left of
// the minimap. Without a host (WindowContext::plugins null) there is no button, no window, no mark.
//
// With permissions and limits from a settings file (PluginHost::settings_source()) there is no 外掛 window: the
// button and /plugin show or hide the plugin's own panel. The client draws a strip at the top of it with what
// the plugin cannot tell or do itself: why it is paused, and 繼續. Without a panel (not connected, stopped,
// failed) a small one with only that strip takes its place. A question for the player is a small box.
//
// Drawing only reads the host. Everything that changes something happens in a click, a key or a chat line.
class PluginUi {
public:
    using Put = std::function<void(const ro::RasterImage&, float, float)>;
    PluginUi() { manager_.place.x = 360, manager_.place.y = 60; } // beside the plugins' panels, not over them
    enum Action {
        select = 1, tab, start, stop, pause, show_panels, emergency, allow, refuse, attach, permission, read_all,
        risk_yes, risk_no, limit_field, limit_save, scroll_up, scroll_down, // the 外掛 window
        control, option,                                                    // a plugin's panel (arg: see PanelWindow)
    };
    enum Tab { status_tab, permission_tab, limit_tab };

    // "/plugin [list | start ID | pause ID | restart ID | stop [ID] | attach ID | panel]", then the plugins' own commands.
    // "/plugin stop" without an ID is the emergency stop. True when used.
    bool command(const std::string& line, std::string& reply);
    bool key(SDL_Keycode key);
    [[nodiscard]] bool typing() const { return field_ >= 0; }
    void text_input(const std::string& utf8);
    // The windows and the button; windows_contain: the windows only (game_windows_stack.cpp), because the
    // button is under every window and takes its click after them (buttons_mouse_down).
    [[nodiscard]] bool contains(float x, float y) const { return windows_contain(x, y) || (host_ && button_.contains(x, y)); }
    [[nodiscard]] bool windows_contain(float x, float y) const;
    bool mouse_down(float x, float y, const WindowContext& ctx);
    bool buttons_mouse_down(float x, float y);
    void mouse_up();
    void mouse_move(float x, float y, int screen_w, int screen_h);
    bool wheel(float x, float y, float dy);
    // Reads the host (at most every 100 ms) and draws the button, before the client's windows.
    void draw_under(const WindowContext& ctx, double now_ms, const Put& put);
    void draw(const WindowContext& ctx, const Put& put);
    void set_screen_width(int screen_w) { screen_w_ = screen_w; }
    // The event being handled comes from a program (--control), not from the player's hands: it may stop and take
    // away, never allow, permit or raise a limit. --control-may-grant (tests) leaves this off.
    void set_scripted(bool on) { scripted_ = on; }
    [[nodiscard]] bool scripted() const { return scripted_; }

    // What plugins mark on the map (render_world.cpp), as of the last draw_under().
    [[nodiscard]] const std::vector<client::plugins::Mark>& marks() const { return marks_; }

    [[nodiscard]] ui::Placement& place() { return manager_.place; } // kept in the preferences
    // --ui-test and the tests: "plugins" is the 外掛 window or the question box, "ID/PANEL" a plugin's panel, "ID/"
    // the small one that stands in for it.
    void open(const std::string& name);
    [[nodiscard]] const ui::Panel* find(const std::string& name) const;

private:
    struct PanelControl {
        std::string id, type, label, value; // value: the plugin's own, or what the player chose last
        std::vector<std::string> options;
    };
    // A row of 266 §16 cut into pieces of known height, so that the window can scroll piece by piece.
    struct Piece {
        enum class Kind { text, pair, bar, cells, controls, options } kind = Kind::text;
        std::string left, right, tone;
        double value = 0, max = 0;
        std::vector<std::string> cells;
        std::vector<int> controls; // indices
        bool header = false;
        [[nodiscard]] int height() const;
    };
    // What the client itself says at the top of a panel (settings file only).
    struct Strip {
        std::string text, button; // button: 開始 or 繼續, or none
        bool operator==(const Strip&) const = default;
    };
    struct PanelWindow {
        Strip strip;
        double strip_ms = 0; // since when it says so
        ui::Panel panel;
        client::game_api::Panel data;
        std::vector<PanelControl> controls;
        std::vector<Piece> pieces; // laid out when the data changed
        int scroll = 0, expanded = -1;
        bool dirty = true, live = false;
    };
    using PanelKey = std::pair<std::string, std::string>;

    void read_host(double now_ms);
    void changed() { next_read_ms_ = 0, dirty_ = true; }
    [[nodiscard]] const client::game_api::PluginRow* row(const std::string& id) const;
    [[nodiscard]] const client::game_api::PluginRow* selected() const { return row(selected_); }
    void draw_manager(const TextRenderer& text);
    void draw_question(const TextRenderer& text, const client::game_api::PluginRow& row, const std::vector<std::string>& question);
    void draw_status(const TextRenderer& text, const client::game_api::PluginRow& row, int y);
    void draw_permissions(const TextRenderer& text, const client::game_api::PluginRow& row, int y);
    void draw_limits(const TextRenderer& text, int y);
    void lay_out(const TextRenderer& text, PanelWindow& window) const;
    void draw_panel(const TextRenderer& text, PanelWindow& window) const;
    void on_hot(const ui::Hot& hot);
    void on_panel_hot(const PanelKey& key, const ui::Hot& hot);
    void raise(const PanelKey& key);
    void save_limits();
    // Paused for the limits or by the player: with the settings file a program does not undo that (warning_).
    bool held_from_program(const std::string& id);
    bool start_plugin(const std::string& id); // false: only the player's own hand may (warning_)
    // By the player's own hand: what the host has paused goes on, or the plugin's own 開始 would come to nothing.
    void resume_for(const client::game_api::PluginRow* row);
    void toggle(); // the button and /plugin
    [[nodiscard]] bool panel_only() const { return !source_.empty(); }
    [[nodiscard]] static Strip strip_of(const client::game_api::PluginRow& row, bool stands_in);
    [[nodiscard]] bool may_grant();
    void show_panels_of(const std::string& id);

    client::game_api::PluginHost* host_ = nullptr; // of the last draw_under()
    std::vector<client::game_api::PluginRow> rows_;
    client::game_api::Limits limits_;
    std::string source_;     // the settings file that holds permissions and limits; empty: they are set here
    std::string told_error_; // the last_error the panel already came up for (settings file only)
    std::vector<client::plugins::Mark> marks_;
    std::map<PanelKey, PanelWindow> panels_;
    double next_read_ms_ = 0;
    int screen_w_ = 1024;

    ui::Panel manager_, button_;
    std::vector<PanelKey> order_{PanelKey{}}; // the empty key is the 外掛 window; top last
    std::string selected_, risk_;             // risk_: the permission waiting for a second click
    std::array<std::string, 3> asked_;          // the question on screen: plugin ID, question ID and text
    double now_ms_ = 0, asked_ms_ = -1e12;      // of the last draw; since when asked_ is what it is
    bool scripted_ = false;
    std::string warning_; // why a click did nothing
    int tab_ = status_tab, list_scroll_ = 0, permission_scroll_ = 0;
    std::map<std::string, std::pair<std::string, std::string>> awaiting_seen_; // questions the window already opened itself for
    int field_ = -1;                                   // the focused limit box
    std::array<std::string, 3> typed_;
    bool typed_edited_ = false;
    std::string note_;
    bool dirty_ = true, button_lit_ = false;
    std::string button_text_;
};
