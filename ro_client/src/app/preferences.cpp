#include "app/preferences.hpp"

#include "render/supersample_plan.hpp"
#include "ui/ui.hpp"
#include "ui/ui_scale.hpp"
#include "ui/window_chrome.hpp"

#include <SDL3/SDL.h>

#include <algorithm>
#include <cmath>
#include <fstream>
#include <iostream>
#include <sstream>

namespace {

std::string utf8_path(const std::filesystem::path& path) {
    const auto text = path.u8string();
    return {text.begin(), text.end()};
}

} // namespace

std::optional<std::filesystem::path> Preferences::default_file() {
    // Another folder for all that is the user's (settings, plugins, running clients): tests keep to their own.
    // SDL asks Windows itself for the usual one, so a changed APPDATA does not move it. ro_agent reads this too.
    if (const char* other = SDL_getenv("RO_CLIENT_DATA_DIR"); other && *other) {
        const std::filesystem::path chosen(reinterpret_cast<const char8_t*>(other));
        std::error_code error;
        std::filesystem::create_directories(chosen, error);
        return chosen / "preferences.ini";
    }
    char* folder = SDL_GetPrefPath("ro-research", "ro_client");
    if (!folder) return std::nullopt;
    const std::string text = folder;
    SDL_free(folder);
    return std::filesystem::path(reinterpret_cast<const char8_t*>(text.c_str())) / "preferences.ini";
}

void Preferences::parse(std::string_view text) {
    std::istringstream in{std::string(text)};
    for (std::string line; std::getline(in, line);) {
        while (!line.empty() && (line.back() == '\r' || line.back() == '\n')) line.pop_back();
        if (line.empty() || line.front() == '#') continue;
        const auto eq = line.find('=');
        if (eq == std::string::npos || eq == 0) continue;
        values_[line.substr(0, eq)] = line.substr(eq + 1);
    }
}

std::string Preferences::text() const {
    std::string out = "# ro_client preferences (docs/9-archive/94-client-features/char-manage.md)\n";
    for (const auto& [key, value] : values_) out += key + "=" + value + "\n";
    return out;
}

bool Preferences::load() {
    if (file_.empty()) return false;
    std::ifstream in(file_, std::ios::binary);
    if (!in) return false;
    std::stringstream buffer;
    buffer << in.rdbuf();
    parse(buffer.str());
    return true;
}

bool Preferences::save() const {
    if (file_.empty()) return false;
    std::error_code error;
    if (file_.has_parent_path()) std::filesystem::create_directories(file_.parent_path(), error);
    // review client#24: write a file beside it, then replace the old one, so
    // a crash half-way leaves the last complete file; the path is printed as
    // UTF-8 (path::string() throws for names outside the ANSI code page).
    auto temporary = file_;
    temporary += ".tmp";
    {
        std::ofstream out(temporary, std::ios::binary | std::ios::trunc);
        if (out) out << text();
        if (out) out.close(); // a failed close (disk full) sets failbit too
        if (!out) {
            std::cerr << "preferences: cannot write " << utf8_path(temporary) << '\n';
            out.close();
            std::filesystem::remove(temporary, error);
            return false;
        }
    }
    std::filesystem::rename(temporary, file_, error);
    if (error) {
        std::cerr << "preferences: cannot replace " << utf8_path(file_) << ": " << error.message() << '\n';
        std::filesystem::remove(temporary, error);
        return false;
    }
    return true;
}

std::optional<std::string> Preferences::get(const std::string& key) const {
    const auto found = values_.find(key);
    if (found == values_.end()) return std::nullopt;
    return found->second;
}

void Preferences::set(const std::string& key, std::string value) {
    // review client#24: one line per value; a line break would end it and
    // start another key (a macro or a saved ID is typed by the user).
    std::erase_if(value, [](char c) { return c == '\r' || c == '\n'; });
    values_[key] = std::move(value);
}

void Preferences::erase_prefix(std::string_view prefix) {
    std::erase_if(values_, [&](const auto& entry) { return entry.first.starts_with(prefix); });
}

std::vector<std::string> Preferences::keys_with_prefix(std::string_view prefix) const {
    std::vector<std::string> keys;
    for (const auto& [key, value] : values_) {
        if (key.starts_with(prefix)) keys.push_back(key);
    }
    return keys;
}

bool Preferences::get_bool(const std::string& key, bool fallback) const {
    const auto value = get(key);
    if (!value) return fallback;
    if (*value == "true" || *value == "1") return true;
    if (*value == "false" || *value == "0") return false;
    return fallback;
}

