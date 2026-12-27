#pragma once

#include "ui/ui_panel.hpp"

#include <array>
#include <optional>
#include <string>

class Preferences;

// roBrowserLegacy src/Preferences/Graphics.js: every value of the
// GraphicsOption window (UI/Components/GraphicsOption), with its defaults.
// Where this client already drew differently before the window existed the
// default keeps that look and says so.
struct GraphicsOptions {
    int quality = 100;  // "Details" 25..100 step 5: the 3D scene's resolution in percent (Renderer.js resize)
    int screen = 0;     // screen_sizes index; 0 keeps the window as it is
    bool cursor = true; // the game's own cursor (data/sprite/cursors.spr)
    int fps_limit = -1; // -1 match display (vsync), else 30/60/90/120
    // This client's own, "/graphics backgroundfps N": the most pictures a second while another window has the
    // keyboard; one that nobody sees gets 20 at most (app/frame_pace.hpp). 0: no difference.
    int background_fps = 60;
    bool fps = false;   // UI/Components/FPS
    // Graphics.js pixelPerfectSprites is false (sprites filtered LINEAR); this
    // client always drew them NEAREST, so that stays the default here.
    // smooth58: shown as 「人物平滑」 (on = !pixel_perfect), flipped by
    // Alt+F10 and /smooth (toggle_smooth_sprites); the key stays pixelPerfectSprites.
    bool pixel_perfect = true;
    bool mob_elements = true; // this client's own: element icons over monsters (339-mob-elements.md), Alt+F9, /element
    bool remade_city = true;  // this client's own: a map's remade 3D city when it has one (map_city.hpp), /city
    bool city_sky = true;     // day, night and weather over those (weather/city_sky.hpp), /sky
    bool city_smooth = true;  // those maps drawn twice as fine and averaged (supersample.hpp)
    bool performance = false; // performanceMode: scene at 75 %, units and effects past view_area cells skipped
    int view_area = 14;       // 4..20
    bool bloom = false;
    float bloom_intensity = 0.5f; // 0.1..3
    bool blur = false;
    float blur_intensity = 3.0f, blur_area = 14.0f; // 2..10, 3..20
    bool cas = false;
    float cas_contrast = 0.0f, cas_sharpening = 1.0f; // 0..1, 0..1
    bool fxaa = false;
    float fxaa_subpix = 0.25f, fxaa_edge = 0.125f; // 0..1, 0.063..0.333
    bool cartoon = false;
    float cartoon_power = 1.5f, cartoon_edge = 1.5f; // 0.1..9.9, 1.5..5.9
    bool vibrance = false;
    float vibrance_amount = 0.15f; // -0.9..0.9
    int occluder = 0;              // occluderFade: 0 off, 1 dither, 2 alpha
    float occluder_opacity = 0.25f, occluder_radius = 5.0f; // 0..0.8, 1.5..12.5 cells
    // hd2d (docs/9-archive/91-plans/916-hd2d-camera-and-postprocess.md): this client's
    // own HD-2D look, every part a switch of its own and all off by default
    // (the classic picture). `hd2d` is the preset switch
    // (graphics_option::set_hd2d), which turns the parts on or off together.
    bool hd2d = false;
    bool vignette = false;
    // hd2d phase 2: 0.3 and 0.35 after a look at six maps (311-hd2d.md §4.9;
    // phase one had 0.35 and 0.5).
    float vignette_strength = 0.3f; // 0..1, how dark the corners get
    bool grading = false;
    float warm_cool = 0.35f; // 0..1: shadows towards blue, lights towards gold
    bool tone_map = false;  // a soft shoulder over 0.9 instead of a hard clip
    bool bloom_mips = false; // five-level bloom (replaces the 1/4 one while on)
    bool smooth_camera = false, dialog_camera = false, camera_shake = false; // camera_rig.hpp
    float fov = 15; // 15..30 degrees; 15 is the classic view (world.hpp vertical_fov)
    // hd2d phase 2: depth of field (dof_math.hpp; doc 27 Step 3).
    bool dof = false;
    float dof_strength = 0.3f, dof_aperture = 0.35f, dof_tilt = 0.15f; // 0..1 each
    // hd2d phase 2: ambient weather (weather/ambient.hpp); not in the
    // preset. ambient_auto: the maps ambient::for_map lists get theirs.
    bool ambient_dust = false, ambient_beams = false, ambient_auto = false;
    unsigned version = 0; // bumped on every change

    [[nodiscard]] bool any_bloom() const { return bloom || bloom_mips; }
    [[nodiscard]] bool any_grade() const { return vignette || grading || tone_map; }
    // hd2d phase 2: the scene in RGBA16F (post_process.hpp) while one of the
    // HD-2D picture options is on; the classic effects alone keep 8 bits.
    [[nodiscard]] bool hdr_scene() const { return vignette || grading || tone_map || bloom_mips || dof; }
    [[nodiscard]] bool any_post() const {
        return any_bloom() || blur || cas || fxaa || cartoon || vibrance || any_grade() || dof;
    }
    // The scene buffer's scale: Details times 0.75 in performance mode (PostProcess.validateBuffers).
    [[nodiscard]] float scene_scale() const { return float(quality) / 100.0f * (performance ? 0.75f : 1.0f); }
};

