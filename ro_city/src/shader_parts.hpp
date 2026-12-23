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
// The lamps' light at the lamp, linear (include/ro_city/lamp_light.hpp): a flame about 1900 K,
// a lamp behind glass about 2600 K, a lit room dimmer; through paper a room about 2300 K and a
// lantern's flame about 2100 K; coals about 1400 K; a candle. RO_FIRE is the older name of the flame.
const vec3 RO_FLAME = vec3(7.2, 3.5, 1.25), RO_GLASS = vec3(7.0, 4.3, 2.1), RO_WINDOW = vec3(2.6, 1.45, 0.62), RO_FIRE = RO_FLAME;
const vec3 RO_PAPER = vec3(12.0, 6.7, 2.6), RO_LANTERN = vec3(6.4, 3.45, 1.28), RO_COALS = vec3(3.4, 1.15, 0.2), RO_CANDLE = vec3(8.0, 4.0, 1.3);
const float RO_TINT = 1.6;
// The water's lamp terms were set for lamps a little under half as strong as these.
const float RO_WATER_LAMPS = 0.4; // lights the map places itself: their colour runs 0..1
uniform float u_time, u_exposure, u_cover, u_glow, u_wet, u_snow, u_mist, u_rain;
uniform vec3 u_mist_color;
uniform vec4 u_tone; // colour and how much of it
uniform float u_vivid; // City::day_vivid - 1: how much richer the colours are than the tone leaves them
uniform sampler2D u_lamp_map; // LampGrid: for each slot a layer of places and reaches, then one of the way a window looks; w: its kind (lamp_light.hpp LampKind: 0 window, 1 flame, 2 the map's own, 3 glass, 4 paper window, 5 lantern, 6 coals, 7 candle), plus its shadow layer's tag (lamp_shadow)
uniform vec3 u_lamps; // its corner, and one over a square's side
// The few lamps nearest the middle of the picture throw shadows: where each stands (w: how strongly), and its map.
const int lamp_shadow_slots = 8;
uniform sampler2DArrayShadow u_lamp_shadow_map;
uniform vec4 u_lamp_shadow_place[lamp_shadow_slots];
uniform mat4 u_lamp_shadow_matrix[lamp_shadow_slots];
uniform int u_lamp_shadows; // how many; 0 in programs that do not ask
const int lamp_slots = 16;
uniform sampler2D u_floor_map; // City::floor_light, and City::tile_color beside it to the north
uniform vec4 u_floor;          // one over a map's size in the world; how strong the light; whether there are tile colours
uniform float u_floor_over;    // City::floor_over
vec3 cell_color(vec2 p, float map) {
    float rows = float(textureSize(u_floor_map, 0).y) * 0.5;
    vec2 at = vec2(p.x * u_floor.x, (clamp(p.y * u_floor.y * rows, 0.5, rows - 0.5) + map * rows) / (2.0 * rows));
    return pow(texture(u_floor_map, at).rgb, vec3(2.2));
}
// What the original multiplies its ground tops with (a shaded garden, a reddish square).
// By night only its hue: the ground is dark enough.
vec3 tile_tint(vec3 p) {
    if (u_floor.w <= 0.0) return vec3(1.0);
    vec3 c = cell_color(p.xz, 1.0) * 1.5;
    return c / mix(1.0, max(max(c.r, max(c.g, c.b)), 0.01), clamp(u_glow, 0.0, 1.0));
}
// The light painted on the original's ground, which lit nothing above it: ours fades a little upwards.
vec3 painted_light(vec3 p) {
    if (u_floor.z <= 0.0 || u_floor_over > 0.0) return vec3(0.0);
    return cell_color(p.xz, 0.0) * u_floor.z;
}
// Only an open flame flickers, and gently: a slow breath and a quick shiver.
float flicker(vec3 at) {
    return 0.90 + 0.05 * sin(u_time * 2.3 + at.x * 0.7) + 0.035 * sin(u_time * 9.0 + at.z) + 0.02 * sin(u_time * 23.0 + at.x + at.z);
}
// A lamp's light by its kind (way.w). A flame inside paper or stone sways a little, coals
// breathe slowly, a candle shivers; glass, windows and the map's own lights burn steady.
vec3 lamp_color(vec4 place, vec4 way) {
    int kind = int(way.w + 0.5);
    if (kind == 0) return RO_WINDOW;
    if (kind == 2) return way.xyz * RO_TINT;
    if (kind == 3) return RO_GLASS;
    if (kind == 4) return RO_PAPER;
    if (kind == 5) return RO_LANTERN * (0.96 + 0.03 * sin(u_time * 1.7 + place.x) + 0.015 * sin(u_time * 6.1 + place.z));
    if (kind == 6) return RO_COALS * (0.90 + 0.07 * sin(u_time * 0.8 + place.x * 0.3) + 0.04 * sin(u_time * 2.9 + place.z));
    if (kind == 7) return RO_CANDLE * (0.93 + 0.04 * sin(u_time * 6.3 + place.z) + 0.03 * sin(u_time * 17.0 + place.x));
    return RO_FLAME * flicker(place.xyz);
}
// Windows light only what lies before them.
bool looks_out(vec4 way) { return way.w < 0.5 || abs(way.w - 4.0) < 0.5; }
// The lamp in this slot of the square round p; false after the last.
bool lamp_near(vec3 p, int slot, out vec4 place, out vec3 color, out vec4 way) {
    ivec2 size = textureSize(u_lamp_map, 0), square = ivec2(floor((p.xz - u_lamps.xy) * u_lamps.z));
    size.y /= lamp_slots * 2;
    if (u_glow <= 0.0 || any(lessThan(square, ivec2(0))) || any(greaterThanEqual(square, size))) return false;
    place = texelFetch(u_lamp_map, square + ivec2(0, size.y * slot * 2), 0);
    if (place.w <= 0.0) return false;
    way = texelFetch(u_lamp_map, square + ivec2(0, size.y * (slot * 2 + 1)), 0);
    color = u_glow * lamp_color(place, way);
    return true;
}
// The inverse square of the distance, softened within the lamp's own size and
// brought smoothly to 0 at its reach (lamp_light.hpp lamp_falloff). 1 at the lamp.
float lamp_falloff(float d2, float reach, float size) {
    float x = d2 / (reach * reach), w = clamp(1.0 - x * x, 0.0, 1.0);
    return size * size / (d2 + size * size) * w * w;
}
float lamp_size(vec4 place, vec4 way) {
    int kind = int(way.w + 0.5);
    return kind == 0 ? 9.0 : kind == 1 ? 16.0 : kind == 2 ? max(place.w * 0.22, 6.0) : kind == 3 ? 26.0 : kind == 4 ? 12.0 : kind == 5 ? 12.0 : kind == 6 ? 7.0 : 6.0;
}
// How much of a lamp reaches p past what stands between: 1 for a lamp without a shadow map.
// The layer holding a lamp's map is written into its kind (way.w): kind + (layer + 1) * 0.05
// (renderer.cpp lamp_shadow_tag); a bare kind holds none.
float lamp_shadow(float kind, vec3 lamp, vec3 p, vec3 n) {
    int i = int((kind - floor(kind + 0.5)) * 20.0 + 0.5) - 1;
    if (i >= 0 && i < u_lamp_shadows) {
        vec3 to = lamp - p;
        float far = length(to);
        // Pushed off the surface by more the further from the lamp, as its texels grow.
        vec4 at = u_lamp_shadow_matrix[i] * vec4(p + n * (0.35 + far * 0.012) + to / far * 0.4, 1.0);
        if (at.w <= 0.05) return 1.0; // above the lamp: its map looks down
        vec3 q = at.xyz / at.w * 0.5 + 0.5;
        if (any(lessThan(q.xy, vec2(0.0))) || any(greaterThan(q.xy, vec2(1.0)))) return 1.0;
        float lit = 0.0, turn = 6.2831853 * fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
        for (int k = 0; k < 5; ++k) {
            float r = sqrt((float(k) + 0.5) / 5.0) * 1.6 / 1024.0, a = float(k) * 2.39996323 + turn;
            lit += texture(u_lamp_shadow_map, vec4(q.xy + r * vec2(cos(a), sin(a)), float(i), q.z));
        }
        return mix(1.0, lit / 5.0, u_lamp_shadow_place[i].w);
    }
    return 1.0;
}
float grey(vec3 c) { return dot(c, vec3(0.3, 0.59, 0.11)); }
// The shadows of clouds that drift over the town. Those of people must show through them.
float open_sky(vec2 p) {
    float c = cloud(p * 0.0052 + u_time * vec2(0.013, 0.006)), edge = mix(0.74, 0.30, u_cover);
    return 1.0 - smoothstep(edge - 0.10, edge + 0.14, c) * 0.42;
}
// The lamps on a surface at p facing n, seen from `view`: what lights it
// (into `diffuse`) and what it mirrors (into `shine`; `power` the sharpness of
// its highlights, 0 for none). Leaves (`thin` 1) let light through.
// A window lights what lies before it, not its own wall. A little of each
// pool comes back up off the ground, onto the undersides of what is near.
void lamps_on(vec3 p, vec3 n, vec3 view, float power, float thin, bool shadows, out vec3 diffuse, out vec3 shine) {
    diffuse = painted_light(p), shine = vec3(0.0);
    ivec2 size = textureSize(u_lamp_map, 0), square = ivec2(floor((p.xz - u_lamps.xy) * u_lamps.z));
    size.y /= lamp_slots * 2;
    if (u_glow <= 0.0 || any(lessThan(square, ivec2(0))) || any(greaterThanEqual(square, size))) return;
    for (int i = 0; i < lamp_slots; ++i) {
        vec4 lamp = texelFetch(u_lamp_map, square + ivec2(0, size.y * i * 2), 0);
        if (lamp.w <= 0.0) break;
        vec3 d = lamp.xyz - p;
        float d2 = dot(d, d);
        if (d2 >= lamp.w * lamp.w) continue;
        vec4 way = texelFetch(u_lamp_map, square + ivec2(0, size.y * (i * 2 + 1)), 0);
        vec3 to = d * inversesqrt(max(d2, 1e-4));
        bool window = looks_out(way);
        float k = lamp_falloff(d2, lamp.w, lamp_size(lamp, way)) * (window ? smoothstep(0.0, 0.7, -dot(to, way.xyz)) : 1.0);
        // A paper window lights the ground and walls before it; the eaves over it keep it off the roof.
        if (abs(way.w - 4.0) < 0.5) k *= smoothstep(9.0, 3.0, p.y - lamp.y);
        // A lamp behind glass throws most of its light down (lamp_light.hpp lamp_cone): pools, not a lit plaza.
        if (abs(way.w - 3.0) < 0.5) k *= 0.1 + 0.9 * smoothstep(0.55, 0.95, to.y);
        if (k <= 0.0) continue;
        vec3 color = u_glow * lamp_color(lamp, way);
        float facing = dot(n, to), direct = mix(max(facing, 0.0), facing * 0.35 + 0.55, thin);
        float seen = shadows && !window && direct > 0.0 ? lamp_shadow(way.w, lamp.xyz, p, n) : 1.0;
        diffuse += color * k * (direct * seen + 0.08 * (0.5 - 0.5 * n.y) + 0.012);
        // A lit room is too dim to leave a highlight worth its cost.
        if (power > 0.0 && facing > 0.0 && !window)
            shine += color * k * seen * facing * pow(max(dot(n, normalize(view + to)), 0.0), power) * (power + 8.0) / 25.0;
    }
}
// What the lamps give a surface that does not shine (and the water, which adds its own streaks).
vec3 lamplight(vec3 p, vec3 n) {
    vec3 diffuse, shine;
    lamps_on(p, n, vec3(0.0, 1.0, 0.0), 0.0, 0.0, false, diffuse, shine);
    return diffuse;
}
// Film-like: deep shadows, highlights that roll off instead of burning out;
// then a little of the hour's colour: an old town under a brownish day, a blue night.
vec3 developed(vec3 x, vec2 p) {
    x *= u_exposure * 0.60;
    x = clamp(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14), 0.0, 1.0);
    // The hour's tint takes the dim parts; by night what a lamp lights keeps its own colour.
    x = mix(x, grey(x) * u_tone.rgb, u_tone.a * (1.0 - 0.85 * u_glow * smoothstep(0.20, 0.62, grey(x))));
    x = clamp(mix(vec3(grey(x)), x, 1.0 + u_vivid), 0.0, 1.0);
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
