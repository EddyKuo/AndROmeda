#pragma once

#include "world/scene_clock.hpp"
#include "render/map_fog.hpp"
#include "render/map_renderer.hpp"
#include "render/math.hpp"
#include "weather/ambient.hpp"
#include "weather/rain_lightning.hpp"
#include "weather/rain_puddles.hpp"

#include "ro/grf.hpp"
#include "ro/sprite.hpp"
#include "ro/sprite_raster.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <memory>
#include <optional>
#include <random>
#include <set>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

// Weather of roBrowserLegacy src/Renderer/ScreenEffectManager.js: the FUNC
// rows of src/DB/Effects/EffectTable.js that call *.startOrRestart (161 rain,
// 162 snow, 163 sakura, 333 maple, 297 fireworks, 229/230/233/515/516/592/697/
// 698 clouds; tools/datagen/build_appearance.py writes them as {func: "Weather", arg:
// kind}) and the map table of src/DB/Effects/WeatherEffect.js. One class per
// file there: SnowWeather.js, RainWeather.js, SakuraWeatherEffect.js,
// PokJukWeatherEffect.js, CloudWeatherEffect.js; each part below notes it.
//
// Units: roBrowserLegacy places weather in cells (x, map y, height up); here
// world units (5 to a cell, Y up, Z north). Times are ms.
class Weather {
public:
    explicit Weather(const ro::Vfs& files) : files_(files) {}
    ~Weather();
    Weather(const Weather&) = delete;
    Weather& operator=(const Weather&) = delete;

    // The FUNC name handled here ("Weather").
    [[nodiscard]] static bool handles(std::string_view func) { return func == "Weather"; }

    // startOrRestart of kind (Snow, Rain, Sakura, PokJuk, Cloud) for effect
    // (the EffectTable ID: Sakura and Cloud pick their look by it). Returns
    // true when a new weather started (false: one already running).
    bool start(std::string_view kind, int effect, double now_ms);
    // Every weather fades out (the *.stop of ProcessCommand.js /weather off).
    void stop(double now_ms);
    // city_sky.hpp: whether "Rain" or "Snow" falls (not one fading out), and
    // the fade out of that one alone.
    [[nodiscard]] bool running(std::string_view kind) const;
    void end(std::string_view kind, double now_ms);
    // The map shown; a new name drops all weather (each class keeps _mapName)
    // and starts the map's own one (ScreenEffectManager.startMapflagEffect).
    void enter_map(const std::string& name, double now_ms);
    // weather-switch (settings window 天氣): off drops every weather at once and
    // start() refuses new ones (snow, rain, sakura, leaves, fireworks, clouds;
    // the hd2d dust and sunbeams have their own switches). What this map
    // asked for meanwhile is kept and starts again when it is turned on.
    void set_enabled(bool on, double now_ms);
    [[nodiscard]] bool enabled() const { return enabled_; }

    struct Frame {
        const Mat4& projection;
        const Mat4& view;
        MapRenderer& renderer;
        std::function<float(float, float)> ground; // world Y of the ground at world (x, z)
        Vec3 hero;                                  // Session.Entity.position, world units
        float zoom = 125;                           // Camera.zoomFinal (for the clouds' zIndex)
        double now_ms = 0;
        std::optional<MapFog> fog;                  // the map fog when shown (the puddle shader)
        // hd2d phase 2 (ambient.hpp): night.hpp's night, the map's light
        // direction (towards the light, Y up).
        bool night = false;
        Vec3 light{0, 1, 0};
    };
    // RainWeather.renderPuddles (before the units): the puddles on the ground.
    void draw_ground(const Frame& frame);
    // ScreenEffectManager.render: every weather, over the scene.
    void draw(const Frame& frame);

    // RainOverlay.js colour (rgb, alpha) mixed over the screen; alpha 0: none.
    [[nodiscard]] std::array<float, 4> overlay() const { return overlay_; }
    // RainLightning.js: the bolt added over the screen (after the overlay,
    // before Blind) at the flash alpha; nothing between flashes.
    void draw_lightning(int width, int height) { lightning_.draw(width, height, lightning_alpha_); }
    [[nodiscard]] float lightning_alpha() const { return lightning_alpha_; }

    // Sounds the weather asked for since the last call (weather_sound.hpp
    // plays the rain ones, Audio::play the WAV).
    struct Sound {
        enum class Kind { wav, rain_on, rain_off, drop, thunder } kind;
        std::string file;    // wav: the name under data/wav/
        float distance = 0;  // thunder: the strike's distance in cells
    };
    std::vector<Sound> take_sounds() { return std::exchange(sounds_, {}); }
    [[nodiscard]] bool active() const;
    // hd2d phase 2 (ambient.hpp): dust and sunbeams the options (or the
    // map option) ask for this frame; /weather dust|sunbeam adds to them
    // until /weather off or the next map.
    void set_ambient(bool dust, bool beams) { dust_wanted_ = dust, beams_wanted_ = beams; }
    // For --trace: the running kinds and the particles drawn last frame.
    [[nodiscard]] std::string describe() const;

private:
    struct Quad {
        Vec3 eye;                                 // centre in eye space
        std::array<std::array<float, 2>, 4> xy{}; // corner offsets (eye x, y): uv (0,0) (1,0) (0,1) (1,1)
        std::array<float, 4> color{1, 1, 1, 1};
    };
    struct Batch {
        std::string texture;
        bool additive = false, depth_test = false;
        float bias = 0; // clip z pulled toward the camera
        std::vector<Quad> quads;
        std::vector<std::array<float, 5>> world; // world triangles (x, y, z, u, v) instead of quads
        std::array<float, 4> world_color{1, 1, 1, 1};
    };
    void submit(const Frame& frame, const Batch& batch);
    void ensure_program();
    // One frame of an effect sprite (action 0), rasterized once and added to
    // the renderer under a key; nullptr when the sprite is missing.
    struct Art {
        ro::Sprite sprite;
        ro::Animation animation;
        std::map<std::size_t, ro::RasterImage> frames;
    };
    Art* art(const std::string& path);
    const ro::RasterImage* frame_image(Art& art, std::size_t frame);
    std::string ensure_texture(const Frame& frame, const std::string& key, const ro::TextureImage& image);
    // A sprite-frame quad of `scale` (SpriteRenderer xSize 5: pixel / 35 cells).
    void push_sprite(Batch& batch, const Frame& frame, const std::string& path, double age_ms, Vec3 world, float scale,
                     float alpha);