namespace graphics_option {
// GraphicsOption.html .screensize; {0, 0} = full screen.
struct ScreenSize {
    int w, h;
    const char* label;
};
inline constexpr std::array<ScreenSize, 8> screen_sizes{{{-1, -1, "不變"},
                                                         {640, 480, "640 x 480"},
                                                         {800, 600, "800 x 600"},
                                                         {1024, 768, "1024 x 768"},
                                                         {1280, 800, "1280 x 800"},
                                                         {1400, 900, "1400 x 900"},
                                                         {1680, 1050, "1680 x 1050"},
                                                         {0, 0, "全螢幕"}}};
inline constexpr std::array<int, 5> fps_limits{-1, 30, 60, 90, 120};
inline constexpr std::array<int, 4> background_limits{0, 20, 30, 60};

// Preferences keys follow Graphics.js names under "Graphics.".
void load(const Preferences& prefs, GraphicsOptions& g);
void store(Preferences& prefs, const GraphicsOptions& g);
// hd2d: the preset. On: vignette, grading, tone mapping, five-level bloom,
// smooth camera, dialog close-up, hd2d_fov and (phase 2) depth of field; off: those back to their
// defaults. Hit shake is left as it is (asked for separately).
inline constexpr float hd2d_fov = 24; // 推論: doc 27 suggests 25..28; 24 keeps the edge inside the fog on prontera
void set_hd2d(GraphicsOptions& g, bool on);
// "/graphics" chat line options for tests: "/graphics fxaa on", "/graphics quality 50".
// smooth58: also "/smooth" (flip), "/smooth on", "/smooth off".
bool apply_command(const std::string& line, GraphicsOptions& g, std::string& reply);
// smooth58: unit sprite smoothing on <-> off (pixel_perfect flipped, version
// bumped); reply is the chat line 「人物平滑：開」 / 「人物平滑：關」. Always true.
bool toggle_smooth_sprites(GraphicsOptions& g, std::string& reply);
// Element icons over monsters on <-> off, as toggle_smooth_sprites; also "/element", "/element on", "/element off".
bool toggle_mob_elements(GraphicsOptions& g, std::string& reply);
// The chat line for the current state.
[[nodiscard]] std::string smooth_sprites_line(const GraphicsOptions& g);
} // namespace graphics_option

// The GraphicsOption window: Basic and Advanced tabs as in
// GraphicsOption.html, drawn the way this client's other windows are.
class GraphicsOptionWindow {
public:
    enum Action {
        tab = 1, quality, screen, cursor, fps_limit, fps, pixel_perfect, bloom, bloom_intensity, blur, blur_intensity,
        blur_area, cas, cas_contrast, cas_sharpening, fxaa, fxaa_subpix, fxaa_edge, cartoon, cartoon_power, cartoon_edge,
        vibrance, vibrance_amount, performance, view_area, occluder, occluder_opacity, occluder_radius, reset,
        // hd2d (after reset so the earlier numbers stay as they were)
        hd2d, vignette, vignette_strength, grading, warm_cool, tone_map, bloom_mips, smooth_camera, dialog_camera,
        camera_shake, fov,
        // hd2d phase 2
        dof, dof_strength, dof_aperture, dof_tilt, ambient_dust, ambient_beams, ambient_auto,
        mob_elements, remade_city, city_sky, city_smooth
    };
    ui::Panel panel;
    GraphicsOptions options;
    GraphicsOptionWindow() { panel.place = {false, 460, 50}; }

    // game_windows.cpp hooks (as world_info).
    bool command(const std::string& line, std::string& reply);
    [[nodiscard]] bool contains(float x, float y) const { return panel.contains(x, y); }
    bool mouse_down(float x, float y, const TextRenderer& text);
    void mouse_up() { panel.place.dragging = false; }
    void mouse_move(float x, float y, int screen_w, int screen_h) {
        panel.place.drag_to(x, y, panel.width(), panel.height(), screen_w, screen_h);
    }
    void draw(const TextRenderer& text, const std::function<void(const ro::RasterImage&, float, float)>& put);
    [[nodiscard]] static bool knows(const std::string& name) { return name == "graphics"; }
    void open(const std::string&) { panel.place.visible = true; }
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(const std::string& name, int action, int arg) const;

    // Applies a button (arg: -1 / +1 for steps, an index for choices).
    void on_hot(const ui::Hot& hot);

private:
    void refresh(const TextRenderer& text);
    int tab_ = 0;
    unsigned drawn_ = ~0u;
    int drawn_tab_ = -1;
};

// UI/Components/FPS: frames in the last second.
class FpsCounter {
public:
    void frame(double now_ms);
    [[nodiscard]] int fps() const { return fps_; }

private:
    double since_ = -1;
    int frames_ = 0, fps_ = 0;
};
