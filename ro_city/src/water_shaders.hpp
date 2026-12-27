#pragma once

// The shaders of still water in basins and of the water falling into them
// (water.hpp). renderer.cpp links them; the basin's vertices go through its
// vertex_source like any model's.

#include "shader_parts.hpp"

namespace ro_city::water_glsl {

// What basins, spills and the mirror tell every one of these shaders.
#define RO_CITY_BASINS R"(
const int basin_slots = 8, spill_slots = 4;
uniform vec4 u_basins[basin_slots];   // middle of the surface, radius
uniform vec4 u_basin_beds[basin_slots]; // depth; 0 for an empty slot
uniform vec4 u_spills[spill_slots];   // middle (y: the water it falls into), where it lands
uniform vec4 u_spill_shapes[spill_slots]; // lip, drop, speed, seconds to fall; 0 for an empty slot
uniform vec3 u_zenith, u_horizon;
float own(float n, float k) { return fract(sin(n * 12.9898 + k * 78.233) * 43758.5453); }
const float water_gravity = 70.0;
// The picture under the water, copied before the water was drawn; x: there is one, y: how far waves bend it.
uniform sampler2D u_scene;
uniform vec4 u_refract;
// The sky as the backdrop draws it, in the picture's own colours.
vec3 sky_seen(vec3 way, vec2 p) {
    vec3 color = mix(u_horizon, u_zenith, smoothstep(0.0, 0.75, abs(way.y)));
    float c = cloud(way.xz / (abs(way.y) + 0.12) * 3.2 + p * 0.002 + u_time * vec2(0.012, 0.005));
    float edge = mix(0.60, 0.35, u_cover);
    return mix(color, u_horizon * 0.6 + grey(u_horizon) * 0.5, 0.65 * smoothstep(edge, edge + 0.28, c));
}
)"

