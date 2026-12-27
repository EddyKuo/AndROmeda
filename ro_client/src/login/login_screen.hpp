#pragma once

#include "app/key_bindings.hpp"
#include "control/control_server.hpp"
#include "ro/net.hpp"

#include <cstdint>
#include <filesystem>
#include <functional>
#include <memory>
#include <optional>
#include <string>

struct SDL_Window;
class Bgm;

namespace client {
class PluginSession;
}

namespace ro {
class AppearanceDb;
class Vfs;
} // namespace ro

// The screens shown between opening the window and entering the map
// (docs/9-archive/94-client-features/login-screens.md): the login form, the char
// server list when there is more than one, the character list with create
// and delete, and the PIN keypad (pincode_pad.hpp) when the char server asks
// for one. Network steps that block (connecting, logging in, entering the
// char server) run on a worker thread while the window keeps drawing. The
// background is the client's login image; the look of the windows is this
// project's own.
struct LoginScreenOptions {
    std::optional<std::filesystem::path> font; // empty: TextRenderer::find_system_font
    bool trace = false;
    // --screenshot / --screenshot-frame for --pincode-ui-test (frames of this screen).
    std::string screenshot;
    int screenshot_frame = 0;
    std::function<bool(const std::string& file, int width, int height)> save_screenshot;

    // Assets: the background, message table, sounds and character sprites.
    const ro::Vfs* files = nullptr;
    // The appearance table for the character dolls; may load it on first call
    // and return nullptr when there is none.
    std::function<const ro::AppearanceDb*()> appearance;
    // Background music (bgm.hpp) bound to the screen's sound device; empty or
    // returning nullptr: no music.
    std::function<std::unique_ptr<Bgm>(std::uint32_t device)> make_bgm;
    bool mute = false;
    // cursor: draw the game cursor (Graphics.cursor) instead of the system one.
    bool game_cursor = true;

    // --user / --password given: log in at once with them (the form is shown
    // filled in, and again after a refusal).
    bool auto_login = false;
    // Enter the game with account.character (or the first character) as soon
    // as the list arrives, without waiting on the character screen.
    bool auto_select = false;
    // --login-script: scripted clicks and keys for tests (login_screen.cpp).
    std::string script;
    // --server-list-test: adds an unreachable second char server to the list
    // the login server sent, so the server list shows (and refuses it).
    bool extra_server = false;
    // A message box shown over the login form at start (--on-disconnect
    // login: why the game connection ended).
    std::string initial_message;
    // Back from the game (Escape "char select", ZC_RESTART_ACK 1): enter the
    // char server again with this login answer instead of logging in
    // (roBrowserLegacy MapEngine.js onRestartAnswer -> CharEngine.reload).
    std::optional<ro::protocol::LoginAccepted> resume;
    // ui-polish: WinLogin "save" (WinLoginCommon.js _preferences saveID / ID).
    // Without auto_login the user box starts with saved_user; save_id points at
    // the check box's state (read and written; null: no check box).
    std::string saved_user;
    bool* save_id = nullptr;
    // --control FILE: the MCP control socket while these screens are up
    // (docs/2-dev/21-client/214-mcp-control.md §login screens). state / input /
    // screenshot are answered here; the game starts its own socket on the
    // same file afterwards.
    client::control::Server* control = nullptr;
    // agent: the plugin host (app/plugin_session.hpp), pumped on these screens too; its question about
    // permissions is shown over them. Null without one.
    client::PluginSession* plugins = nullptr;
    KeyBindings bindings; // agent: where the player has put the emergency stop, which works here too
};

// Runs the screens. account gives the server, the PIN options and the
// command-line user, password and character; on success it holds the user
// and password that logged in. Returns the ticket, or nothing when the window
// was closed (or the script quit) first.
[[nodiscard]] std::optional<ro::net::Ticket> login_on_screen(SDL_Window* window, ro::net::Account& account,
                                                             const ro::protocol::PacketLengths& lengths,
                                                             ro::net::Log trace, const LoginScreenOptions& options);

// --pincode-ui-test SEED[:STATE[:DIGITS]] (offline): shows the keypad for a
// made-up HC_SECOND_PASSWD_LOGIN (STATE 1 by default; 2 or 4 ask for a new
// PIN twice). With DIGITS, clicks the keys showing those digits one by one
// (and again for the confirmation), then OK, and prints what would be sent
// (ro::protocol::encrypt_pincode) and what rathena would decrypt.
// Returns the process exit code.
int pincode_ui_test(SDL_Window* window, const std::string& spec, const LoginScreenOptions& options);
