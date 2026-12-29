// run(): resources, the window, the login screens and the fonts, then the
// game (ClientApp). The part of the old main.cpp run() before the game.
#include "app/client_app.hpp"
#include "app/hd_pack.hpp"
#include "app/plugin_session.hpp"
#include "locale/map_titles.hpp"
#include "render/map_city.hpp"
#include "world/mount_check.hpp"
#include "net/online_dispatch.hpp"
#include "ui/window_chrome.hpp" // glow-styles

#include <fstream>
#include <iostream>
#include <sstream>

namespace client {

namespace {

// review client#14: SDL, the window and the GL context are released on every
// way out of run(), exceptions included. Declared before everything that
// holds GL objects, so those go first.
struct WindowGuard {
    bool sdl = false;
    SDL_Window* window = nullptr;
    SDL_GLContext context = nullptr;
    WindowGuard() = default;
    WindowGuard(const WindowGuard&) = delete;
    WindowGuard& operator=(const WindowGuard&) = delete;
    ~WindowGuard() { close(); }
    void close() {
        if (context) SDL_GL_DestroyContext(context);
        if (window) SDL_DestroyWindow(window);
        if (sdl) SDL_Quit();
        context = nullptr, window = nullptr, sdl = false;
    }
};

} // namespace

int run(const Options& options, std::optional<ro::protocol::LoginAccepted>& char_select_resume,
        std::optional<ro::net::Account>& login_account, PluginSession* plugins) {
    ro::Vfs files;
    for (const auto& source : options.sources) {
        const auto path = std::filesystem::path(reinterpret_cast<const char8_t*>(source.c_str()));
        if (std::filesystem::is_directory(path)) files.mount_directory(path);
        else files.mount(ro::GrfArchive(path));
    }
    // HD texture packs (hd_pack.hpp): a layer read before `files` for map textures.
    {
        std::vector<std::filesystem::path> packs;
        for (const auto& pack : options.hd_packs) packs.emplace_back(reinterpret_cast<const char8_t*>(pack.c_str()));
        hd_pack::mount(packs);
        for (const auto& pack : hd_pack::packs()) std::cerr << "HD pack " << pack << '\n'; // the ones mounted
    }
    auto city_dir = std::filesystem::path(reinterpret_cast<const char8_t*>(options.city_dir.c_str()));
    MapCity::set_folder(city_dir);
    if (!options.mount_check.empty()) return mount_check(options.appearance, files, options.mount_check);

    // The window opens first: the login runs on its screen (login_screen.hpp)
    // unless --pincode-console asks for the old order.
    WindowGuard guard;
    const auto open_window = [&guard, &options] {
        if (!SDL_Init(SDL_INIT_VIDEO)) throw std::runtime_error(SDL_GetError());
        guard.sdl = true;
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_MAJOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_MINOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_PROFILE_MASK, SDL_GL_CONTEXT_PROFILE_CORE);
        SDL_GL_SetAttribute(SDL_GL_DEPTH_SIZE, 24);
        SDL_GL_SetAttribute(SDL_GL_DOUBLEBUFFER, 1);
        // 4x MSAA for the edges of the ground, walls and models, as
        // roBrowserLegacy's main WebGL context asks for antialias: true
        // (src/Utils/WebGL.js); without it when the driver refuses.
        // --no-msaa asks for the fallback below from the start.
        SDL_GL_SetAttribute(SDL_GL_MULTISAMPLEBUFFERS, options.msaa ? 1 : 0);
        SDL_GL_SetAttribute(SDL_GL_MULTISAMPLESAMPLES, options.msaa ? 4 : 0);
        // dpi-scale: 1280 x 800 logical pixels times the interface scale.
        auto* window = ui_scale::create_window("ro_client", 1280, 800, SDL_WINDOW_OPENGL | SDL_WINDOW_RESIZABLE);
        if (!window) {
            SDL_GL_SetAttribute(SDL_GL_MULTISAMPLEBUFFERS, 0);
            SDL_GL_SetAttribute(SDL_GL_MULTISAMPLESAMPLES, 0);
            window = ui_scale::create_window("ro_client", 1280, 800, SDL_WINDOW_OPENGL | SDL_WINDOW_RESIZABLE);
        }
        if (!window) throw std::runtime_error(SDL_GetError());
        guard.window = window;
        auto context = SDL_GL_CreateContext(window);
        if (!context) throw std::runtime_error(SDL_GetError());
        guard.context = context;
        if (const auto* missing = gl::load()) throw std::runtime_error(std::string("OpenGL entry point missing: ") + missing);
        GLint samples = 0;
        glGetIntegerv(GL_SAMPLES, &samples);
        std::cerr << "OpenGL multisample: " << samples << " samples\n";
        SDL_GL_SetSwapInterval(1);
        return std::pair{window, context};
    };
    SDL_Window* window = nullptr;
    SDL_GLContext context = nullptr;
    // dpi-scale: --ui-scale, else Client.uiScale from the preferences (read
    // here: the window opens before the rest of the preferences are loaded).
    if (options.ui_scale) ui_scale::set_setting(*options.ui_scale);
    else if (!options.no_prefs) {
        auto file = options.prefs_file.empty()
                        ? Preferences::default_file()
                        : std::optional{std::filesystem::path(reinterpret_cast<const char8_t*>(options.prefs_file.c_str()))};
        if (file) {
            Preferences early(*file);
            early.load();
            ui_scale::set_setting(read_ui_scale(early));
            if (!options.window_opacity) ui::set_window_opacity(read_window_opacity(early)); // window-alpha
            // glow-styles: the login screen draws the outline too.
            window_chrome::set_glow(early.get_bool("Client.windowGlow", true), read_glow_style(early));
        }
    }
    if (options.window_opacity) ui::set_window_opacity(*options.window_opacity); // window-alpha
    if (!options.window_glow || options.window_glow_style) { // glow-styles: the flags win over the preferences
        window_chrome::set_glow(options.window_glow && window_chrome::glow_on(),
                                options.window_glow_style.value_or(int(window_chrome::glow_style())));
    }
    const auto close_window = [&] { guard.close(); };
    LoginScreenOptions login_options;
    if (!options.font.empty()) login_options.font = std::filesystem::path(reinterpret_cast<const char8_t*>(options.font.c_str()));
    login_options.trace = options.trace;
    login_options.screenshot = options.screenshot;
    login_options.screenshot_frame = options.screenshot_frame;
    login_options.save_screenshot = save_screenshot;
    // cursor: Graphics.cursor from the preferences, for the login and character screens.
    if (!options.no_prefs) {
        auto file = options.prefs_file.empty()
                        ? Preferences::default_file()
                        : std::optional{std::filesystem::path(reinterpret_cast<const char8_t*>(options.prefs_file.c_str()))};
        if (file) {
            Preferences early(*file);
            early.load();
            GraphicsOptions graphics;
            graphics_option::load(early, graphics);
            login_options.game_cursor = graphics.cursor;
            // hd_pack.hpp: the first map is loaded before the settings are.
            hd_pack::set_enabled(early.get_bool("Client.hdTextures", false));
        }
    }
    if (options.hd_pack) hd_pack::set_enabled(*options.hd_pack);
    if (!options.pincode_ui_test.empty()) {
        std::tie(window, context) = open_window();
        const int code = pincode_ui_test(window, options.pincode_ui_test, login_options);
        close_window();
        return code;
    }
    if (!options.online || !options.pincode_console) std::tie(window, context) = open_window();