// Still water in a basin. It is drawn over what lies under it with two
// colours (dual source blending): what it gives off itself, and how much of
// the bottom shows through, each channel apart, so the bottom turns
// blue-green with depth instead of only darker.
inline const char* basin_fragment = R"(#version 330 core
in vec3 v_world, v_normal, v_shadow;
in vec2 v_uv;
in vec4 v_color;
in float v_eye_depth, v_height;
uniform sampler2DShadow u_shadow_map;
uniform sampler2D u_wave_map, u_reflection;
uniform vec3 u_eye, u_sun_direction, u_sun_color, u_sky, u_ground, u_fog_color;
uniform vec2 u_fog;
uniform vec4 u_view_box, u_mirror; // the viewport; the mirror's height, whether there is one, how far it bends
uniform vec3 u_basin_color; // City::basin_color
uniform bool u_use_fog, u_use_shadow;
layout(location = 0, index = 0) out vec4 frag_color;
layout(location = 0, index = 1) out vec4 frag_through;
)" RO_CITY_NOISE RO_CITY_SKY RO_CITY_BASINS R"(
vec3 ripples(vec2 p, float size, float turn, vec2 drift) {
    float c = cos(turn), s = sin(turn);
    vec3 w = texture(u_wave_map, (mat2(c, s, -s, c) * p + drift * u_time) / size).xyz * 2.0 - 1.0;
    return vec3(mat2(c, -s, s, c) * w.xy, w.z);
}
// Light caught by the moving surface on the floor: bright threads where two
// sheets of waves meet.
float caustic(vec2 p) {
    float a = texture(u_wave_map, p / 17.0 + u_time * vec2(0.021, 0.034)).z;
    float b = texture(u_wave_map, mat2(0.8, 0.6, -0.6, 0.8) * p / 13.0 - u_time * vec2(0.027, 0.018)).z;
    float c = texture(u_wave_map, p / 7.3 + u_time * vec2(-0.05, 0.04)).z;
    float k = 1.0 - abs(a - b) * 3.2 - 0.25 * abs(c - 0.5);
    return pow(clamp(k, 0.0, 1.0), 5.0);
}
void main() {
    vec2 p = v_world.xz;
    float depth = 3.0, closed = 0.0;
    for (int i = 0; i < basin_slots; ++i) {
        vec4 b = u_basins[i];
        if (u_basin_beds[i].x > 0.0 && abs(v_world.y - b.y) < 0.8 && distance(p, b.xz) < b.w + 0.5) depth = u_basin_beds[i].x, closed = u_basin_beds[i].y;
    }
    // Small waves: four sizes that drift apart, so no repeat shows.
    vec3 a = ripples(p, 29.0, 0.4, vec2(0.9, 1.6)), b = ripples(p, 17.0, -0.7, vec2(-1.3, 0.8));
    vec3 c = ripples(p, 9.3, 1.3, vec2(0.6, -1.4)), d = ripples(p, 4.9, -1.9, vec2(-0.9, -0.7));
    vec2 slope = a.xy * 0.35 + b.xy * 0.35 + c.xy * 0.30 + d.xy * 0.22;
    float height = a.z * 0.4 + b.z * 0.3 + c.z * 0.3;
    // Where a spill lands: the water is broken, rings run out and foam floats.
    float foam = 0.0, stir = 0.0;
    for (int i = 0; i < spill_slots; ++i) {
        vec4 s = u_spills[i], shape = u_spill_shapes[i];
        if (shape.x <= 0.0 || abs(v_world.y - s.y) > 0.8) continue;
        vec2 out_way = p - s.xz;
        float r = length(out_way), off = r - s.w, angle = atan(out_way.y, out_way.x);
        out_way /= max(r, 0.001);
        float uneven = 0.55 + 0.45 * noise(vec2(angle * 9.0, u_time * 0.6));
        float near = exp(-off * off * 0.30);
        // A train of short waves, and three rings that run out and die (water.hpp ring_*).
        float wave = 0.0;
        wave += cos(abs(off) * 2.4 - u_time * 10.0) * exp(-abs(off) * 0.22) * 0.55;
        for (int k = 0; k < 3; ++k) {
            float phase = fract(u_time / 1.6 + float(k) / 3.0), at = 5.5 * 1.6 * phase;
            float strong = (1.0 - phase) * (1.0 - phase) * min(phase / 0.08, 1.0), x = abs(off) - at;
            wave += -2.0 * x * exp(-x * x * 1.4) * strong * 1.6;
        }
        slope += out_way * sign(off + 1e-4) * wave * uneven;
        // Churned near where it lands: many small waves every way.
        vec3 e = ripples(p * 2.3, 3.1, 0.3, vec2(4.0, -6.0)), f = ripples(p * 1.7, 2.3, 2.1, vec2(-5.0, 3.0));
        slope += (e.xy + f.xy) * near * 1.6;
        stir = max(stir, near);
        float bubbles = noise(p * 1.9 + vec2(u_time * 0.5, -u_time * 0.4)) * 0.6 + noise(p * 4.7 - u_time * 0.8) * 0.4;
        foam = max(foam, smoothstep(0.42, 0.78, bubbles * (0.7 + 0.5 * uneven)) * exp(-off * off * 0.35) * 0.80);
        // Foam carried out on the rings, thinning.
        float trail = smoothstep(0.45, 0.85, noise(vec2(angle * 14.0, r * 0.9 - u_time * 1.2))) * exp(-max(off, 0.0) * 0.35) * step(0.0, off);
        foam = max(foam, trail * 0.22 * smoothstep(0.58, 0.78, bubbles));
    }
    if (u_rain > 0.01) slope += u_rain * 0.6 * (rings(p, 3.0) + rings(p + 17.0, 4.5));
    vec3 n = normalize(vec3(-slope.x * 0.28, 1.0, -slope.y * 0.28));
    vec3 view = normalize(u_eye - v_world);
    float facing = clamp(dot(n, view), 0.0, 1.0);
    float fresnel = 0.02 + 0.98 * pow(1.0 - facing, 5.0);

    float sun = open_sky(p);
    if (u_use_shadow && v_shadow.z < 1.0) {
        float lit = 0.0;
        for (int i = 0; i < 4; ++i)
            lit += 0.25 * texture(u_shadow_map, vec3(v_shadow.xy + slope * 0.0008 + (vec2(i & 1, i >> 1) * 3.0 - 1.5) / 4096.0, v_shadow.z - 0.001));
        sun *= lit;
    }
    vec3 lamps = lamplight(v_world, vec3(0.0, 1.0, 0.0)) * RO_WATER_LAMPS;
    // Light into the water and out again, red lost first.
    float bent = sqrt(1.0 - (1.0 - facing * facing) / 1.77); // cosine under the surface
    float path = depth / max(bent, 0.15);
    vec3 through = exp(-vec3(0.24, 0.075, 0.055) * path);
    vec3 scatter = vec3(0.020, 0.060, 0.062) * (u_sky + u_sun_color * 0.35 * sun) + vec3(0.03, 0.05, 0.05) * lamps;
    vec3 body = developed(scatter * 1.4 * u_basin_color, p);

    // What it mirrors: the picture drawn from under the water, or else the sky.
    vec3 back = reflect(-view, n);
    vec3 mirrored = sky_seen(back, p);
    if (u_mirror.y > 0.5 && abs(v_world.y - u_mirror.x) < 0.8) {
        vec2 at = (gl_FragCoord.xy - u_view_box.xy) / u_view_box.zw;
        at += n.xz * u_mirror.z * clamp(260.0 / v_eye_depth, 0.4, 2.5);
        mirrored = texture(u_reflection, clamp(at, vec2(0.001), vec2(0.999))).rgb;
    }
    // The sun broken into sparks, and lamps drawn out into streaks.
    vec3 half_way = normalize(view + u_sun_direction);
    float spark = max(dot(n, half_way), 0.0);
    vec3 shine = u_sun_color * sun * (pow(spark, 1100.0) * 9.0 + pow(spark, 140.0) * 0.35);
    vec4 lamp, way;
    vec3 tint;
    for (int i = 0; i < lamp_slots && lamp_near(v_world, i, lamp, tint, way); ++i) {
        vec3 to = lamp.xyz - v_world;
        float k = 1.0 - dot(to, to) / (lamp.w * lamp.w);
        if (k > 0.0) shine += tint * RO_WATER_LAMPS * k * k * pow(max(dot(n, normalize(view + normalize(to))), 0.0), 240.0) * 1.1;
    }
    vec3 glints = developed(shine, p);

    // The floor, lit through the waves.
    vec2 floor_at = p - view.xz / max(view.y, 0.2) * depth * 0.75;
    float lines = caustic(floor_at) * sun * smoothstep(-0.05, 0.3, u_sun_direction.y);
    vec3 floor_light = u_basin_color * through * clamp(0.78 + 0.55 * lines + 0.06 * height, 0.0, 1.0);

    vec3 own_light = mix(body * (1.0 - through), mirrored, fresnel) + glints;
    vec3 shows = (1.0 - fresnel) * floor_light;
    if (closed > 0.5) {
        // A bowl: its inside is not drawn from here, so the water draws its stone floor itself,
        // as dark as wet stone under water; lamps only warm it.
        vec3 stone = vec3(0.26, 0.26, 0.23) * (u_sky * 0.7 + u_sun_color * sun * max(u_sun_direction.y, 0.0) * (0.6 + 0.9 * lines) + lamps * 0.30);
        own_light += (1.0 - fresnel) * developed(stone, p) * floor_light;
        shows = vec3(0.0);
    } else if (u_refract.x > 0.5) {
        // The floor bent by the waves, deeper water bending it further.
        vec2 at = (gl_FragCoord.xy - u_view_box.xy) / u_view_box.zw + n.xz * u_refract.y * clamp(depth / 6.0, 0.3, 1.5) * clamp(260.0 / v_eye_depth, 0.4, 2.5);
        own_light += shows * texture(u_scene, clamp(at, vec2(0.001), vec2(0.999))).rgb;
        shows = vec3(0.0);
    }
    // Foam is white and hides the floor; churned water is paler.
    float churn = stir * 0.25;
    own_light = mix(own_light, developed((u_sky * 0.55 + u_sun_color * 0.40 * sun + lamps * 0.8) * 0.55, p), clamp(foam + churn, 0.0, 1.0));
    shows *= 1.0 - clamp(foam + churn, 0.0, 1.0);
    if (u_use_fog) {
        float f = smoothstep(u_fog.x, u_fog.y, v_eye_depth);
        own_light = mix(own_light, u_fog_color, f);
        shows *= 1.0 - f;
    }
    frag_color = vec4(own_light, 1.0);
    frag_through = vec4(shows, 0.0);
}
)";

