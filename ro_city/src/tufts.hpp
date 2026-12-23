#pragma once

#include "ro_city/city.hpp"
#include "shader_parts.hpp"

#include <cmath>
#include <vector>

// The shapes and shaders of the small things on the ground (City::tufts):
// one mesh each for grass and stones; every piece has its place, turn, size
// and colour. Used by renderer.cpp only.
namespace ro_city {

inline const char* tuft_vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec3 a_normal;
layout(location = 2) in vec3 a_place;
layout(location = 3) in vec2 a_turn; // angle, size
layout(location = 4) in vec4 a_tint;
uniform mat4 u_projection, u_view, u_shadow;
uniform float u_time, u_shadow_texel;
uniform bool u_stone;
out vec3 v_shadow, v_normal, v_tint, v_world;
out float v_eye_depth, v_lift;
void main() {
    float c = cos(a_turn.x), s = sin(a_turn.x);
    mat3 turn = mat3(c, 0, s, 0, 1, 0, -s, 0, c);
    vec3 p = turn * a_position * a_turn.y;
    v_lift = clamp(a_position.y / 1.8, 0.0, 1.0);
    if (!u_stone) {
        vec2 at = a_place.xz;
        p.xz += 0.22 * v_lift * v_lift * vec2(sin(u_time * 1.6 + at.x * 0.09 + at.y * 0.05),
                                              cos(u_time * 1.2 + at.x * 0.04 - at.y * 0.08));
    }
    vec3 world = a_place + p;
    v_world = world;
    v_normal = turn * a_normal;
    v_tint = a_tint.rgb * a_tint.rgb;
    v_shadow = (u_shadow * vec4(world + vec3(0, u_shadow_texel * 2.0, 0), 1.0)).xyz * 0.5 + 0.5;
    vec4 eye = u_view * vec4(world, 1.0);
    v_eye_depth = -eye.z;
    gl_Position = u_projection * eye;
}
)";

inline const char* tuft_fragment_source = R"(#version 330 core
in vec3 v_shadow, v_normal, v_tint, v_world;
in float v_eye_depth, v_lift;
uniform sampler2DShadow u_shadow_map;
uniform vec3 u_sun_direction, u_sun_color, u_sky, u_ground, u_fog_color;
uniform vec2 u_fog;
uniform bool u_use_shadow, u_use_fog, u_stone;
out vec4 frag_color;
)" RO_CITY_NOISE RO_CITY_SKY R"(
void main() {
    float sun = 1.0;
    vec2 edge = min(v_shadow.xy, 1.0 - v_shadow.xy);
    if (u_use_shadow && min(edge.x, edge.y) > 0.0 && v_shadow.z < 1.0) {
        sun = 0.0;
        for (int i = 0; i < 4; ++i)
            sun += 0.25 * texture(u_shadow_map, vec3(v_shadow.xy + (vec2(i & 1, i >> 1) * 3.0 - 1.5) / 4096.0, v_shadow.z - 0.0005));
    }
    vec3 n = normalize(v_normal);
    float facing = u_stone ? max(dot(n, u_sun_direction), 0.0) : 0.55 + 0.25 * dot(n, u_sun_direction);
    // Dark between the roots, light coming through at the tips.
    float root = u_stone ? 0.8 : mix(0.42, 1.25, v_lift);
    sun *= open_sky(v_world.xz);
    vec3 tint = v_tint * tile_tint(v_world) * mix(1.0, 0.68, u_wet);
    tint = mix(tint, vec3(0.62, 0.66, 0.72), u_snow * (u_stone ? 0.8 : 0.45));
    vec3 lit = tint * root * (mix(u_ground, u_sky, n.y * 0.5 + 0.5) + u_sun_color * facing * sun + lamplight(v_world, n));
    lit = developed(lit, v_world.xz);
    if (u_use_fog) lit = mix(lit, u_fog_color, smoothstep(u_fog.x, u_fog.y, v_eye_depth));
    frag_color = vec4(lit, 1.0);
}
)";

struct TuftVertex {
    Vec3 position, normal;
};

inline Vec3 tuft_unit(Vec3 v) {
    const float l = std::sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    return l > 0 ? Vec3{v[0] / l, v[1] / l, v[2] / l} : Vec3{0, 1, 0};
}

// Bent, pointed blades around a root, in world units; about a third of a cell high.
inline std::vector<TuftVertex> grass_mesh() {
    std::vector<TuftVertex> mesh;
    for (int i = 0; i < 13; ++i) {
        const float k = float(i), a = k * 2.39996f, out = 0.10f + 0.075f * k, width = 0.085f;
        const float tall = 1.75f - 0.065f * k + 0.05f * float(i * 7 % 5), lean = 0.25f + 0.07f * k;
        const Vec3 ahead{std::cos(a), 0, std::sin(a)}, side{-ahead[2], 0, ahead[0]};
        const Vec3 normal = tuft_unit({ahead[0] * 0.45f, 1, ahead[2] * 0.45f});
        const auto at = [&](float t, float w) {
            const float far = out + lean * t * t;
            return TuftVertex{{ahead[0] * far + side[0] * w, tall * t, ahead[2] * far + side[2] * w}, normal};
        };
        const auto l0 = at(0, -width), r0 = at(0, width), l1 = at(0.55f, -width * 0.8f), r1 = at(0.55f, width * 0.8f),
                   tip = at(1, 0);
        for (const auto& v : {l0, r0, r1, l0, r1, l1, l1, r1, tip}) mesh.push_back(v);
    }
    return mesh;
}

inline std::vector<TuftVertex> stone_mesh() {
    std::vector<TuftVertex> mesh;
    constexpr int n = 7;
    const auto ring = [&](int k, float r, float y) {
        k %= n;
        const float a = float(k) * 6.2831853f / n, own = r * (0.8f + 0.07f * float(k * 5 % 4));
        return Vec3{own * std::cos(a), y + 0.012f * float(k * 3 % 5), own * 0.75f * std::sin(a)};
    };
    const auto face = [&](Vec3 a, Vec3 b, Vec3 c) {
        const Vec3 u{b[0] - a[0], b[1] - a[1], b[2] - a[2]}, v{c[0] - a[0], c[1] - a[1], c[2] - a[2]};
        auto normal = tuft_unit({u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]});
        if (normal[1] < 0) normal = {-normal[0], -normal[1], -normal[2]};
        for (const auto& p : {a, b, c}) mesh.push_back({p, normal});
    };
    for (int k = 0; k < n; ++k) {
        const auto a = ring(k, 1, -0.1f), b = ring(k + 1, 1, -0.1f), c = ring(k, 0.75f, 0.42f), d = ring(k + 1, 0.75f, 0.42f);
        face(a, b, d);
        face(a, d, c);
        face(c, d, {0.05f, 0.56f, 0.02f});
    }
    return mesh;
}

} // namespace ro_city