    // The appearance table, loaded once: by the character screen (dolls) or
    // after the login.
    std::optional<ro::AppearanceDb> db;
    const auto load_db = [&]() -> const ro::AppearanceDb* {
        if (!db && !options.appearance.empty()) {
            std::ifstream file(std::filesystem::path(reinterpret_cast<const char8_t*>(options.appearance.c_str())),
                               std::ios::binary);
            // review client#18: say which file, not a JSON parse error of nothing.
            if (!file) throw std::runtime_error("cannot open the appearance table " + options.appearance);
            std::stringstream json;
            json << file.rdbuf();
            db = ro::AppearanceDb::from_json(json.str());
            // mechanics: pcjobname.lub names for job_name() (job_titles.hpp).
            std::map<std::uint16_t, std::string> titles;
            for (const auto& job : db->jobs()) titles[std::uint16_t(job.id)] = job.title;
            job_titles::set_titles(std::move(titles));
        }
        return db ? &*db : nullptr;
    };
    login_options.files = &files;
    login_options.appearance = load_db;
    // What the maps are called, for the character list and every window after it.
    if (!options.appearance.empty()) {
        for (const char* table : {"ui_partials.tsv", "world_info.tsv"}) map_titles::load(table_file(options, table));
    }
    login_options.mute = options.mute;
    login_options.plugins = plugins; // agent
    if (!options.no_bgm) {
        login_options.make_bgm = [&](std::uint32_t device) {
            return make_bgm(options.bgm_dir, files, device, options.trace);
        };
    }
    login_options.auto_login = options.login_given;
    login_options.auto_select = !options.account.character.empty() || (options.login_given && !options.char_select);
    login_options.script = options.login_script;
    // Escape "char select" (equip_misc): straight to the character screen.
    login_options.resume = options.resume_login;
    if (options.resume_login) {
        login_options.auto_select = false;
        login_options.script = options.resume_script;
    }
    login_options.extra_server = options.server_list_test;
    // The account the screen logged in with (review client#22: main() keeps it
    // for the run that resumes at the character screen).
    if (!options.resume_login) login_account.reset();

