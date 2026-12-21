#pragma once

// GLSL that several of the city's shaders share (renderer.cpp, tufts.hpp).

// Soft noise over the world, for dirt and for hiding repeats.
#define RO_CITY_NOISE R"(
float hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}
float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
float cloud(vec2 p) { return noise(p) * 0.55 + noise(p * 2.3 + 17.0) * 0.3 + noise(p * 5.1 + 41.0) * 0.15; }
)"

// Clouds, lamps, mist and the way light becomes a colour on the screen.
#define RO_CITY_SKY R"(
const vec3 RO_FIRE = vec3(3.10, 1.67, 0.66), RO_WINDOW = vec3(1.50, 0.83, 0.34);
const float RO_TINT = 1.6; // lights the map places itself: their colour runs 0..1
uniform float u_time, u_exposure, u_cover, u_glow, u_wet, u_snow, u_mist, u_rain;
uniform vec3 u_mist_color;
uniform vec4 u_tone; // colour and how much of it
uniform sampler2D u_lamp_map; // LampGrid: for each slot a layer of places and reaches, then one of the way a window looks; w: it is a fire
uniform vec3 u_lamps; // its corner, and one over a square's side
const int lamp_slots = 16;
// The lamp in this slot of the square round p; false after the last.
bool lamp_near(vec3 p, int slot, out vec4 place, out vec3 color, out vec4 way) {
    ivec2 size = textureSize(u_lamp_map, 0), square = ivec2(floor((p.xz - u_lamps.xy) * u_lamps.z));
    size.y /= lamp_slots * 2;
    if (u_glow <= 0.0 || any(lessThan(square, ivec2(0))) || any(greaterThanEqual(square, size))) return false;
    place = texelFetch(u_lamp_map, square + ivec2(0, size.y * slot * 2), 0);
    if (place.w <= 0.0) return false;
    way = texelFetch(u_lamp_map, square + ivec2(0, size.y * (slot * 2 + 1)), 0); // a fire flickers
    // A light of the map's own (w 2) keeps its colour and does not flicker.
    color = u_glow * (way.w > 1.5 ? way.xyz * RO_TINT : way.w < 0.5 ? RO_WINDOW : RO_FIRE * (0.86 + 0.09 * sin(u_time * 9.0 + place.x) + 0.05 * sin(u_time * 23.0 + place.z)));
    return true;
}
float grey(vec3 c) { return dot(c, vec3(0.3, 0.59, 0.11)); }
// The shadows of clouds that drift over the town. Those of people must show through them.
float open_sky(vec2 p) {
    float c = cloud(p * 0.0052 + u_time * vec2(0.013, 0.006)), edge = mix(0.74, 0.30, u_cover);
    return 1.0 - smoothstep(edge - 0.10, edge + 0.14, c) * 0.42;
}
vec3 lamplight(vec3 p, vec3 n) {
    vec3 sum = vec3(0.0), color;
    vec4 lamp, way;
    for (int i = 0; i < lamp_slots && lamp_near(p, i, lamp, color, way); ++i) {
        vec3 d = lamp.xyz - p;
        float k = 1.0 - dot(d, d) / (lamp.w * lamp.w);
        if (k <= 0.0) continue;
        vec3 to = normalize(d);
        // A window lights what lies before it, not its own wall.
        float out_of = way.w > 0.5 ? 1.0 : smoothstep(0.0, 0.7, -dot(to, way.xyz));
        sum += color * (k * k * k * out_of * (0.18 + 0.82 * max(dot(n, to), 0.0)));
    }
    return sum;
}
// Film-like: deep shadows, highlights that roll off instead of burning out;
// then a little of the hour's colour: an old town under a brownish day, a blue night.
vec3 developed(vec3 x, vec2 p) {
    x *= u_exposure * 0.60;
    x = clamp(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
    x = mix(x, grey(x) * u_tone.rgb, u_tone.a);
    if (!(dot(x, vec3(1.0)) >= 0.0)) x = vec3(0.0);
    x = pow(max(x, vec3(0.0)), vec3(1.0 / 2.2));
    if (u_mist > 0.0) {
        float drift = cloud(p * 0.011 + u_time * vec2(0.035, 0.012));
        x = mix(x, u_mist_color, clamp(u_mist * (0.45 + 1.0 * drift), 0.0, 0.85));
    }
    return x;
}
// Rings where drops fall on water; xy: the slope.
vec2 rings(vec2 p, float size) {
    vec2 slope = vec2(0.0), cell = floor(p / size);
    for (int y = -1; y <= 1; ++y)
        for (int x = -1; x <= 1; ++x) {
            vec2 c = cell + vec2(x, y);
            float own = hash(c + 3.7), t = u_time * 1.1 + own, born = floor(t);
            t -= born;
            vec2 at = (c + 0.2 + 0.6 * vec2(hash(c + born * 1.7), hash(c + 9.1 + born * 2.3))) * size;
            vec2 d = p - at;
            float r = length(d), off = r - t * size * 0.75;
            slope += d / max(r, 0.01) * sin(off * 22.0 / size) * exp(-off * off * 60.0 / (size * size)) * (1.0 - t);
        }
    return slope;
}
)"
