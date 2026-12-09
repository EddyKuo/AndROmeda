#pragma once

#include "app/hd_pack.hpp"
#include "render/map_fog.hpp"
#include "render/math.hpp"

#include "ro/grf.hpp"
#include "ro/terrain.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <map>
#include <optional>
#include <vector>

// Animated water after roBrowserLegacy src/Renderer/Map/Water.js (+ Water.vs,
// Water.fs): each surface vertex rises and falls on a sine of its position and
// time, and the texture cycles through data/texture/워터/water{type}00..31.jpg.
// Every GND water zone is its own region with its own settings.
class MapWater {
public:
    MapWater(const ro::Vfs& files, const ro::Ground& ground);
    ~MapWater();
    MapWater(const MapWater&) = delete;
    MapWater& operator=(const MapWater&) = delete;

    // time_ms: map clock in milliseconds. Depth tested, no depth writes,
    // alpha blended.
    void draw(const Mat4& projection, const Mat4& view, double time_ms, const std::optional<MapFog>& fog);

    [[nodiscard]] std::size_t regions() const { return regions_.size(); }
    [[nodiscard]] std::size_t missing_textures() const { return missing_; }
    // hd_pack.hpp (MapRenderer::switch_hd_layer): frees the water textures
    // and reads them again from `layer` (null: the originals) as they are
    // drawn, one per frame of the cycle as at load.
    void set_hd_layer(const ro::Vfs* layer);

    // Frame of the texture cycle and wave phase (degrees) at time_ms, as
    // Water.js render computes them; exposed for tracing.
    struct Phase {
        int texture = 0;
        float offset = 0;
    };
    [[nodiscard]] static Phase phase(const ro::GroundWater& water, double time_ms);

private:
    struct Region {
        ro::GroundWater settings;
        GLint first = 0;
        GLsizei count = 0;
        float opacity = 0.8f;
    };
    GLuint texture(int type, int frame);

    const ro::Vfs& files_;
    const ro::Vfs* hd_files_ = hd_pack::active(); // hd_pack.hpp, as MapRenderer
    GLuint program_ = 0, vao_ = 0, vbo_ = 0, white_ = 0;
    GLint u_projection_, u_view_, u_texture_, u_wave_height_, u_wave_pitch_, u_offset_, u_opacity_, u_fog_use_,
        u_fog_near_, u_fog_far_, u_fog_color_;
    std::vector<Region> regions_;
    std::map<std::pair<int, int>, GLuint> textures_;
    std::size_t missing_ = 0;
};