// The water layer: rivers, ponds and moats, with how deep the bed lies and how
// far the bank is (Shore), and how it runs (river.hpp current()). Drawn like a
// basin: what it gives off, and how much of the bed shows through, each
// channel apart.
inline const char* layer_fragment = R"(#version 330 core
in vec3 v_world, v_normal, v_shadow;
in vec2 v_uv;
in vec4 v_color;
in float v_eye_depth;
uniform sampler2DShadow u_shadow_map;
uniform sampler2D u_wave_map, u_shore_map, u_reflection; // slope, height; depth, distance to the bank
uniform sampler2D u_flow_map; // velocity x, z in units a second, white water
uniform vec4 u_color, u_shore, u_view_box, u_mirror;
uniform vec4 u_falls[4]; // where falls land: x, the water's height, z, how wide; w 0: none
uniform vec3 u_eye, u_sun_direction, u_sun_color, u_sky, u_ground, u_fog_color;
uniform vec2 u_fog;
uniform bool u_use_fog, u_use_shadow;
layout(location = 0, index = 0) out vec4 frag_color;
layout(location = 0, index = 1) out vec4 frag_through;
)" RO_CITY_NOISE RO_CITY_SKY RO_CITY_BASINS R"(
// One sheet of ripples, `size` units across, drifting; its slope and height.
vec3 ripples(vec2 p, float size, float turn, vec2 drift) {
    float c = cos(turn), s = sin(turn);
    vec3 w = texture(u_wave_map, (mat2(c, s, -s, c) * p + drift * u_time) / size).xyz * 2.0 - 1.0;
    return vec3(mat2(c, -s, s, c) * w.xy, w.z);
}
// Patches of froth; the current carries them and draws them out.
float froth(vec2 q) { return noise(q * 0.32) * 0.55 + noise(q * 0.85 + 7.0) * 0.3 + noise(q * 2.6 + 3.0) * 0.15; }
void main() {
    vec2 p = v_world.xz, at_bed = (p - u_shore.xy) * u_shore.zw, bed = texture(u_shore_map, at_bed).rg;
    float depth = max(bed.x, 0.0), bank = bed.y;
    // The current carries the ripples: two copies half a cycle apart, each pulled along and
    // then set back while the other shows (a flow map); still water gives the same twice.
    vec3 flow = texture(u_flow_map, at_bed).xyz;
    vec2 v = flow.xy;
    float fast = length(v), white = flow.z, runs = smoothstep(0.3, 2.5, fast);
    const float cycle = 1.7;
    float t0 = fract(u_time / cycle + noise(p * 0.021) * 0.7), t1 = fract(t0 + 0.5);
    float w0 = 1.0 - abs(2.0 * t0 - 1.0), w1 = 1.0 - w0, keep = mix(1.0, inversesqrt(w0 * w0 + w1 * w1), runs);
    vec2 o0 = v * (t0 - 0.5) * cycle, o1 = v * (t1 - 0.5) * cycle;
    float calm = 1.0 - runs; // the wind's own drift, where the current does not take over
    // The current wanders, and is slower along the banks.
    vec2 bent_p = p + 9.0 * (vec2(cloud(p * 0.014), cloud(p * 0.014 + 50.0)) - 0.5);
    float open = smoothstep(0.0, 28.0, bank), gusts = 0.55 + 0.9 * cloud(p * 0.010 + u_time * vec2(0.020, 0.028));
    vec3 a = ripples(bent_p - o0, 139.0, 0.30, vec2(1.2, 4.6) * calm) * w0 + ripples(bent_p - o1, 139.0, 0.30, vec2(1.2, 4.6) * calm) * w1;
    vec3 b = ripples(bent_p - o0, 71.0, -0.55, vec2(-1.6, 4.0) * calm) * w0 + ripples(bent_p - o1, 71.0, -0.55, vec2(-1.6, 4.0) * calm) * w1;
    vec3 c = ripples(p - o0, 33.0, 0.95, vec2(1.9, 2.9) * calm) * w0 + ripples(p - o1, 33.0, 0.95, vec2(1.9, 2.9) * calm) * w1;
    vec3 d = ripples(p - o0, 17.0, -1.25, vec2(-1.5, 2.2) * calm) * w0 + ripples(p - o1, 17.0, -1.25, vec2(-1.5, 2.2) * calm) * w1;
    vec3 e = ripples(p, 7.7, 2.1, vec2(0.8, -1.9));
    a *= keep, b *= keep, c *= keep, d *= keep;
    float height = a.z * 0.5 + b.z * 0.3 + c.z * 0.2;
    vec2 slope = (a.xy * 0.50 + b.xy * 0.55 + (c.xy * 0.50 + d.xy * 0.35 + e.xy * 0.22) * gusts) * mix(0.55, 1.0, open) * (1.0 + 0.5 * u_rain);
    // Broken water: short choppy waves where it runs fast past the banks, piers and shallows.
    vec3 f0 = ripples((p - o0) * 1.9, 5.3, 0.7, vec2(0.0)), f1 = ripples((p - o1) * 1.9, 5.3, 0.7, vec2(0.0));
    slope += (f0.xy * w0 + f1.xy * w1) * keep * white * 1.3 + (c.xy + d.xy) * 0.35 * runs * smoothstep(1.0, 10.0, fast);
    // Where a fall lands: rings run out, the water is churned and foams.
    float churn = 0.0;
    for (int i = 0; i < 4; ++i) {
        vec4 f = u_falls[i];
        if (f.w <= 0.0) continue;
        vec2 out_way = p - f.xz;
        float r = length(out_way), near = exp(-r * r / (f.w * f.w));
        out_way /= max(r, 0.001);
        float wave = 0.0;
        for (int k = 0; k < 3; ++k) {
            float phase = fract(u_time / 1.2 + float(k) / 3.0), x = r - f.w * (0.4 + 2.2 * phase);
            wave += -2.0 * x * exp(-x * x * 0.35) * (1.0 - phase) * (1.0 - phase);
        }
        slope += out_way * wave * 0.9 * exp(-r / (f.w * 2.5));
        vec3 g = ripples(p * 2.3, 3.1, 0.3, vec2(4.0, -6.0)), h = ripples(p * 1.7, 2.3, 2.1, vec2(-5.0, 3.0));
        slope += (g.xy + h.xy) * near * 1.8;
        churn = max(churn, near);
    }
    if (u_rain > 0.01) slope += u_rain * 0.55 * (rings(p, 5.0) + rings(p + 31.0, 8.0));
    vec3 n = normalize(vec3(-slope.x * 0.42, 1.0, -slope.y * 0.42));
    vec3 view = normalize(u_eye - v_world);
    float facing = clamp(dot(n, view), 0.0, 1.0), fresnel = 0.02 + 0.98 * pow(1.0 - facing, 5.0);
    float sun = open_sky(p);
    if (u_use_shadow && v_shadow.z < 1.0) {
        vec2 at = v_shadow.xy + slope * 0.0016; // the surface bends a shadow's edge
        float lit = 0.0;
        for (int i = 0; i < 4; ++i)
            lit += 0.25 * texture(u_shadow_map, vec3(at + (vec2(i & 1, i >> 1) * 4.0 - 2.0) / 4096.0, v_shadow.z - 0.001));
        sun *= mix(0.25, 1.0, lit);
    }
    // Light lost on its way to the bed and back: red first, then blue.
    vec3 light = u_sky + u_sun_color * 0.45 * sun + lamplight(v_world, n) * 0.6 * RO_WATER_LAMPS;
    vec3 thin = vec3(0.105, 0.140, 0.085), thick = mix(vec3(0.016, 0.055, 0.056), vec3(0.030, 0.085, 0.074), cloud(p * 0.018));
    vec3 color = mix(thick, thin, exp(-depth * 0.16)) * light * (1.0 + 0.75 * height);
    color *= u_color.rgb / vec3(0.08, 0.25, 0.32); // as ro_city_export writes it; a bluer sea has its own (blender/town_light.py)
    // The sun broken into sparks; lamps leave long streaks.
    float spark = max(dot(n, normalize(view + u_sun_direction)), 0.0);
    color += u_sun_color * sun * (pow(spark, 700.0) * 2.2 + pow(spark, 60.0) * 0.06);
    vec4 lamp, way;
    vec3 tint;
    for (int i = 0; i < lamp_slots && lamp_near(v_world, i, lamp, tint, way); ++i) {
        vec3 to = lamp.xyz - v_world;
        float k = 1.0 - dot(to, to) / (lamp.w * lamp.w);
        if (k > 0.0) color += tint * RO_WATER_LAMPS * k * pow(max(dot(n, normalize(view + normalize(to))), 0.0), 120.0) * 0.8;
    }
    // The sky in the water, brighter where its clouds are; or the town over it, drawn from under it.
    vec3 back = reflect(-view, n);
    float clouds = cloud(back.xz / max(back.y, 0.25) * 1.6 + p * 0.004 + u_time * 0.02);
    vec3 sky = u_sky * (fresnel * (0.8 + 1.1 * clouds) + 0.060 * smoothstep(0.30, 0.75, clouds));
    vec3 own_light;
    if (u_mirror.y > 0.5 && abs(v_world.y - u_mirror.x) < 0.8) {
        vec2 at = (gl_FragCoord.xy - u_view_box.xy) / u_view_box.zw + n.xz * u_mirror.z * clamp(260.0 / v_eye_depth, 0.4, 2.5);
        vec3 mirrored = texture(u_reflection, clamp(at, vec2(0.001), vec2(0.999))).rgb;
        // The mirror is smooth: the waves still break it into light and dark.
        own_light = mix(developed(color + u_sky * 0.060 * smoothstep(0.30, 0.75, clouds), p), mirrored * (0.75 + 0.5 * clouds),
                        clamp(fresnel * 1.6 + 0.04, 0.0, 1.0));
    } else {
        own_light = developed(color + sky, p);
    }
    // How much of the bed shows: little where it is deep, and bluer.
    // The colour's fourth number is 0.7 as ro_city_export writes it; less is clearer water.
    float body = clamp(mix(0.30, 0.94, 1.0 - exp(-depth * 0.30)) * (u_color.a / 0.7) + fresnel * 0.4, 0.0, 1.0);
    vec3 shows = (1.0 - body) * exp(-vec3(0.10, 0.035, 0.025) * depth);
    own_light *= body;
    if (u_refract.x > 0.5) {
        vec2 at = (gl_FragCoord.xy - u_view_box.xy) / u_view_box.zw + n.xz * u_refract.y * 1.6 * clamp(260.0 / v_eye_depth, 0.4, 2.5);
        own_light += shows * texture(u_scene, clamp(at, vec2(0.001), vec2(0.999))).rgb;
        shows = vec3(0.0);
    }
    // Broken foam along the bank, coming and going with the ripples.
    float lap = 2.2 + 1.5 * sin(u_time * 0.9 + cloud(p * 0.05) * 12.0) + 1.5 * height;
    float broken = noise(bent_p * 0.9 + u_time * 0.25) * 0.6 + noise(p * 2.1 - u_time * 0.3) * 0.4;
    float foam = (1.0 - smoothstep(lap * 0.4, lap + 1.6, bank)) * smoothstep(0.42, 0.72, broken);
    foam = clamp(foam * 0.55 + 0.35 * smoothstep(0.62, 0.95, height + 0.25 * c.z) * open, 0.0, 1.0);
    // White water carried down the current in streaks, and the froth where a fall lands.
    float drawn = froth(p - o0) * w0 + froth(p - o1) * w1;
    float beads = smoothstep(0.30, 0.70, noise((p - o0) * 2.9) * w0 + noise((p - o1) * 2.9 + 5.0) * w1); // froth is bubbles
    float bubbles = noise(p * 1.3 - v * u_time * 0.2 + u_time * 0.4) * 0.6 + noise(p * 3.7 + u_time * vec2(0.6, -0.5)) * 0.4;
    foam = max(foam, white * smoothstep(0.60 - 0.28 * white, 0.80, drawn) * (0.5 + 0.5 * beads) * 0.9);
    foam = max(foam, churn * smoothstep(0.35, 0.70, bubbles) * 0.95);
    foam = max(foam, smoothstep(0.62, 0.9, drawn) * beads * 0.25 * runs * smoothstep(3.0, 14.0, fast)); // flecks on fast water
    own_light = mix(own_light, developed(vec3(0.50, 0.54, 0.50) * light * 0.55, p), foam);
    shows *= 1.0 - foam;
    if (u_use_fog) {
        float f = smoothstep(u_fog.x, u_fog.y, v_eye_depth);
        own_light = mix(own_light, u_fog_color, f);
        shows *= 1.0 - f;
    }
    // Fade out over land at the edge of the mesh.
    float here = smoothstep(-0.2, 0.5, bed.x + 0.35);
    frag_color = vec4(own_light * here, 1.0);
    frag_through = vec4(mix(vec3(1.0), shows, here), 0.0);
}
)";

