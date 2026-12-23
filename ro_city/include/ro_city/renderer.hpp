#pragma once

#include "ro_city/casters.hpp"
#include "ro_city/city.hpp"

#include <memory>

namespace ro_city {

// How one frame is drawn. The matrices are ro_client's (world.hpp Camera):
// world space to eye space with its mirrored Z, then to clip space.
struct Frame {
    Mat4 projection{}, view{};
    double time = 0; // seconds, for water, leaves and all that turns
    float hour = -1; // on the town's clocks; below 0 they run by the seconds. light_by() sets it

    Vec3 sun_direction{0.45f, 0.75f, -0.48f}; // towards the sun
    Vec3 sun_color{2.45f, 2.18f, 1.72f};
    Vec3 sky_color{0.80f, 0.86f, 0.92f};    // ambient light from above
    Vec3 ground_color{0.44f, 0.41f, 0.32f}; // and from below
    float exposure = 1;

    // The sky behind the city, as it is shown: high up (or far down, beyond
    // the edge of the map) and at the horizon.
    Vec3 zenith{0.25f, 0.53f, 0.86f}, horizon{0.58f, 0.80f, 0.95f};

    // sky.hpp light_by() sets these, and the light above. All 0..1.
    float cover = 0.15f;                // clouds, whose shadows drift over the ground
    bool clouds = true;                 // false under a roof: no cloud shadows at all
    float glow = 0;                     // lamps, fires and windows
    float wet = 0, lying_snow = 0;      // on the ground
    float rain = 0, snowfall = 0;       // falling: draw_weather() and rings on the water
    float mist = 0;
    Vec3 mist_color{0.74f, 0.77f, 0.79f};
    std::array<float, 4> tone{1.05f, 1.0f, 0.90f, 0.16f}; // a tint for the picture, and how much

    bool shadows = true;
    bool lamp_shadows = true; // the few lamps nearest shadow_center throw shadows too (needs shadows)
    Vec3 shadow_center{}; // the middle of the part of the city that gets shadows
    float shadow_radius = 400;

    bool fog = false;
    float fog_near = 600, fog_far = 1600;
    Vec3 fog_color{0.80f, 0.86f, 0.90f};

    // Buildings and trees between the eye and these points turn see-through.
    bool fade = false;
    std::array<Vec3, 4> fade_targets{};
    int fade_count = 1;
    float fade_radius = 25, fade_opacity = 0.3f;

    std::array<bool, layer_count> layers{true, true, true, true};
};

using GetProc = void* (*)(const char* name); // SDL_GL_GetProcAddress

// Draws a City with OpenGL 3.3 core. Needs a current context for its whole
// life. draw() and draw_water() draw into the framebuffer and viewport that
// are set, with depth test; they leave the program, vertex array, textures,
// blending and face culling changed.
class Renderer {
public:
    // Throws std::runtime_error when the context lacks something.
    Renderer(const City& city, GetProc get_proc);
    ~Renderer();
    Renderer(const Renderer&) = delete;
    Renderer& operator=(const Renderer&) = delete;

    void draw(const Frame& frame);       // ground, buildings, plants; the shadow map first
    // Who throws shadows in the next draw(); none at first.
    void set_casters(const Casters& casters);
    void draw_water(const Frame& frame); // after the units, so it covers their feet
    void draw_weather(const Frame& frame); // rain and snow; last
    // What a picture standing at this place is multiplied by to look as lit
    // as the city round it: 1 by day, dark and bluish by night, warm near a lamp.
    [[nodiscard]] Vec3 light_on(const Frame& frame, const Vec3& place) const;

    struct Stats {
        std::size_t triangles = 0, instances = 0, draw_calls = 0; // the last draw()
        std::size_t texture_bytes = 0;
    };
    [[nodiscard]] const Stats& stats() const;
    // A room, a dungeon, or a town that keeps its own light whatever the hour.
    [[nodiscard]] bool own_light() const;

private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};

} // namespace ro_city
