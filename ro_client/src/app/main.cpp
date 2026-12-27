// ro_client: map viewer with a walking paper doll. Offline it moves the doll
// along ro_core's A* path when the ground is clicked. With --online it logs in
// to rathena (PACKETVER 20260219), enters the selected character's map, sends
// clicks as move requests, walks where the server says and draws the players,
// NPCs and monsters in sight. See docs/9-archive/91-plans/912-ro-core-progress.md and
// docs/1-guide/103-tools-usage.md.
//
// The pieces: client_options (command line), client_run (resources, window,
// login), client_app (ClientApp: the session state and the frame loop),
// client_update / client_events (frame phases), render_* (draw phases),
// online (the map-server session), world (hero, units, camera, map).
// docs/9-archive/94-client-features/refactor.md lists them.

#include "app/client_app.hpp"
#include "app/client_module.hpp"
#include "app/client_options.hpp"
#include "app/plugin_session.hpp"
#include "net/online_dispatch.hpp"

#include <SDL3/SDL.h>
#include <SDL3/SDL_main.h>

#include <exception>
#include <iostream>
#include <optional>
#include <string_view>
#include <utility>

using namespace client;

int main(int argc, char** argv) {
    try {
        // refactor stage B: the packet ID -> handler table (no window, no data).
        if (argc >= 2 && std::string_view(argv[1]) == "--list-handlers") return list_handlers(argc - 2, argv + 2);
        // refactor stage C: the feature modules, phase orders and claims.
        if (argc >= 2 && std::string_view(argv[1]) == "--list-modules") return list_modules(argc - 2, argv + 2);
        auto options = parse(argc, argv);
        if (!options) {
            usage();
            return 2;
        }
        discover(*options);
        if (options->sources.empty()) {
            const char* message = "No resources: put the twRO GRF files in assets/twro/ (beside dist/) "
                                  "or pass them on the command line.";
            std::cerr << "ro_client: " << message << '\n';
            SDL_ShowSimpleMessageBox(SDL_MESSAGEBOX_ERROR, "ro_client", message, nullptr);
            return 2;
        }
        for (const auto& source : options->sources) std::cerr << "Mounting " << source << '\n';
        if (!options->appearance.empty()) std::cerr << "Appearance table " << options->appearance << '\n';
        // Escape "char select" ends run() with char_select_resume set: the
        // window opens again on the character screen (equip_misc).
        std::optional<ro::protocol::LoginAccepted> char_select_resume;
        std::optional<ro::net::Account> login_account; // review client#22: kept for the next run
        const auto plugins = PluginSession::make(*options);
        for (;;) {
            const int code = run(*options, char_select_resume, login_account, plugins.get());
            if (!char_select_resume) return code;
            options->resume_login = std::exchange(char_select_resume, std::nullopt);
            options->screenshot.clear(); // a test shot belongs to the first run
        }
    } catch (const std::exception& error) {
        std::cerr << "ro_client: " << error.what() << '\n';
        return 1;
    }
}