// A fall: a ribbon of water down the ground from a spring (river.hpp). Its
// vertices come from renderer.cpp: where they lie, which way the sheet faces,
// and its run: across (-1..1), seconds since the spring, how steep, how far
// from the spring.
inline const char* fall_sheet_vertex = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec3 a_normal;
layout(location = 2) in vec4 a_run;
uniform mat4 u_projection, u_view, u_shadow;
uniform float u_shadow_texel;
out vec3 v_world, v_normal, v_shadow;
out vec4 v_run;
out float v_eye_depth;
void main() {
    v_world = a_position;
    v_normal = a_normal;
    v_run = a_run;
    vec4 shadow = u_shadow * vec4(a_position + a_normal * u_shadow_texel * 1.5, 1.0);
    v_shadow = shadow.xyz * 0.5 + 0.5;
    vec4 eye = u_view * vec4(a_position, 1.0);
    v_eye_depth = -eye.z;
    gl_Position = u_projection * eye;
}
)";

inline const char* fall_sheet_fragment = R"(#version 330 core
in vec3 v_world, v_normal, v_shadow;
in vec4 v_run;
in float v_eye_depth;
uniform sampler2DShadow u_shadow_map;
uniform vec3 u_eye, u_sun_direction, u_sun_color, u_sky, u_fog_color;
uniform vec2 u_fog;
uniform bool u_use_fog, u_use_shadow;
uniform float u_half; // half its widest
out vec4 frag_color;
)" RO_CITY_NOISE RO_CITY_SKY RO_CITY_BASINS R"(
void main() {
    float across = v_run.x * u_half, since = v_run.y, steep = v_run.z, from = v_run.w; // v_run.x: -1..1 over its width
    // A fleck of water keeps its `since - u_time`: streaks run down as fast as the water.
    float t = since - u_time;
    float threads = noise(vec2(across * 0.85, t * 0.9)) * 0.6 + noise(vec2(across * 2.4 + 3.0, t * 2.1)) * 0.4;
    float streak = noise(vec2(across * 1.3, t * 7.0)) * 0.55 + noise(vec2(across * 3.1 + 9.0, t * 15.0)) * 0.45;
    float falling = smoothstep(0.45, 1.6, steep);
    // Ragged edges that move with the water; thin where it springs.
    float side = abs(v_run.x) + (noise(vec2(from * 0.5, t * 2.5)) - 0.5) * 0.45;
    float alpha = (1.0 - smoothstep(0.55, 1.0, side)) * smoothstep(0.0, 4.0, from);
    alpha *= mix(0.62, 0.97, falling) * mix(1.0, smoothstep(0.22, 0.62, threads * 0.7 + streak * 0.5), 0.65 * falling);
    if (alpha < 0.01) discard;
    vec3 view = normalize(u_eye - v_world);
    vec3 n = normalize(v_normal + 0.45 * vec3(streak - 0.5, 0.0, threads - 0.5) * (0.4 + falling));
    // Not over 1 by rounding: pow of a negative is no number.
    float facing = min(abs(dot(n, view)), 1.0), fresnel = 0.03 + 0.97 * pow(1.0 - facing, 5.0);
    float sun = open_sky(v_world.xz);
    if (u_use_shadow && v_shadow.z < 1.0) {
        float lit = 0.0;
        for (int i = 0; i < 4; ++i)
            lit += 0.25 * texture(u_shadow_map, vec3(v_shadow.xy + (vec2(i & 1, i >> 1) * 3.0 - 1.5) / 4096.0, v_shadow.z - 0.001));
        sun *= mix(0.2, 1.0, lit);
    }
    vec3 lamps = (lamplight(v_world, n) + lamplight(v_world, vec3(0.0, 1.0, 0.0)) * 0.5) * RO_WATER_LAMPS;
    vec3 light = u_sky * 0.45 + u_sun_color * sun * (0.22 + 0.4 * max(dot(n, u_sun_direction), 0.0)) + lamps * 0.9;
    // Clear water over the rock where it runs, white where air is beaten into it.
    vec3 clear = light * vec3(0.20, 0.27, 0.27) * (0.75 + 0.5 * streak);
    vec3 froth = light * vec3(0.56, 0.60, 0.60) * (0.80 + 0.35 * streak);
    float aired = clamp(falling * (0.45 + 0.75 * streak) + 0.25 * smoothstep(0.6, 0.9, threads), 0.0, 1.0);
    vec3 color = developed(mix(clear, froth, aired), v_world.xz);
    color = mix(color, sky_seen(reflect(-view, n), v_world.xz), fresnel * 0.5 * (1.0 - aired));
    float spark = pow(max(dot(n, normalize(view + u_sun_direction)), 0.0), 180.0);
    color += developed(u_sun_color * sun * spark * 2.5, v_world.xz);
    if (u_use_fog) color = mix(color, u_fog_color, smoothstep(u_fog.x, u_fog.y, v_eye_depth));
    frag_color = vec4(color * alpha, alpha);
}
)";

