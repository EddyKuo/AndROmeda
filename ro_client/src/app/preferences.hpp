#pragma once

#include "windows/settings_window.hpp"
#include "ui/ui.hpp"

#include <filesystem>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <string_view>
#include <vector>

// Settings kept between runs (char-manage, docs/9-archive/94-client-features/char-manage.md).
// roBrowserLegacy keeps them in localStorage, one JSON object per key
// (src/Core/Preferences.js Preferences.get(key, defaults, version)):
// 'Audio' (BGM / Sound play and volume, src/Preferences/Audio.js), 'Map'
// (fog, aura, effect ..., Map.js), 'Camera' (zoom, Camera.js),
// 'ShortCutControls' (key bindings, ShortCutControls.js) and one key per
// window with its x / y (e.g. ShortCutOption.js Preferences.get('ShortCutOption',
// {x: 300, y: 300})). This client writes the same groups as "Group.name=value"
// lines to preferences.ini in the user's folder (SDL_GetPrefPath; on Windows
// %APPDATA%\ro-research\ro_client\), never inside the repository.
class Preferences {
public:
    // SDL_GetPrefPath("ro-research", "ro_client") / "preferences.ini", or
    // nothing when SDL cannot give a folder.
    [[nodiscard]] static std::optional<std::filesystem::path> default_file();

    Preferences() = default;
    explicit Preferences(std::filesystem::path file) : file_(std::move(file)) {}

    // Reads the file; a missing file leaves everything at the defaults.
    bool load();
    // Writes every value (sorted by key); creates the folder when needed.
    bool save() const;
    [[nodiscard]] const std::filesystem::path& file() const { return file_; }
    [[nodiscard]] bool enabled() const { return !file_.empty(); }

    [[nodiscard]] std::optional<std::string> get(const std::string& key) const;
    void set(const std::string& key, std::string value);
    void erase_prefix(std::string_view prefix);
    [[nodiscard]] bool get_bool(const std::string& key, bool fallback) const;
    [[nodiscard]] int get_int(const std::string& key, int fallback) const;
    [[nodiscard]] double get_double(const std::string& key, double fallback) const;
    [[nodiscard]] std::vector<std::string> keys_with_prefix(std::string_view prefix) const;

    // The text form (one "key=value" per line, '#' comments), for tests.
    void parse(std::string_view text);
    [[nodiscard]] std::string text() const;

private:
    std::filesystem::path file_;
    std::map<std::string, std::string> values_;
};

// Command-line flags that were given (argv entries starting with "--"):
// a value saved in the preferences does not replace what the command line
// asked for.
using GivenFlags = std::set<std::string>;

// Audio.BGM.play / .volume, Audio.Sound.play / .volume (0..1 as in Audio.js),
// Map.aura (Map.js aura 0/1/2), Map.fog (Map.js fog), and this client's
// Client.shadows / Client.mapEffects / Client.hdTextures. --no-bgm, --aura,
// --no-fog, --no-shadows, --no-map-effects and --hd-pack win over the file,
// and are not written back to it (the file keeps what it had for those).
void load_settings(const Preferences& prefs, ClientSettings& settings, const GivenFlags& given);
void store_settings(Preferences& prefs, const ClientSettings& settings, const GivenFlags& given);
// dpi-scale: Client.uiScale (0 automatic, or 100 / 125 / 150 / 175 / 200;
// anything else reads as automatic). --ui-scale wins and is not written back.
[[nodiscard]] int read_ui_scale(const Preferences& prefs);
// window-alpha: Client.windowOpacity, one of ui::opacity_choices (else the default).
[[nodiscard]] int read_window_opacity(const Preferences& prefs);
// glow-styles: Client.windowGlowStyle, 0 (rainbow) when missing or out of range.
[[nodiscard]] int read_glow_style(const Preferences& prefs);

// A window position: "Window.<name>.x" / ".y" (roBrowserLegacy stores x and
// y under each component's own key). Positions are kept on screen when read.
struct WindowSlot {
    std::string name;
    float* x = nullptr;
    float* y = nullptr;
};
// Returns the names of the windows that got a saved position.
std::set<std::string> restore_windows(const Preferences& prefs, const std::vector<WindowSlot>& windows, int screen_w,
                                      int screen_h);
void store_windows(Preferences& prefs, const std::vector<WindowSlot>& windows);
