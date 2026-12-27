#pragma once

#include "world/scene_clock.hpp"
#include "render/map_renderer.hpp"
#include "render/math.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <optional>
#include <random>
#include <string>
#include <vector>

// The sky of roBrowserLegacy src/Renderer/Effects/Sky.js with the table
// Weather.sky of src/DB/Effects/WeatherEffect.js: maps in the table clear
// the screen to their sky colour and draw 150 clouds (cloud1..7.tga, 500
// pixels, 10 cells under the ground, depth tested) that drift, fade in over
// 1 s, live about 6 s and fade out over 2 s, born again round the hero.
// Every other map clears to black and has no clouds.
class Sky {
public:
    Sky() = default;
    ~Sky();
    Sky(const Sky&) = delete;
    Sky& operator=(const Sky&) = delete;

    // Sky.init on a new map name (without ".rsw"); the clouds are set up on
    // the next draw (Sky.setUpCloudData, round the hero then).
    void enter_map(const std::string& name);
    // gl.clearColor of Sky.init.
    [[nodiscard]] std::array<float, 4> clear_color() const { return clear_; }
    // Whether this map has clouds (_display).
    [[nodiscard]] bool clouds() const { return display_; }

    // Sky.render: hero in world units, now in ms.
    void draw(const Mat4& projection, const Mat4& view, MapRenderer& renderer, Vec3 hero, double now_ms);
    // For --trace.
    [[nodiscard]] std::size_t drawn() const { return drawn_; }

private:
    struct Cloud {
        std::array<float, 3> pos{}, dir{}; // cells (x, map y, height)
        double born_ms = 0, death_ms = 0, last_ms = -1;
        int sprite = 0;
    };
    void cloud_init(Cloud& cloud, Vec3 hero, double now);
    bool ensure_program(); // false: the shader failed (logged once)
    float random() { return std::uniform_real_distribution<float>(0, 1)(random_); }

    std::string map_;
    std::array<float, 4> clear_{0, 0, 0, 1};
    std::array<float, 3> cloud_color_{1, 1, 1};
    bool display_ = false, ready_ = false;
    std::vector<Cloud> clouds_;
    std::mt19937 random_{client::scene_clock::seed()};
    std::size_t drawn_ = 0;

    GLuint program_ = 0, vao_ = 0, vbo_ = 0;
    bool failed_ = false; // review client#35
    GLint u_projection_ = -1, u_texture_ = -1;
};