int Preferences::get_int(const std::string& key, int fallback) const {
    const auto value = get(key);
    if (!value) return fallback;
    try {
        return std::stoi(*value);
    } catch (const std::exception&) {
        return fallback;
    }
}

double Preferences::get_double(const std::string& key, double fallback) const {
    const auto value = get(key);
    if (!value) return fallback;
    try {
        const double d = std::stod(*value);
        return std::isfinite(d) ? d : fallback;
    } catch (const std::exception&) {
        return fallback;
    }
}

namespace {

std::string number(double value) {
    std::ostringstream out;
    out << value;
    return out.str();
}

} // namespace

void load_settings(const Preferences& prefs, ClientSettings& s, const GivenFlags& given) {
    // Audio.js: BGM / Sound { play, volume 0..1 }; the settings window uses 0..100.
    if (!given.contains("--no-bgm")) s.bgm = prefs.get_bool("Audio.BGM.play", s.bgm);
    s.bgm_volume = std::clamp(int(std::lround(prefs.get_double("Audio.BGM.volume", s.bgm_volume / 100.0) * 100)), 0, 100);
    s.sound = prefs.get_bool("Audio.Sound.play", s.sound);
    s.sound_volume =
        std::clamp(int(std::lround(prefs.get_double("Audio.Sound.volume", s.sound_volume / 100.0) * 100)), 0, 100);
    // Map.js: aura 0/1/2, fog.
    if (!given.contains("--aura")) s.aura = std::clamp(prefs.get_int("Map.aura", s.aura), 0, 2);
    if (!given.contains("--no-fog")) s.fog = prefs.get_bool("Map.fog", s.fog);
    // This client's own switches.
    if (!given.contains("--no-shadows")) s.shadows = prefs.get_bool("Client.shadows", s.shadows);
    if (!given.contains("--no-map-effects")) s.map_effects = prefs.get_bool("Client.mapEffects", s.map_effects);
    if (!given.contains("--no-weather")) s.weather = prefs.get_bool("Client.weather", s.weather); // weather-switch
    if (!given.contains("--homun-ai")) s.homun_ai = std::clamp(prefs.get_int("Client.homunAI", s.homun_ai), 0, 2);
    s.merc_ai = std::clamp(prefs.get_int("Client.mercAI", s.merc_ai), 0, 2); // verify-companions
    // ui-polish: WhisperBox.js Preferences.get('WhisperBox', {open1to1Stranger, open1to1Friend, alarm1to1}).
    s.open1to1_stranger = prefs.get_bool("WhisperBox.open1to1Stranger", s.open1to1_stranger);
    s.open1to1_friend = prefs.get_bool("WhisperBox.open1to1Friend", s.open1to1_friend);
    s.alarm1to1 = prefs.get_bool("WhisperBox.alarm1to1", s.alarm1to1);
    if (!given.contains("--ui-scale")) s.ui_scale = read_ui_scale(prefs); // dpi-scale
    if (!given.contains("--window-opacity")) s.window_opacity = read_window_opacity(prefs); // window-alpha
    if (!given.contains("--no-window-glow")) s.window_glow = prefs.get_bool("Client.windowGlow", s.window_glow); // glow-styles
    if (!given.contains("--window-glow")) s.glow_style = read_glow_style(prefs);
    if (!given.contains("--hd-pack")) s.hd_textures = prefs.get_bool("Client.hdTextures", s.hd_textures); // hd_pack.hpp
    // target-snap: Preferences/Controls.js snap, itemsnap.
    s.snap = prefs.get_bool("Controls.snap", s.snap);
    s.item_snap = prefs.get_bool("Controls.itemsnap", s.item_snap);
    s.minimap_npcs = prefs.get_bool("MiniMap.npcShow", s.minimap_npcs); // minimap-markers
    if (!given.contains("--render-scale")) { // hd-render: an unknown value is off
        s.render_scale = supersample::parse(prefs.get("Client.renderScale").value_or("100")).value_or(supersample::off);
    }
    ++s.version;
}