    // ui-polish: WinLogin's saved ID (preferences WinLogin.saveID / WinLogin.ID).
    std::optional<Preferences> login_prefs;
    if (!options.no_prefs) {
        if (!options.prefs_file.empty()) {
            login_prefs.emplace(std::filesystem::path(reinterpret_cast<const char8_t*>(options.prefs_file.c_str())));
        } else if (const auto file = Preferences::default_file()) {
            login_prefs.emplace(*file);
        }
        if (login_prefs) login_prefs->load(), login_options.bindings.load(*login_prefs);
    }
    const auto saved_login = login_prefs ? ui_polish::load_login(*login_prefs) : ui_polish::SavedLogin{};
    bool save_id = saved_login.save_id;
    login_options.saved_user = saved_login.id;
    login_options.save_id = &save_id;

    // Online: log in and select the character.
    std::optional<ro::net::SocketLibrary> sockets;
    ro::protocol::PacketLengths lengths;
    std::optional<ro::net::Ticket> ticket;
    std::string map_name = options.map;
    if (options.online) {
        const auto table = options.packet_lengths.empty()
                               ? ro::net::find_packet_lengths(options.bases)
                               : std::filesystem::path(reinterpret_cast<const char8_t*>(options.packet_lengths.c_str()));
        if (table.empty()) {
            throw std::runtime_error(std::string("no packet length table: put ") + ro::net::packet_length_file +
                                     " beside ro_client.exe (cmake --install does) or pass --packet-lengths FILE");
        }
        std::size_t loaded = 0;
        lengths = ro::net::load_packet_lengths(table, &loaded);
        // The feature modules' lengths, WindowData first (online_dispatch.cpp);
        // IDs two modules give different lengths are printed (refactor stage B).
        add_module_lengths(lengths);
        report_length_conflicts(std::cerr);
        std::cerr << "Packet lengths: " << loaded << " from " << utf8(table) << '\n';
        sockets.emplace();
        const ro::net::Log log = [](const std::string& line) { std::cerr << line << '\n'; };
        // review client#22: back from Escape "char select", the account typed on the screens.
        auto account = options.resume_login && login_account ? *login_account : options.account;
        account.ask_pincode = ask_pincode_on_console;
        if (window) {
            // --control: the socket answers on the login screens too (G,
            // docs/2-dev/21-client/214-mcp-control.md); the game opens its own on the
            // same file once the map is entered.
            client::control::EventLog login_events;
            std::unique_ptr<client::control::Server> login_control;
            if (!options.control_file.empty()) {
                login_control = std::make_unique<client::control::Server>(login_events, options.control_mode);
                std::string error;
                if (login_control->start(options.control_file, &error)) {
                    std::cerr << "control (login screens): 127.0.0.1:" << login_control->port() << '\n';
                    login_options.control = login_control.get();
                } else {
                    std::cerr << "control (login screens): " << error << '\n';
                    login_control.reset();
                }
            }
            ticket = login_on_screen(window, account, lengths, options.trace ? log : ro::net::Log{}, login_options);
            login_options.control = nullptr;
            if (login_control) login_control->stop();
            if (!ticket) {
                close_window();
                return 0;
            }
            login_account = account;
            if (login_prefs && !(plugins && plugins->plugin_account)) { // ui-polish: WinLoginCommon.js onConnect saves the ID
                ui_polish::store_login(*login_prefs, {save_id, account.user});
                login_prefs->save();
            }
        } else {
            ticket = ro::net::select_character(account, lengths, log, options.trace ? log : ro::net::Log{});
        }
        map_name = map_stem(ticket->zone.map);
    }

