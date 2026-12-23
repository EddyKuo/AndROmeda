#pragma once

#include "render/math.hpp"

#include "ro/grf.hpp"

#include <optional>
#include <string_view>

// Per-map distance fog from data/fogparametertable.txt, as roBrowserLegacy
// reads it (src/DB/Map/MapDatabase.js parseFogEntry, applied in
// src/Renderer/MapRenderer.js onMapComplete). start and end (near, far) are the table's
// fractions; the shaders scale them by 240 roBrowserLegacy units.
struct MapFog {
    float start = 0, end = 0, factor = 0; // the table's near and far
    Vec3 color{1, 1, 1};
};

// The entry for "<map_name>.rsw" (exact match, as MapTable keys), or nullopt when the
// table or the entry is missing or malformed.
[[nodiscard]] std::optional<MapFog> load_map_fog(const ro::Vfs& files, std::string_view map_name);
// The same from the table's text. Rows whose near or far is not a finite
// number, or with near >= far, are skipped (review client#34).
[[nodiscard]] std::optional<MapFog> parse_map_fog(std::string_view table, std::string_view map_name);

// Whether the haze has a colour of its own: more than white, grey or a hint.
[[nodiscard]] bool has_color(const MapFog& fog);
// That colour at another hour: as dark as the sky over the horizon has become since noon.
[[nodiscard]] Vec3 by_daylight(const Vec3& color, const Vec3& horizon);

// GLSL shared by the map shaders: fog_amount(eye_depth) gives the
// roBrowserLegacy fog factor for a fragment eye_depth world units in front of
// the camera (Ground.fs / Water.fs / SpriteRenderer.fs: smoothstep(near, far,
// gl_FragCoord.z / gl_FragCoord.w) under roBrowserLegacy's perspective(1,
// 1000), Renderer.js). Needs uniforms u_fog_near and u_fog_far (roBrowserLegacy
// units, already times 240).
extern const char* const fog_glsl;
