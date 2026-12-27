#include "render/graphics_option.hpp"

#include "render/graphics_option_tables.hpp"
#include "app/preferences.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <sstream>

using namespace graphics_option::detail;

void graphics_option::load(const Preferences& prefs, GraphicsOptions& g) {
    g.quality = std::clamp(prefs.get_int("Graphics.quality", g.quality), 25, 100);
    g.screen = std::clamp(prefs.get_int("Graphics.screensize", g.screen), 0, int(screen_sizes.size()) - 1);
    g.fps_limit = prefs.get_int("Graphics.fpslimit", g.fps_limit);
    if (std::ranges::find(fps_limits, g.fps_limit) == fps_limits.end()) g.fps_limit = -1;
    g.background_fps = prefs.get_int("Graphics.backgroundfps", g.background_fps);
    if (std::ranges::find(background_limits, g.background_fps) == background_limits.end()) g.background_fps = GraphicsOptions{}.background_fps;
    g.view_area = std::clamp(prefs.get_int("Graphics.viewArea", g.view_area), 4, 20);
    for (const auto& t : toggles) g.*t.value = prefs.get_bool(std::string("Graphics.") + t.key, g.*t.value);
    for (const auto& s : sliders) g.*s.value = snap(float(prefs.get_double(std::string("Graphics.") + s.key, g.*s.value)), s);
    const auto fade = prefs.get("Graphics.occluderFade").value_or(occluder_keys[g.occluder]);
    for (int i = 0; i < 3; ++i) {
        if (fade == occluder_keys[i]) g.occluder = i;
    }
    // hd2d: only the switch's own state; the parts were stored one by one.
    g.hd2d = prefs.get_bool("Graphics.hd2d", g.hd2d);
    ++g.version;
}

void graphics_option::set_hd2d(GraphicsOptions& g, bool on) {
    const GraphicsOptions classic;
    g.hd2d = on;
    g.vignette = on ? true : classic.vignette;
    g.grading = on ? true : classic.grading;
    g.tone_map = on ? true : classic.tone_map;
    g.bloom_mips = on ? true : classic.bloom_mips;
    g.smooth_camera = on ? true : classic.smooth_camera;
    g.dialog_camera = on ? true : classic.dialog_camera;
    g.fov = on ? hd2d_fov : classic.fov;
    g.dof = on ? true : classic.dof; // hd2d phase 2
}

void graphics_option::store(Preferences& prefs, const GraphicsOptions& g) {
    prefs.set("Graphics.quality", std::to_string(g.quality));
    prefs.set("Graphics.screensize", std::to_string(g.screen));
    prefs.set("Graphics.fpslimit", std::to_string(g.fps_limit));
    prefs.set("Graphics.backgroundfps", std::to_string(g.background_fps));
    prefs.set("Graphics.viewArea", std::to_string(g.view_area));
    for (const auto& t : toggles) prefs.set(std::string("Graphics.") + t.key, g.*t.value ? "true" : "false");
    for (const auto& s : sliders) prefs.set(std::string("Graphics.") + s.key, number(g.*s.value));
    prefs.set("Graphics.occluderFade", occluder_keys[std::clamp(g.occluder, 0, 2)]);
    prefs.set("Graphics.hd2d", g.hd2d ? "true" : "false");
}

std::string graphics_option::smooth_sprites_line(const GraphicsOptions& g) {
    return g.pixel_perfect ? "人物平滑：關" : "人物平滑：開";
}

bool graphics_option::toggle_smooth_sprites(GraphicsOptions& g, std::string& reply) {
    g.pixel_perfect = !g.pixel_perfect;
    ++g.version;
    reply = smooth_sprites_line(g);
    return true;
}

bool graphics_option::toggle_mob_elements(GraphicsOptions& g, std::string& reply) {
    g.mob_elements = !g.mob_elements;
    ++g.version;
    reply = g.mob_elements ? "魔物屬性圖示：開" : "魔物屬性圖示：關";
    return true;
}

bool graphics_option::apply_command(const std::string& line, GraphicsOptions& g, std::string& reply) {
    std::istringstream in(line);
    std::string verb, key, value;
    in >> verb >> key >> value;
    if (verb == "/smooth") { // smooth58: this project's own command
        if (!value.empty()) return false;
        if (key.empty()) return toggle_smooth_sprites(g, reply);
        if (key != "on" && key != "off") return false;
        g.pixel_perfect = key == "off";
        ++g.version;
        reply = smooth_sprites_line(g);
        return true;
    }
    if (verb == "/element") { // this project's own command
        if (!value.empty() || (!key.empty() && key != "on" && key != "off")) return false;
        if (!key.empty()) g.mob_elements = key == "off"; // flipped below
        return toggle_mob_elements(g, reply);
    }
    if (verb == "/city") { // this project's own command: the remade 3D city (map_city.hpp)
        if (!value.empty() || (!key.empty() && key != "on" && key != "off")) return false;
        g.remade_city = key.empty() ? !g.remade_city : key == "on";
        ++g.version;
        reply = g.remade_city ? "3D 重製城市：開" : "3D 重製城市：關";
        return true;
    }
    if (verb != "/graphics" || key.empty()) return false;
    const bool on = value == "on" || value == "1" || value == "true";
    bool done = false;
    if (key == "hd2d") set_hd2d(g, on), done = true;
    for (const auto& t : toggles) {
        if (key == t.key) g.*t.value = on, done = true;
    }
    if (!value.empty()) {
        try {
            // review full R2: std::stof inside the try (/graphics bloomIntensity abc
            // threw out of the client), and NaN refused like a bad number.
            for (const auto& s : sliders) {
                if (key != s.key) continue;
                const float v = std::stof(value);
                if (std::isnan(v)) return false;
                g.*s.value = snap(v, s), done = true;
            }
            if (key == "quality") g.quality = std::clamp(std::stoi(value) / 5 * 5, 25, 100), done = true;
            if (key == "viewArea") g.view_area = std::clamp(std::stoi(value), 4, 20), done = true;
            if (key == "fpslimit") {
                // review full R5: only the values of the window (load() checks the same list).
                const int limit = std::stoi(value);
                if (std::ranges::find(fps_limits, limit) == fps_limits.end()) return false;
                g.fps_limit = limit, done = true;
            }
            if (key == "backgroundfps") {
                const int limit = std::stoi(value);
                if (std::ranges::find(background_limits, limit) == background_limits.end()) return false;
                g.background_fps = limit, done = true;
            }
            if (key == "screensize") g.screen = std::clamp(std::stoi(value), 0, int(screen_sizes.size()) - 1), done = true;
        } catch (...) {
            return false;
        }
        for (int i = 0; i < 3; ++i) {
            if (key == "occluderFade" && value == occluder_keys[i]) g.occluder = i, done = true;
        }
    }
    if (!done) return false;
    ++g.version;
    reply = "graphics " + key + " " + value;
    return true;
}