    std::optional<ro::ResolvedAppearance> doll;
    if (!options.appearance.empty()) {
        load_db();
        if (ticket) {
            doll = resolve_look(*db, files, ticket->character.look, ticket->character.name);
        } else {
            ro::Appearance appearance{options.female ? ro::BodyVariant::female : ro::BodyVariant::male, {}, {}, {}};
            const ro::DollSlot slots[]{ro::DollSlot::body,       ro::DollSlot::head,       ro::DollSlot::hat_top,
                                       ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom, ro::DollSlot::weapon,
                                       ro::DollSlot::shield,     ro::DollSlot::robe};
            for (std::size_t i = 0; i < std::size(slots); ++i) {
                if (i == 0 || options.doll[i] > 0) appearance.ids[std::size_t(slots[i])] = std::uint32_t(options.doll[i]);
            }
            doll = db->resolve(files, appearance);
            for (const auto& part : doll->skipped) std::cerr << "skipped part " << part.id << ": " << part.reason << '\n';
        }
    }

    if (!window) std::tie(window, context) = open_window();

    std::optional<TextRenderer> text;
    if (options.labels && options.online) {
        const auto font = options.font.empty()
                              ? TextRenderer::find_system_font()
                              : std::optional(std::filesystem::path(reinterpret_cast<const char8_t*>(options.font.c_str())));
        if (font) {
            try {
                text.emplace(*font);
                std::cerr << "Label font " << utf8(*font) << '\n';
            } catch (const std::exception& error) {
                std::cerr << "no labels: " << error.what() << '\n';
            }
        } else {
            std::cerr << "no labels: no system font found; pass --font\n";
        }
    }
    // The top-left read-out (session_hud.hpp) uses the label font, or its own
    // when there are no labels (offline).
    std::optional<TextRenderer> hud_font;
    if (options.hud && !text) {
        const auto font = options.font.empty()
                              ? TextRenderer::find_system_font()
                              : std::optional(std::filesystem::path(reinterpret_cast<const char8_t*>(options.font.c_str())));
        try {
            if (font) hud_font.emplace(*font);
        } catch (const std::exception& error) {
            std::cerr << "no HUD: " << error.what() << '\n';
        }
    }
    const TextRenderer* hud_text = !options.hud ? nullptr : text ? &*text : hud_font ? &*hud_font : nullptr;

    int result = 0;
    {
        ClientApp app{{options, files, window, login_options, db, login_account, save_id, lengths, ticket, map_name,
                       doll, text, hud_text, char_select_resume}};
        result = app.run();
    }
    close_window();
    return result;
}

} // namespace client
