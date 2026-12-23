#pragma once

// Still water in basins and the water that falls into them: a fountain's
// pool, the top of its bowl, a barrel. Found in the city's own meshes when it
// is read, so that renderer.cpp can draw them with their own shaders. No OpenGL.

#include "ro_city/city.hpp"

#include <string_view>
#include <vector>

namespace ro_city {

// A material that is the face of still water inside a model (not the water layer).
[[nodiscard]] bool is_basin_water(std::string_view material);

struct Basin {
    Vec3 center{};    // the middle of its surface, in world units
    float radius = 0; // from the middle to the farthest corner of the surface
    float depth = 0;  // down to the lowest part of the model under it
    bool closed = false; // its bed is part of the model (a bowl), not the ground under it
    float rim = 0;    // how far from the middle the model's edge at the water's height reaches
};

// Water running over a basin's edge all round and falling into a wider basin below.
struct Spill {
    Vec3 center{};    // of the upper basin; y: where the water leaves its edge
    float lip = 0;    // from the middle to where it leaves
    float drop = 0;   // how far it falls
    float speed = 0;  // outwards as it leaves, units a second
    float lands = 0;  // from the middle to where it meets the water below
    [[nodiscard]] float seconds() const; // how long a drop takes to fall
};

inline constexpr float water_gravity = 70; // units a second squared: a person is about 12 units tall

// Every basin of the city: one per water face of each placed model.
[[nodiscard]] std::vector<Basin> find_basins(const City& city);
// A basin that stands above a wider one, inside it, spills into it.
[[nodiscard]] std::vector<Spill> find_spills(const std::vector<Basin>& basins);

// Drops of spray where a spill lands. Each is thrown up and falls back in its
// own time, then is thrown again from another place, so the loop never shows.
// renderer.cpp's spray shader does the same sums.
struct Drop {
    float angle = 0;  // round the spill's middle, radians
    float out = 0;    // from where the spill lands, outwards
    float up = 0;     // over the water
    float alpha = 0;  // 0 when it leaves and when it falls back
};
[[nodiscard]] float drop_period(int drop);
[[nodiscard]] Drop drop_at(int drop, double seconds);

// Rings that run out from where a spill lands: the radius of ring k (0, 1, 2)
// as a distance from the landing line, and how strong it still is.
inline constexpr float ring_period = 1.6f, ring_speed = 5.5f;
[[nodiscard]] float ring_distance(int ring, double seconds);
[[nodiscard]] float ring_strength(int ring, double seconds);

// A mirror at height y: the view of the world seen in it, and a projection
// whose near plane lies on the water, so nothing below it is drawn (an
// oblique near plane, E. Lengyel 2005).
[[nodiscard]] Mat4 mirrored_view(const Mat4& view, float y);
[[nodiscard]] Mat4 clipped_projection(const Mat4& projection, const Mat4& view, float y);
[[nodiscard]] Mat4 inverse(const Mat4& m);

} // namespace ro_city