// Water running over the bowl's edge all round: a sheet that breaks into
// threads as it falls. One quad strip per spill, made from gl_VertexID.
inline const char* spill_vertex = R"(#version 330 core
uniform mat4 u_projection, u_view;
uniform vec4 u_spill, u_spill_shape; // as u_spills, u_spill_shapes
uniform float u_time;
out vec3 v_world, v_normal;
out vec2 v_along; // round, in units of the lip; seconds since it left
const int around = 160, rows = 14;
void main() {
    int quad = gl_VertexID / 6, corner = gl_VertexID % 6;
    int i = quad % around + ((corner == 1 || corner == 2 || corner == 4) ? 1 : 0);
    int j = quad / around + ((corner == 2 || corner == 4 || corner == 5) ? 1 : 0);
    float angle = 6.2831853 * float(i) / float(around), s = float(j) / float(rows);
    float lip = u_spill_shape.x, drop = u_spill_shape.y, speed = u_spill_shape.z, fall = u_spill_shape.w;
    // Close to the lip the water hugs it, then it falls freely.
    float t = s * s * fall;
    vec2 out_way = vec2(cos(angle), sin(angle));
    float top = u_spill.y + drop;
    float r = lip + speed * t, y = max(top + 0.35 * (1.0 - s) - 0.5 * 70.0 * t * t, u_spill.y);
    v_world = vec3(u_spill.x + out_way.x * r, y, u_spill.z + out_way.y * r);
    // The water goes `speed` outwards and 70 t down: square to that, away from the bowl. (Not by
    // cross products: at the lip they are of parallel vectors, and normalize(vec3(0)) is no number.)
    v_normal = normalize(vec3(out_way.x * 70.0 * t, max(speed, 0.001), out_way.y * 70.0 * t));
    v_along = vec2(angle * lip, t);
    gl_Position = u_projection * u_view * vec4(v_world, 1.0);
}
)";