void store_settings(Preferences& prefs, const ClientSettings& s, const GivenFlags& given) {
    if (!given.contains("--no-bgm")) prefs.set("Audio.BGM.play", s.bgm ? "true" : "false");
    prefs.set("Audio.BGM.volume", number(s.bgm_volume / 100.0));
    prefs.set("Audio.Sound.play", s.sound ? "true" : "false");
    prefs.set("Audio.Sound.volume", number(s.sound_volume / 100.0));
    if (!given.contains("--aura")) prefs.set("Map.aura", std::to_string(s.aura));
    if (!given.contains("--no-fog")) prefs.set("Map.fog", s.fog ? "true" : "false");
    if (!given.contains("--no-shadows")) prefs.set("Client.shadows", s.shadows ? "true" : "false");
    if (!given.contains("--no-map-effects")) prefs.set("Client.mapEffects", s.map_effects ? "true" : "false");
    if (!given.contains("--no-weather")) prefs.set("Client.weather", s.weather ? "true" : "false"); // weather-switch
    if (!given.contains("--homun-ai")) prefs.set("Client.homunAI", std::to_string(s.homun_ai));
    prefs.set("Client.mercAI", std::to_string(s.merc_ai)); // verify-companions
    prefs.set("WhisperBox.open1to1Stranger", s.open1to1_stranger ? "true" : "false"); // ui-polish
    prefs.set("WhisperBox.open1to1Friend", s.open1to1_friend ? "true" : "false");
    prefs.set("WhisperBox.alarm1to1", s.alarm1to1 ? "true" : "false");
    if (!given.contains("--ui-scale")) prefs.set("Client.uiScale", std::to_string(s.ui_scale)); // dpi-scale
    if (!given.contains("--window-opacity")) prefs.set("Client.windowOpacity", std::to_string(s.window_opacity));
    if (!given.contains("--no-window-glow")) prefs.set("Client.windowGlow", s.window_glow ? "true" : "false"); // glow-styles
    if (!given.contains("--window-glow")) prefs.set("Client.windowGlowStyle", std::to_string(s.glow_style));
    if (!given.contains("--hd-pack")) prefs.set("Client.hdTextures", s.hd_textures ? "true" : "false"); // hd_pack.hpp
    if (!given.contains("--render-scale")) prefs.set("Client.renderScale", std::to_string(s.render_scale)); // hd-render
    prefs.set("Controls.snap", s.snap ? "true" : "false"); // target-snap
    prefs.set("Controls.itemsnap", s.item_snap ? "true" : "false");
    prefs.set("MiniMap.npcShow", s.minimap_npcs ? "true" : "false"); // minimap-markers
}

int read_glow_style(const Preferences& prefs) {
    const int style = prefs.get_int("Client.windowGlowStyle", 0);
    return style >= 0 && style < window_chrome::style_count ? style : 0;
}

int read_window_opacity(const Preferences& prefs) {
    const int value = prefs.get_int("Client.windowOpacity", ui::default_opacity);
    const auto* known = std::find(std::begin(ui::opacity_choices), std::end(ui::opacity_choices), value);
    return known == std::end(ui::opacity_choices) ? ui::default_opacity : value;
}

int read_ui_scale(const Preferences& prefs) {
    const int value = prefs.get_int("Client.uiScale", ui_scale::automatic);
    const auto* known = std::find(std::begin(ui_scale::choices), std::end(ui_scale::choices), value);
    return known == std::end(ui_scale::choices) ? ui_scale::automatic : value;
}

std::set<std::string> restore_windows(const Preferences& prefs, const std::vector<WindowSlot>& windows, int screen_w,
                                      int screen_h) {
    std::set<std::string> restored;
    for (const auto& w : windows) {
        const auto x = prefs.get("Window." + w.name + ".x"), y = prefs.get("Window." + w.name + ".y");
        if (!x || !y || !w.x || !w.y) continue;
        const double px = prefs.get_double("Window." + w.name + ".x", *w.x);
        const double py = prefs.get_double("Window." + w.name + ".y", *w.y);
        // Keep at least the top-left corner on screen (the window size is not
        // known before it is first drawn).
        *w.x = float(std::clamp(px, 0.0, double(std::max(0, screen_w - 40))));
        *w.y = float(std::clamp(py, 0.0, double(std::max(0, screen_h - 24))));
        restored.insert(w.name);
    }
    return restored;
}

void store_windows(Preferences& prefs, const std::vector<WindowSlot>& windows) {
    for (const auto& w : windows) {
        if (!w.x || !w.y) continue;
        prefs.set("Window." + w.name + ".x", std::to_string(int(std::lround(*w.x))));
        prefs.set("Window." + w.name + ".y", std::to_string(int(std::lround(*w.y))));
    }
}