    float random() { return std::uniform_real_distribution<float>(0, 1)(random_); }

    // SnowWeather.js
    struct Flake {
        double spawn_ms = 0, last_ms = 0;
        float x = 0, y = 0, z = 0, size = 1;
    };
    struct Snow {
        double start_ms = 0, end_ms = -1, last_emit_ms = 0;
        std::vector<Flake> flakes;
    };
    std::optional<Snow> snow_;
    // SakuraWeatherEffect.js (EF_SAKURA, EF_MAPLE)
    struct Leaf {
        double spawn_ms = 0, last_ms = 0;
        float x = 0, y = 0, z = 0, size = 1, speed = 0, sway_x = 0, sway_y = 0;
        float ang_x = 0, target_x = 0, ang_y = 0, target_y = 0;
    };
    struct Sakura {
        bool maple = false;
        double end_ms = -1, last_emit_ms = 0;
        std::vector<Leaf> leaves;
    };
    std::optional<Sakura> sakura_;
    // RainWeather.js
    struct Drop {
        double spawn_ms = 0, last_ms = 0;
        float x = 0, y = 0, z = 0, spawn_z = 0, ground = 0, speed = 0, tilt = 0, width = 0, length = 0,
              alpha = 0, brightness = 0, flicker = 0;
    };
    struct Splash {
        double start_ms = 0;
        float x = 0, y = 0, z = 0, size = 0;
    };
    struct Puddle {
        float x = 0, y = 0, z = 0, size = 0, alpha = 0, angle = 0;
        double next_dry_ms = 0, last_ms = -1;
    };
    struct Rain {
        double end_ms = -1, last_emit_ms = 0, next_flash_ms = 0, flash_start_ms = 0;
        bool flashing = false;
        int flashes = 1;
        std::array<float, 2> wind{}; // world units per ms along x, z
        std::vector<Drop> drops;
        std::vector<Splash> splashes;
        std::vector<Puddle> puddles;
    };
    std::optional<Rain> rain_;
    void end_rain(); // rain_.reset() and the sound and lightning it owned
    RainLightning lightning_;
    float lightning_alpha_ = 0;
    std::size_t lightning_segments_ = 0;
    int strikes_ = 0;
    RainPuddles puddles_;
    std::vector<Sound> sounds_;
    void rain_puddle(Rain& rain, float x, float y, float z, double now);
    // PokJukWeatherEffect.js
    struct Spark {
        std::array<float, 3> pos{}, vel{}; // cells (x, map y, height)
        float alpha = 255, fade = 2;
        int color = -1;
    };
    struct Firework {
        int process = 0, state = 0, color = 0;
        std::array<float, 3> pos{};
        float start_alt = 0, alpha = 0, arc_direction = 1, arc_amplitude = 3;
        int timer = 0, last_wave = 0;
        std::vector<Spark> sparks;
    };
    struct PokJuk {
        double last_ms = -1, accum_ms = 0;
        std::vector<Firework> fireworks;
    };
    std::optional<PokJuk> pokjuk_;
    Firework new_firework(Vec3 hero);
    void spark_wave(Firework& firework, bool gunpowder, int color);
    // CloudWeatherEffect.js
    struct Cloud {
        std::array<float, 3> pos{}, dir{}; // cells (x, map y, height)
        double born_ms = 0, death_ms = 0, last_ms = 0;
        int sprite = 0;
    };
    struct Clouds {
        int effect = 229;
        double end_ms = -1;
        std::vector<Cloud> clouds;
        bool ready = false;
    };
    std::optional<Clouds> clouds_;
    void cloud_init(Cloud& cloud, const Clouds& clouds, Vec3 hero, double now);

    // hd2d phase 2: ambient weather (ambient.hpp; drawn in ambient_draw.cpp).
    void draw_ambient(const Frame& frame);
    ambient::Dust dust_;
    ambient::Sunbeams beams_;
    bool dust_wanted_ = false, beams_wanted_ = false; // options
    bool enabled_ = true; // weather-switch
    std::vector<std::pair<std::string, int>> held_; // weather-switch: kind, effect asked for while off
    void hold(std::string_view kind, int effect);
    bool dust_command_ = false, beams_command_ = false; // /weather dust|sunbeam
    float dust_level_ = 0, beams_level_ = 0;            // fade 0..1
    double ambient_last_ms_ = -1;
    [[nodiscard]] bool ambient_on() const {
        return dust_wanted_ || beams_wanted_ || dust_command_ || beams_command_ || dust_level_ > 0 || beams_level_ > 0;
    }

    const ro::Vfs& files_;
    std::string map_;
    std::array<float, 4> overlay_{};
    std::map<std::string, std::unique_ptr<Art>> art_;
    std::set<std::string> missing_;
    std::mt19937 random_{client::scene_clock::seed()};
    std::size_t drawn_ = 0;

    GLuint program_ = 0, vao_ = 0, vbo_ = 0;
    GLint u_projection_ = -1, u_bias_ = -1, u_texture_ = -1, u_view_ = -1;
};