inline const char* spill_fragment = R"(#version 330 core
in vec3 v_world, v_normal;
in vec2 v_along;
uniform vec3 u_eye, u_sun_direction, u_sun_color, u_sky, u_fog_color;
uniform vec2 u_fog;
uniform bool u_use_fog;
uniform vec4 u_spill, u_spill_shape;
out vec4 frag_color;
)" RO_CITY_NOISE RO_CITY_SKY RO_CITY_BASINS R"(
void main() {
    float fall = u_spill_shape.w, s = v_along.y / max(fall, 0.001);
    // Threads: thick and thin across, streaks running down as fast as the water.
    float across = v_along.x;
    float threads = noise(vec2(across * 1.35, 0.25 * u_time)) * 0.65 + noise(vec2(across * 3.9, 1.0 + 0.4 * u_time)) * 0.35;
    float streak = noise(vec2(across * 6.0, v_along.y * 26.0 - u_time * 26.0)) * 0.55 + noise(vec2(across * 2.2, v_along.y * 11.0 - u_time * 11.0)) * 0.45;
    float body = mix(0.80, threads * 0.9 + streak * 0.5, smoothstep(0.0, 0.45, s));
    float alpha = smoothstep(0.30 + 0.25 * s, 0.62 + 0.20 * s, body) * mix(0.45, 0.80, smoothstep(0.0, 0.35, s)) * (1.0 - 0.3 * s);
    alpha *= 1.0 - smoothstep(0.88, 1.0, s) * 0.6; // into the spray
    alpha *= smoothstep(0.0, 0.03, s + 0.01);
    if (alpha < 0.01) discard;
    vec3 view = normalize(u_eye - v_world);
    vec3 n = normalize(v_normal + vec3(0.0, 0.0, 0.0) + 0.35 * vec3(streak - 0.5, 0.0, threads - 0.5));
    float facing = min(abs(dot(n, view)), 1.0), fresnel = 0.04 + 0.96 * pow(1.0 - facing, 4.0);
    float sun = open_sky(v_world.xz);
    vec3 lamps = (lamplight(v_world, n) + lamplight(v_world, -n) * 0.5) * RO_WATER_LAMPS;
    // Light comes through thin water from behind as much as from before.
    vec3 light = u_sky * 0.55 + u_sun_color * sun * (0.18 + 0.35 * abs(dot(n, u_sun_direction))) + lamps * 0.9;
    vec3 color = developed(light * vec3(0.30, 0.37, 0.38) * (0.8 + 0.5 * streak), v_world.xz);
    color = mix(color, sky_seen(reflect(-view, n), v_world.xz), fresnel * 0.6);
    float spark = pow(max(dot(n, normalize(view + u_sun_direction)), 0.0), 220.0);
    color += developed(u_sun_color * sun * spark * 3.0, v_world.xz);
    if (u_use_fog) color = mix(color, u_fog_color, smoothstep(u_fog.x, u_fog.y, length(u_eye - v_world)));
    frag_color = vec4(color * alpha, alpha * 0.92);
}
)";

