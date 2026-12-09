#pragma once

#include "render/map_fog.hpp"
#include "render/math.hpp"

#include <SDL3/SDL_opengl.h>

#include <optional>
#include <vector>

// The puddle pass of roBrowserLegacy src/Renderer/Effects/RainWeather.js
// renderPuddles with its own shader (RainWeather.vs / RainWeather.fs):
// a flat quad on the ground per puddle, its texture distorted by two
// ripple waves, mixed towards a pale sky colour by the waves and a Fresnel
// term, a shine on the wave crests, then the map fog. Depth tested, no
// depth writes, clip z pulled 0.01 towards the camera (uZIndex 1).
class RainPuddles {
public:
    RainPuddles() = default;
    ~RainPuddles();
    RainPuddles(const RainPuddles&) = delete;
    RainPuddles& operator=(const RainPuddles&) = delete;

    struct Puddle {
        Vec3 world;       // centre on the ground, world units
        float size = 0;   // pixels (uSize; / 35 cells)
        float angle = 0;  // radians about the vertical
        float alpha = 0;
        Vec3 js;          // the centre in RainWeather.vs world space (cells: x, -height, y)
    };
    // texture: the puddle texture (RainWeather.js ensurePuddleFrame).
    // camera_js: Camera.position as RainWeather.js passes it (uCameraPos).
    // time_s: Renderer.tick * 0.001.
    void draw(const Mat4& projection, const Mat4& view, GLuint texture, const std::optional<MapFog>& fog,
              Vec3 camera_js, float time_s, const std::vector<Puddle>& puddles);

private:
    void ensure_program();
    GLuint program_ = 0, vao_ = 0, vbo_ = 0;
    GLint u_projection_ = -1, u_view_ = -1, u_texture_ = -1, u_world_ = -1, u_js_ = -1, u_size_ = -1, u_angle_ = -1,
          u_alpha_ = -1, u_time_ = -1, u_camera_ = -1, u_fog_use_ = -1, u_fog_near_ = -1, u_fog_far_ = -1,
          u_fog_color_ = -1;
};
