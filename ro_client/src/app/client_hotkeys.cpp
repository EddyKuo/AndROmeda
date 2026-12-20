// hotkeys (docs/3-features/35-movement/354-hotkeys.md): the shortcuts ClientApp
// handles by their roBrowserLegacy src/Preferences/ShortCutControls.js name,
// and the screenshot of src/Controls/ScreenShot.js.
#include "app/client_app.hpp"

#include "render/gl.hpp"
#include "ui/hotkeys.hpp"

#include <iostream>
#include <string_view>

namespace client {

bool ClientApp::hotkey_by_name(std::size_t index) {
    if (index >= KeyBindings::defs().size()) return false;
    const std::string_view name = KeyBindings::defs()[index].name;
    if (name == "HD2D") {
        // hd2d: the preset switch, also offline (a map view without a login).
        auto& g = game_windows.graphics.options;
        graphics_option::set_hd2d(g, !g.hd2d);
        ++g.version;
        ++game_windows.settings.version; // saved with the preferences (GraphicsModule)
        std::cerr << "hotkeys: HD2D " << (g.hd2d ? "on" : "off") << '\n';
        return true;
    }
    if (name == "SmoothSprites") {
        // smooth58: also offline; render_map passes it on the next frame.
        auto& g = game_windows.graphics.options;
        std::string line;
        graphics_option::toggle_smooth_sprites(g, line);
        ++game_windows.settings.version; // saved with the preferences (GraphicsModule)
        if (online) online->chat_lines.push_back({line, ro::Rgba{200, 220, 255, 255}});
        std::cerr << "hotkeys: SmoothSprites " << (g.pixel_perfect ? "off" : "on") << '\n';
        return true;
    }
    if (name == "MobElements") {
        auto& g = game_windows.graphics.options;
        std::string line;
        graphics_option::toggle_mob_elements(g, line);
        ++game_windows.settings.version; // saved with the preferences (GraphicsModule)
        if (online) online->chat_lines.push_back({line, ro::Rgba{200, 220, 255, 255}});
        std::cerr << "hotkeys: MobElements " << (g.mob_elements ? "on" : "off") << '\n';
        return true;
    }
    if (!online || !text) return false;
    const auto number = [&](std::size_t prefix) { return std::stoi(std::string(name.substr(prefix))); };
    if (name == "ShortCuts") {
        // ShortCuts.js onShortCut TOGGLE.
        game_windows.toggle_macros(nullptr);
        std::cerr << "hotkeys: ShortCuts " << (game_windows.macro_window.panel.place.visible ? "shown" : "hidden") << '\n';
        return true;
    }
    if (name == "BasicInfo") {
        toggle_basic_info(); // BasicInfoCommon.js onShortCut EXTEND -> toggleMode
        return true;
    }
    if (name == "ChatSize") {
        // ChatBox.js onKeyDown KEYS.F10: updateHeight(false).
        chat.update_height(false);
        ++game_windows.settings.version; // _preferences.height
        std::cerr << "hotkeys: ChatSize index " << chat.height_index() << '\n';
        return true;
    }
    if (name == "WorldMap") {
        game_windows.world_info.open("worldmap"); // WorldMap.js onShortCut TOGGLE
        std::cerr << "hotkeys: WorldMap\n";
        return true;
    }
    if (name == "ScreenShot") {
        screenshot_pending = true; // ScreenShot.take(), drawn in present()
        return true;
    }
    if (name.starts_with("Macro")) {
        // ShortCuts.js EXECUTE_MACRO_N -> executeCmd(N): Macro10 is Num_0.
        const int n = number(5) % 10;
        const auto& macro = game_windows.macro_window.macros[std::size_t(n)];
        const auto line = hotkeys::macro_line(macro);
        std::cerr << "hotkeys: Macro" << n << " '" << macro << "'" << (line ? "" : " (nothing to send)") << '\n';
        if (line) send_typed(*line);
        return true;
    }
    if (name.starts_with("Flag")) {
        // ShortCuts.js EXECUTE_FLAG_N -> executeFlag(N): CZ_REQ_EMOTION.
        const int n = number(4);
        if (n >= 1 && n <= 9) {
            const auto type = hotkeys::flag_emotions[std::size_t(n - 1)];
            std::cerr << "hotkeys: Flag" << n << " emotion " << int(type) << '\n';
            online->emote(type);
        }
        return true;
    }
    return false;
}

void ClientApp::toggle_basic_info() {
    basic_info.toggle_mode();
    // ui-polish: the BasicInfo menu sits under the box.
    game_windows.basic_info_box = {int(basic_info.x), int(basic_info.y), basic_info.width(), basic_info.height()};
    ++game_windows.settings.version; // BasicInfoV5.reduce
    std::cerr << "hotkeys: BasicInfo " << (basic_info.small ? "small" : "large") << '\n';
}

void ClientApp::take_screenshot() {
    screenshot_pending = false;
    // ScreenShot.take: nothing before the interface is up (ChatBox.ui).
    if (!online || !text || pixel_w <= 0 || pixel_h <= 0) return;
    const auto w = std::size_t(pixel_w), h = std::size_t(pixel_h);
    std::vector<std::uint8_t> bottom_up(w * h * 4), rgba(w * h * 4);
    glPixelStorei(GL_PACK_ALIGNMENT, 1);
    glReadPixels(0, 0, pixel_w, pixel_h, GL_RGBA, GL_UNSIGNED_BYTE, bottom_up.data());
    for (std::size_t y = 0; y < h; ++y) {
        std::copy_n(bottom_up.data() + (h - 1 - y) * w * 4, w * 4, rgba.data() + y * w * 4);
    }
    const auto stamp = hotkeys::screenshot_stamp_now();
    // context.font = 'bold 16px Arial', white: this client's font at 16 px.
    const auto label = text->render(stamp, 16, ro::Rgba{255, 255, 255, 255});
    ro::TextureImage logo;
    if (const auto bytes = files.read("data/texture/scr_logo.bmp")) {
        try {
            logo = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
        } catch (const std::exception& error) {
            std::cerr << "scr_logo.bmp: " << error.what() << '\n';
        }
    }
    const auto file = hotkeys::screenshot_folder(options.screenshot_dir) / hotkeys::screenshot_file_name(stamp);
    const bool ok = hotkeys::write_screenshot(file, std::move(rgba), pixel_w, pixel_h, label, logo);
    std::cerr << "hotkeys: screenshot " << (ok ? "saved " : "failed ") << utf8(file)
              << (logo.width ? "" : " (no scr_logo.bmp)") << '\n';
    // ScreenShot.display: a line in the chat box (there, a download link).
    online->chat_lines.push_back({ok ? "截圖已存到 " + utf8(file) : "截圖存檔失敗：" + utf8(file),
                                  ok ? ro::Rgba{200, 220, 255, 255} : ro::Rgba{255, 120, 120, 255}});
}

} // namespace client