// Spray where it lands, and a little mist. Each drop is thrown, falls back and
// is thrown again from elsewhere (water.hpp drop_at); the last ones are mist.
inline const char* spray_vertex = R"(#version 330 core
uniform mat4 u_projection, u_view;
uniform vec4 u_spill, u_spill_shape;
uniform float u_time;
uniform int u_drops; // the rest are mist
uniform float u_burst; // 1 for a fountain; more throws higher and wider, with more mist
out vec2 v_at;
out float v_alpha, v_mist;
out vec3 v_world;
float own(float n, float k) { return fract(sin(n * 12.9898 + k * 78.233) * 43758.5453); }
void main() {
    float n = float(gl_InstanceID);
    bool mist = gl_InstanceID >= u_drops;
    float period = mist ? 2.2 + 1.6 * own(n, 1.0) : 0.42 + 0.30 * own(n, 1.0);
    float phase = u_time / period + own(n, 2.0), loop = floor(phase), age = phase - loop;
    float angle = 6.2831853 * own(n + 0.5, loop), high = 0.12 + 0.40 * own(n, loop + 5.0) * own(n, loop + 6.0);
    float out_by = (own(n, loop + 3.0) - 0.4) * 1.6 + age * (0.6 + 1.4 * own(n, loop + 4.0));
    float up = 0.5 * 70.0 * period * period * age * (1.0 - age) * high;
    float size = 0.07 + 0.11 * own(n, 7.0);
    v_alpha = sin(3.14159 * age);
    up *= u_burst, out_by *= sqrt(u_burst);
    if (mist) {
        out_by = ((own(n, loop + 3.0) - 0.5) * 2.5 + age * 1.5) * u_burst;
        up = (0.4 + age * 3.5) * u_burst;
        size = (2.2 + 2.0 * own(n, 7.0) + age * 2.0) * u_burst;
        v_alpha *= 0.10 * mix(1.0, 1.5, clamp(u_burst - 1.0, 0.0, 1.0));
    }
    vec2 way = vec2(cos(angle), sin(angle));
    vec3 at = vec3(u_spill.x + way.x * (u_spill.w + out_by), u_spill.y + up, u_spill.z + way.y * (u_spill.w + out_by));
    vec2 c = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    v_at = c * 2.0 - 1.0;
    v_mist = mist ? 1.0 : 0.0;
    v_world = at;
    vec4 eye = u_view * vec4(at, 1.0);
    // Drops are drawn out a little along their fall.
    eye.xy += v_at * size * vec2(1.0, mist ? 1.0 : 1.6);
    gl_Position = u_projection * eye;
}
)";

inline const char* spray_fragment = R"(#version 330 core
in vec2 v_at;
in float v_alpha, v_mist;
in vec3 v_world;
uniform vec3 u_eye, u_sun_direction, u_sun_color, u_sky, u_fog_color;
uniform vec2 u_fog;
uniform bool u_use_fog;
out vec4 frag_color;
)" RO_CITY_NOISE RO_CITY_SKY R"(
void main() {
    float r = length(v_at);
    float shape = v_mist > 0.5 ? smoothstep(1.0, 0.0, r) * (0.6 + 0.4 * noise(v_at * 2.0 + v_world.xz)) : smoothstep(1.0, 0.45, r);
    float alpha = shape * v_alpha * (v_mist > 0.5 ? 1.0 : 0.75);
    if (alpha < 0.004) discard;
    vec3 light = u_sky * 0.75 + u_sun_color * open_sky(v_world.xz) * 0.55 + lamplight(v_world, vec3(0.0, 1.0, 0.0)) * 1.1 * RO_WATER_LAMPS;
    vec3 color = developed(light * vec3(0.42, 0.47, 0.48), v_world.xz);
    if (u_use_fog) color = mix(color, u_fog_color, smoothstep(u_fog.x, u_fog.y, length(u_eye - v_world)));
    frag_color = vec4(color * alpha, alpha);
}
)";

} // namespace ro_city::water_glsl
