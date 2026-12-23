#include "ro_city/renderer.hpp"
#include "ro_city/lamp_light.hpp"
#include "ro_city/river.hpp"
#include "ro_city/sky.hpp"
#include "ro_city/water.hpp"
#include "shader_parts.hpp"
#include "tufts.hpp"
#include "water_shaders.hpp"

#include <SDL3/SDL_opengl.h>

#include <algorithm>
#include <cmath>
#include <cstddef>
#include <map>
#include <random>
#include <stdexcept>
#include <string>
#include <tuple>
#include <type_traits>

#define RO_CITY_GL(X)                                             \
    X(PFNGLGENVERTEXARRAYSPROC, GenVertexArrays)                  \
    X(PFNGLBINDVERTEXARRAYPROC, BindVertexArray)                  \
    X(PFNGLDELETEVERTEXARRAYSPROC, DeleteVertexArrays)            \
    X(PFNGLGENBUFFERSPROC, GenBuffers)                            \
    X(PFNGLBINDBUFFERPROC, BindBuffer)                            \
    X(PFNGLBUFFERDATAPROC, BufferData)                            \
    X(PFNGLDELETEBUFFERSPROC, DeleteBuffers)                      \
    X(PFNGLVERTEXATTRIBPOINTERPROC, VertexAttribPointer)          \
    X(PFNGLVERTEXATTRIBDIVISORPROC, VertexAttribDivisor)          \
    X(PFNGLENABLEVERTEXATTRIBARRAYPROC, EnableVertexAttribArray)  \
    X(PFNGLDRAWELEMENTSINSTANCEDPROC, DrawElementsInstanced)      \
    X(PFNGLDRAWARRAYSINSTANCEDPROC, DrawArraysInstanced)          \
    X(PFNGLCREATESHADERPROC, CreateShader)                        \
    X(PFNGLSHADERSOURCEPROC, ShaderSource)                        \
    X(PFNGLCOMPILESHADERPROC, CompileShader)                      \
    X(PFNGLGETSHADERIVPROC, GetShaderiv)                          \
    X(PFNGLGETSHADERINFOLOGPROC, GetShaderInfoLog)                \
    X(PFNGLDELETESHADERPROC, DeleteShader)                        \
    X(PFNGLCREATEPROGRAMPROC, CreateProgram)                      \
    X(PFNGLATTACHSHADERPROC, AttachShader)                        \
    X(PFNGLLINKPROGRAMPROC, LinkProgram)                          \
    X(PFNGLGETPROGRAMIVPROC, GetProgramiv)                        \
    X(PFNGLGETPROGRAMINFOLOGPROC, GetProgramInfoLog)              \
    X(PFNGLDELETEPROGRAMPROC, DeleteProgram)                      \
    X(PFNGLUSEPROGRAMPROC, UseProgram)                            \
    X(PFNGLGETUNIFORMLOCATIONPROC, GetUniformLocation)            \
    X(PFNGLUNIFORMMATRIX4FVPROC, UniformMatrix4fv)                \
    X(PFNGLUNIFORM1IPROC, Uniform1i)                              \
    X(PFNGLUNIFORM1FPROC, Uniform1f)                              \
    X(PFNGLUNIFORM2FPROC, Uniform2f)                              \
    X(PFNGLUNIFORM3FVPROC, Uniform3fv)                            \
    X(PFNGLUNIFORM4FVPROC, Uniform4fv)                            \
    X(PFNGLACTIVETEXTUREPROC, ActiveTexture)                      \
    X(PFNGLGENERATEMIPMAPPROC, GenerateMipmap)                    \
    X(PFNGLGENFRAMEBUFFERSPROC, GenFramebuffers)                  \
    X(PFNGLBINDFRAMEBUFFERPROC, BindFramebuffer)                  \
    X(PFNGLFRAMEBUFFERTEXTURE2DPROC, FramebufferTexture2D)        \
    X(PFNGLDELETEFRAMEBUFFERSPROC, DeleteFramebuffers)            \
    X(PFNGLCHECKFRAMEBUFFERSTATUSPROC, CheckFramebufferStatus)    \
    X(PFNGLTEXIMAGE3DPROC, TexImage3D)                            \
    X(PFNGLFRAMEBUFFERTEXTURELAYERPROC, FramebufferTextureLayer)

namespace ro_city {
namespace {

struct Gl {
#define X(type, name) type name = nullptr;
    RO_CITY_GL(X)
#undef X
    explicit Gl(GetProc get) {
#define X(type, name)                                \
    name = reinterpret_cast<type>(get("gl" #name)); \
    if (!name) throw std::runtime_error("OpenGL has no gl" #name);
        RO_CITY_GL(X)
#undef X
    }
};

Mat4 multiply(const Mat4& a, const Mat4& b) {
    Mat4 r{};
    for (std::size_t c = 0; c < 4; ++c)
        for (std::size_t row = 0; row < 4; ++row)
            for (std::size_t k = 0; k < 4; ++k) r[c * 4 + row] += a[k * 4 + row] * b[c * 4 + k];
    return r;
}
Vec3 cross(Vec3 a, Vec3 b) {
    return {a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]};
}
float dot(Vec3 a, Vec3 b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
Vec3 normalize(Vec3 v) {
    const float l = std::sqrt(dot(v, v));
    return l > 0 ? Vec3{v[0] / l, v[1] / l, v[2] / l} : Vec3{0, 1, 0};
}
float determinant(const Mat4& m) { return dot({m[0], m[1], m[2]}, cross({m[4], m[5], m[6]}, {m[8], m[9], m[10]})); }

constexpr int shadow_size = 4096;
constexpr float ground_cell = 10;       // a .gnd cell in the world
constexpr float painted_strength = 1.f; // City::floor_light against the sun
// The lamps nearest the middle of the picture throw shadows (shader_parts.hpp lamp_shadow).
constexpr int lamp_shadow_size = 1024, lamp_shadow_slots = 8;
constexpr float lamp_shadow_near = 10; // the lamp's own glass, frame and arms lie closer
// A lamp holding layer L has kind + (L + 1) * this in its second texel's w (shader_parts.hpp lamp_shadow).
constexpr float lamp_shadow_tag = 0.05f;

const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec3 a_normal;
layout(location = 2) in vec2 a_uv;
layout(location = 3) in vec4 a_color;
layout(location = 4) in mat4 a_model;
uniform mat4 u_projection, u_view, u_shadow;
uniform float u_sway, u_leaf, u_time, u_shadow_texel, u_cloth_long;
uniform vec4 u_cloth; // the way it waves in the mesh's space, and how far; none at 0
uniform bool u_tied;
out vec3 v_world, v_normal, v_shadow;
out vec2 v_uv;
out vec4 v_color;
out float v_eye_depth, v_height;
flat out vec2 v_own;
void main() {
    vec4 world = a_model * vec4(a_position, 1.0);
    if (u_sway > 0.0) {
        // Plants bend in the wind, more the higher over the root, and their leaves tremble.
        vec3 at = world.xyz;
        float bend = u_sway * 1.25 * (1.0 - exp(-max(at.y - a_model[3].y, 0.0) * 0.030));
        float gust = 0.7 + 0.5 * sin(u_time * 0.31 + a_model[3].x * 0.011 + a_model[3].z * 0.007);
        world.x += bend * gust * (0.25 + sin(u_time * 1.3 + at.x * 0.05 + at.z * 0.04));
        world.z += bend * gust * 0.7 * cos(u_time * 1.1 + at.x * 0.045 - at.z * 0.03);
        world.xyz += u_leaf * 0.20 * gust * sin(u_time * vec3(3.1, 3.9, 3.5) + at.yzx * 0.55 + at.zxy * 0.35);
    }
    float slope = 0.0;
    vec3 way = vec3(0.0);
    if (u_cloth.w > 0.0) {
        // Waves run down the cloth; it goes further the further it hangs from its rod.
        float down = max(-a_position.y, 0.0), phase = a_model[3].x * 0.13 + a_model[3].z * 0.09 + (a_position.x + a_position.z) * 0.06;
        float wave = 0.35 + 0.65 * sin(u_time * 1.9 + phase - down * 0.17) + 0.30 * sin(u_time * 3.3 + phase * 1.7 - down * 0.34);
        float strong = u_cloth.w * (0.75 + 0.45 * sin(u_time * 0.43 + a_model[3].x * 0.02));
        float reach = u_tied ? sin(3.14159 * clamp(down / u_cloth_long, 0.0, 1.0)) * u_cloth_long * 0.4 : down;
        way = normalize(mat3(a_model) * u_cloth.xyz);
        world.xyz += way * strong * wave * reach;
        slope = strong * (wave - reach * (0.11 * cos(u_time * 1.9 + phase - down * 0.17) + 0.10 * cos(u_time * 3.3 + phase * 1.7 - down * 0.34)));
    }
    mat3 m = mat3(a_model);
    // The inverse transpose up to a factor; the sign matters for mirrored models.
    vec3 n = mat3(cross(m[1], m[2]), cross(m[2], m[0]), cross(m[0], m[1])) * a_normal;
    if (dot(m[0], cross(m[1], m[2])) < 0.0) n = -n;
    v_normal = normalize(n + vec3(0.0, 1e-6, 0.0));
    if (u_cloth.w > 0.0) v_normal = normalize(v_normal + vec3(0.0, slope * dot(v_normal, way), 0.0));
    v_world = world.xyz;
    v_height = world.y - a_model[3].y;
    v_own = fract(sin(a_model[3].xz * vec2(12.9898, 78.233) + a_model[3].zx * vec2(39.425, 11.135)) * 43758.5453);
    v_uv = a_uv;
    v_color = a_color;
    vec4 shadow = u_shadow * vec4(world.xyz + v_normal * u_shadow_texel * 1.5, 1.0);
    v_shadow = shadow.xyz * 0.5 + 0.5;
    vec4 eye = u_view * world;
    v_eye_depth = -eye.z;
    gl_Position = u_projection * eye;
}
)";

const char* fragment_source = R"(#version 330 core
in vec3 v_world, v_normal, v_shadow;
in vec2 v_uv;
in vec4 v_color;
in float v_eye_depth, v_height;
flat in vec2 v_own; // two random numbers of this object
uniform sampler2D u_color_map, u_normal_map, u_roughness_map;
uniform sampler2D u_grass_map, u_earth_map, u_rock_map, u_grass_relief, u_earth_relief, u_rock_relief;
uniform sampler2D u_glow_map;
uniform bool u_has_glow;
uniform int u_surface; // 0 plain, 1 ground by weights, 2 other ground, 3 building, 4 a basin's water
uniform sampler2DShadow u_shadow_map;
uniform vec4 u_color;
uniform vec3 u_emissive, u_eye, u_sun_direction, u_sun_color, u_sky, u_ground, u_fog_color, u_fade_target[4];
uniform int u_fade_count;
uniform float u_roughness, u_metallic, u_normal_scale, u_alpha_cut, u_shadow_texel, u_foliage, u_window;
uniform vec2 u_fog, u_fade; // near, far; radius, opacity
uniform bool u_has_normal, u_has_roughness, u_use_shadow, u_use_fog, u_use_fade, u_dither;
out vec4 frag_color;
)" RO_CITY_NOISE RO_CITY_SKY R"(
// The normal map without stored tangents: the frame comes from how the
// position and the uv change on screen.
vec3 mapped_normal(vec3 n, vec2 uv, vec3 m) {
    vec3 p1 = dFdx(v_world), p2 = dFdy(v_world);
    vec2 t1 = dFdx(uv), t2 = dFdy(uv);
    vec3 a = cross(p2, n), b = cross(n, p1);
    vec3 t = a * t1.x + b * t2.x, s = a * t1.y + b * t2.y;
    float size = max(dot(t, t), dot(s, s));
    if (size < 1e-20) return n;
    m = m * 2.0 - 1.0;
    m.xy *= u_normal_scale;
    // glTF's v runs down the picture, its normal maps' green runs up.
    float k = inversesqrt(size);
    return normalize(t * k * m.x - s * k * m.y + n * m.z);
}

float sun_light() {
    if (!u_use_shadow) return 1.0;
    vec2 edge = min(v_shadow.xy, 1.0 - v_shadow.xy);
    float inside = clamp(min(edge.x, edge.y) * 20.0, 0.0, 1.0);
    if (inside <= 0.0 || v_shadow.z >= 1.0) return 1.0;
    // A soft edge: points on a spiral, turned differently in each pixel.
    float light = 0.0, turn = 6.2831853 * fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    for (int i = 0; i < 16; ++i) {
        float r = sqrt((float(i) + 0.5) / 16.0) * 3.2 / 4096.0, a = float(i) * 2.39996323 + turn;
        light += texture(u_shadow_map, vec3(v_shadow.xy + r * vec2(cos(a), sin(a)), v_shadow.z - 0.0005));
    }
    return mix(1.0, light / 16.0, inside);
}

// One ground material laid over the world. Two sizes, turned against each
// other and mixed in clouds, so that no repeat shows. Steep rock is laid on
// from the side.
void lay(sampler2D colors, sampler2D relief, float size, vec3 n, bool side, out vec3 color, out vec3 normal) {
    vec2 p = v_world.xz;
    if (side && abs(n.y) < 0.6) p = abs(n.x) > abs(n.z) ? v_world.zy : v_world.xy;
    vec2 a = p / size, b = mat2(0.8, 0.6, -0.6, 0.8) * p / (size * 1.63) + 0.37;
    float which = smoothstep(0.38, 0.62, cloud(v_world.xz * 0.021 + v_world.y * 0.013));
    color = mix(texture(colors, a).rgb, texture(colors, b).rgb, which);
    normal = normalize(mix(mapped_normal(n, a, texture(relief, a).xyz), mapped_normal(n, b, texture(relief, b).xyz), which));
}

// The ground: each material's own light and dark decides who shows at a
// border, so grass grows into the earth instead of ending at a line.
vec3 ground(vec3 kept, inout vec3 n) {
    vec4 w = vec4(texture(u_roughness_map, v_uv).rgb, 0.0);
    float total = w.x + w.y + w.z;
    if (total > 1.0) w /= total;
    w.w = max(0.0, 1.0 - w.x - w.y - w.z);
    if (w.w < 0.06) w.w = 0.0;
    vec3 grass, earth, rock, n_grass, n_earth, n_rock, flat_normal = n;
    lay(u_grass_map, u_grass_relief, 60.0, flat_normal, false, grass, n_grass);
    lay(u_earth_map, u_earth_relief, 55.0, flat_normal, false, earth, n_earth);
    lay(u_rock_map, u_rock_relief, 62.0, flat_normal, true, rock, n_rock);
    vec2 p = v_world.xz;
    // Worn, dry and dark damp places in the grass, as mottled as the old map's.
    float dry = cloud(p * 0.017 + 5.0), lush = cloud(p * 0.043 + 90.0);
    grass *= mix(vec3(0.66, 0.80, 0.74), vec3(1.30, 1.10, 0.92), smoothstep(0.30, 0.72, dry));
    grass *= 0.62 + 0.70 * lush;
    float bare = smoothstep(0.62, 0.80, cloud(p * 0.075 + 31.0)) * 0.55;
    w.y += w.x * bare;
    w.x *= 1.0 - bare;
    // The paths are trodden grass as much as earth.
    float tuft = smoothstep(0.42, 0.66, cloud(p * 0.11 + 77.0)) * 0.50;
    w.x += w.y * tuft;
    w.y *= 1.0 - tuft;
    earth *= mix(vec3(0.60, 0.60, 0.58), vec3(1.14, 1.08, 0.98), smoothstep(0.25, 0.75, cloud(p * 0.031 + 60.0)));
    // Moss and soil lie where rock is level; its cracks are dark and green.
    float ledge = smoothstep(0.55, 0.9, flat_normal.y) * smoothstep(0.35, 0.65, cloud(p * 0.09 + 12.0));
    vec2 wall = vec2(p.x + p.y, v_world.y * 1.8);
    float crack = smoothstep(0.35, 0.60, cloud(wall * 0.05 + 3.0 * noise(wall * 0.02)));
    rock = mix(rock * rock * vec3(2.0, 2.3, 1.3), rock * 1.15, crack);
    w.x += w.z * ledge * 0.6;
    w.z *= 1.0 - ledge * 0.6;
    float ragged = (noise(p * 1.1) - 0.5) * 0.5 + (noise(p * 3.1) - 0.5) * 0.3;
    vec4 high = vec4(grey(grass) / 0.10 * 0.2 + ragged, grey(earth) / 0.14 * 0.2, grey(rock) / 0.20 * 0.2, 0.25);
    vec4 s = w * (1.0 + high) + step(0.02, w) * high * 0.35;
    float top = max(max(s.x, s.y), max(s.z, s.w)) - 0.28;
    s = max(s - top, vec4(0.0));
    s /= s.x + s.y + s.z + s.w;
    n = normalize(n_grass * s.x + n_earth * s.y + n_rock * s.z + n * s.w);
    vec3 color = grass * s.x + earth * s.y + rock * s.z + kept * s.w;
    return color * (1.0 - 0.22 * s.y * smoothstep(0.02, 0.4, w.x)); // damp earth beside the grass
}

// Years of rain, sun and dust on a building, different on each one.
vec3 weathered(vec3 color, vec3 n) {
    float age = 0.75 + 0.5 * v_own.x;
    vec2 along = vec2(dot(v_world.xz, abs(n.x) > abs(n.z) ? vec2(0, 1) : vec2(1, 0)), v_world.y);
    vec2 spot = n.y > 0.35 ? v_world.xz : along;
    float broad = cloud(spot * 0.07 + v_own * 50.0), fine = cloud(spot * 0.42 + v_own * 90.0);
    color = mix(color, grey(color) * vec3(1.06, 1.0, 0.90), 0.26 * age);
    // Roofs and floors keep their own tiles' look: only a light mottle there, walls weather fully.
    color *= mix(1.0, 0.58 + 0.80 * broad, (n.y > 0.35 ? 0.25 : 0.75) * age);
    if (n.y > 0.35) {
        // Roofs and floors: a faint trace of soot and lichen in patches, more where water stays.
        float patch = smoothstep(0.48, 0.74, broad * 0.6 + fine * 0.4);
        color = mix(color, color * 0.45 + vec3(0.022, 0.024, 0.013), patch * 0.15 * age);
    } else {
        float streak = smoothstep(0.45, 0.85, noise(vec2(along.x * 0.9, along.y * 0.035) + v_own * 30.0));
        color *= 1.0 - 0.32 * streak * age;
        // Splashed mud and damp rise from the ground.
        float low = smoothstep(9.0, 0.0, v_height + (fine - 0.5) * 9.0);
        color = mix(color, color * vec3(0.46, 0.42, 0.34) + vec3(0.018, 0.016, 0.010), low * 0.75 * age);
    }
    return color;
}

void main() {
    vec4 color = texture(u_color_map, v_uv) * u_color;
    color.rgb *= v_color.rgb;
    float alpha = 1.0;
    if (u_alpha_cut > 0.0) {
        alpha = clamp((color.a - u_alpha_cut) / max(fwidth(color.a), 0.0001) + 0.5, 0.0, 1.0);
        if (alpha <= 0.0) discard;
    }
    if (u_use_fade) {
        float seen = 1.0;
        for (int i = 0; i < u_fade_count; ++i) {
            vec3 to_target = u_fade_target[i] - u_eye, to_here = v_world - u_eye;
            float far = length(to_target), along = dot(to_here, to_target / far);
            float off = length(to_here - to_target / far * along);
            seen = min(seen, max(smoothstep(u_fade.x * 0.7, u_fade.x, off), smoothstep(far - 14.0, far - 4.0, along)));
        }
        // Alpha to coverage thins it out; with one sample a pixel pattern does.
        float left = mix(u_fade.y, 1.0, seen);
        if (u_dither) {
            ivec2 p = ivec2(gl_FragCoord.xy) & 3;
            const int bayer[16] = int[16](0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5);
            if (left <= (float(bayer[p.y * 4 + p.x]) + 0.5) / 16.0) discard;
        } else {
            alpha *= left;
        }
    }
    vec3 n = normalize(v_normal + vec3(0.0, 1e-6, 0.0));
    if (!gl_FrontFacing && u_foliage < 0.5) n = -n;
    vec3 shape = n;
    if (u_surface == 1) {
        color.rgb = ground(color.rgb / max(v_color.rgb, vec3(0.01)), n) * v_color.rgb;
    } else {
        if (u_surface == 3) color.rgb = weathered(color.rgb, n);
        if (u_surface == 2) color.rgb *= 0.70 + 0.6 * cloud(v_world.xz * 0.06);
        if (u_foliage > 0.5) {
            color.rgb = mix(color.rgb, vec3(grey(color.rgb)), 0.14);
            color.rgb *= mix(vec3(0.82, 0.88, 0.86), vec3(1.14, 1.06, 0.88), v_own.x) * (0.80 + 0.28 * v_own.y);
        }
        if (u_surface == 4) {
            vec2 q = v_world.xz;
            float a = noise(q * 0.9 + u_time * vec2(0.9, 0.6)) + noise(q * 1.7 - u_time * vec2(0.7, 1.1)), step = 0.35;
            float b = noise((q + vec2(step, 0)) * 0.9 + u_time * vec2(0.9, 0.6)) + noise((q + vec2(step, 0)) * 1.7 - u_time * vec2(0.7, 1.1));
            float c = noise((q + vec2(0, step)) * 0.9 + u_time * vec2(0.9, 0.6)) + noise((q + vec2(0, step)) * 1.7 - u_time * vec2(0.7, 1.1));
            n = normalize(n + vec3(a - b, 0.0, a - c) * 0.9);
            color.rgb *= 0.75 + 0.45 * a * 0.5 + 0.5 * smoothstep(1.15, 1.55, a);
        }
        if (u_has_normal) n = mapped_normal(n, v_uv, texture(u_normal_map, v_uv).xyz);
    }
    if (u_surface == 1 || u_surface == 2) color.rgb *= mix(vec3(1.0), tile_tint(v_world), smoothstep(0.3, 0.8, shape.y));
    vec3 view = normalize(u_eye - v_world);
    float roughness = u_roughness, metallic = u_metallic, occlusion = 1.0;
    if (u_has_roughness && u_surface != 1) {
        vec3 orm = texture(u_roughness_map, v_uv).rgb;
        occlusion = orm.r;
        roughness *= orm.g;
        metallic *= orm.b;
    }
    if (u_surface == 1) roughness = 1.0, metallic = 0.0; // those slots hold the weights
    vec2 here = v_world.xz;
    float level = smoothstep(0.35, 0.90, shape.y), outside = smoothstep(0.35, 0.75, v_color.a);
    if (u_wet > 0.0) {
        // Rain darkens what it soaks and leaves puddles in the hollows of level ground.
        float wet = u_wet * outside * mix(0.45, 1.0, level);
        color.rgb *= mix(1.0, 0.70, wet * (1.0 - 0.5 * u_foliage));
        roughness = mix(roughness, 0.42, wet * 0.8);
        if (u_surface == 1 || u_surface == 2) {
            float puddle = smoothstep(0.66, 0.73, cloud(here * 0.075 + 9.0) + 0.05 * (u_wet - 1.0)) * smoothstep(0.965, 0.995, shape.y) * wet;
            vec2 ring = u_rain > 0.01 ? rings(here, 4.0) * u_rain * 0.25 : vec2(0.0);
            n = normalize(mix(n, vec3(-ring.x, 1.0, -ring.y), puddle));
            color.rgb *= 1.0 - 0.45 * puddle;
            roughness = mix(roughness, 0.10, puddle);
            color.rgb += u_sky * 0.045 * puddle * (0.4 + 1.4 * cloud(here * 0.02 + u_time * 0.03));
        }
    }
    if (u_snow > 0.0) {
        float ragged = 0.55 * (cloud(here * 0.35) - 0.5) + 0.75 * (cloud(here * 0.06) - 0.55) + u_foliage * (noise(here * 0.9) - 0.75);
        float deep = u_snow * (0.35 + 0.65 * level) * step(0.15, shape.y) + ragged - (1.0 - u_snow) * 0.4;
        float white = outside * smoothstep(0.45, 0.95, deep) * smoothstep(0.2, 0.75, shape.y);
        color.rgb = mix(color.rgb, vec3(0.74, 0.79, 0.86), white * (0.9 - 0.45 * u_foliage));
        n = normalize(mix(n, shape, white * 0.7));
        metallic *= 1.0 - white;
    }
    // Where the relief is finer than a pixel its shine is spread instead of flickering.
    vec3 across = dFdx(n), down = dFdy(n);
    float fine = min(0.5 * (dot(across, across) + dot(down, down)), 0.25);
    roughness = clamp(roughness, 0.08, 1.0);
    roughness = sqrt(sqrt(clamp(roughness * roughness * roughness * roughness + fine, 0.00005, 1.0)));
    float facing = dot(n, u_sun_direction);
    // Leaves let light through, so their dark side is brighter.
    float diffuse = mix(max(facing, 0.0), facing * 0.35 + 0.55, u_foliage);
    float sun = sun_light() * open_sky(v_world.xz);
    // The sky is brighter on the sun's side, so walls that turn from it are a little darker than
    // those that turn to it, and the foot of a wall sees less of the sky than its top.
    vec2 sunward = normalize(u_sun_direction.xz + vec2(1e-5));
    float skyward = 1.0 + 0.26 * dot(n.xz, sunward) * clamp(grey(u_sun_color) * 0.6, 0.0, 1.0);
    float foot = 1.0;
    if ((u_surface == 3 || u_surface == 0) && u_foliage < 0.5) foot = mix(abs(n.y) < 0.6 ? 0.62 : 0.85, 1.0, smoothstep(0.0, 11.0, v_height));
    vec3 ambient = mix(u_ground, u_sky * skyward, n.y * 0.5 + 0.5) * occlusion * v_color.a * foot;
    float power = 2.0 / (roughness * roughness * roughness * roughness) - 1.0;
    vec3 lamp_diffuse, lamp_shine;
    lamps_on(v_world, n, view, roughness < 0.97 ? max(power, 1.0) : 0.0, u_foliage, true, lamp_diffuse, lamp_shine);
    vec3 lit = color.rgb * (1.0 - metallic) * (ambient + u_sun_color * diffuse * sun + lamp_diffuse * occlusion);
    vec3 half_way = normalize(view + u_sun_direction);
    float shine = pow(max(dot(n, half_way), 0.0), max(power, 1.0)) * (power + 8.0) / 25.0;
    vec3 base = mix(vec3(0.04), color.rgb, metallic);
    // Rounding can put the dot product over 1, and pow of a negative is no number:
    // one such pixel grows to a black square in the client's bloom.
    vec3 fresnel = base + (1.0 - base) * pow(1.0 - clamp(dot(n, view), 0.0, 1.0), 5.0) * (1.0 - roughness);
    lit += fresnel * (shine * max(facing, 0.0) * sun * u_sun_color * (1.0 - u_foliage) + ambient * (1.0 - roughness) * 0.6 + lamp_shine * (1.0 - u_foliage));
    lit += u_emissive * (1.0 + 2.5 * u_glow);
    if (u_has_glow) lit += texture(u_glow_map, v_uv).rgb * u_glow * (1.1 + 1.3 * noise(floor(v_world.xz / 18.0) * 3.7));
    // Lit paper behind the lattice; not every room is lived in alike.
    if (u_window > 0.0) {
        float room = u_window > 1.5 ? 1.5 : 0.35 + 0.65 * noise(floor(v_world.xz / 18.0) * 3.7); // a lantern's panes always burn
        lit += vec3(1.9, 0.95, 0.32) * smoothstep(0.02, 0.30, grey(color.rgb)) * u_glow * room;
    }
    lit = developed(lit, v_world.xz);
    if (u_floor_over > 0.0 && (u_surface == 1 || u_surface == 2))
        lit = min(lit + pow(cell_color(v_world.xz, 0.0), vec3(1.0 / 2.2)) * u_floor_over * smoothstep(0.3, 0.8, shape.y), vec3(1.0));
    if (u_use_fog) lit = mix(lit, u_fog_color, smoothstep(u_fog.x, u_fog.y, v_eye_depth));
    frag_color = vec4(lit, alpha);
}
)";

const char* shadow_fragment_source = R"(#version 330 core
in vec2 v_uv;
uniform sampler2D u_color_map;
uniform float u_alpha_cut;
void main() {
    if (u_alpha_cut > 0.0 && texture(u_color_map, v_uv).a < u_alpha_cut) discard;
}
)";

// The sky behind everything. The game looks down, so past the edge of the
// map it shows the sky as if the land floated in it.
// The glow in the air round a lamp.
// w of a_place: lamp_light.hpp LampKind. An open flame flickers; glass burns steady; paper
// spreads a lantern's light into a softer, dimmer glow; coals and candles give only a little.
// Lit windows get none: a window's light stands for several windows of a wall at once
// (survey.cpp), so a halo there would shine between them; their glow maps show them.
const char* halo_vertex_source = R"(#version 330 core
layout(location = 0) in vec4 a_place;
uniform mat4 u_projection, u_view;
uniform float u_time;
out vec2 v_at;
out vec3 v_color;
void main() {
    v_at = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2.0 - 1.0;
    vec3 at = a_place.xyz;
    int kind = int(a_place.w + 0.5);
    float size = 44.0;
    if (kind == 1) {
        v_color = vec3(1.0, 0.56, 0.24) * (0.90 + 0.05 * sin(u_time * 2.3 + at.x * 0.7) + 0.035 * sin(u_time * 9.0 + at.z) + 0.02 * sin(u_time * 23.0 + at.x + at.z));
    } else if (kind == 5) {
        v_color = vec3(1.0, 0.60, 0.28) * 0.5 * (0.96 + 0.03 * sin(u_time * 1.7 + at.x));
        size = 32.0;
    } else if (kind == 6) {
        v_color = vec3(1.0, 0.34, 0.08) * 0.32 * (0.90 + 0.07 * sin(u_time * 0.8 + at.x * 0.3) + 0.04 * sin(u_time * 2.9 + at.z));
        size = 22.0;
    } else if (kind == 7) {
        v_color = vec3(1.0, 0.56, 0.24) * 0.6 * (0.93 + 0.04 * sin(u_time * 6.3 + at.z) + 0.03 * sin(u_time * 17.0 + at.x));
        size = 16.0;
    } else {
        v_color = vec3(1.0, 0.70, 0.42);
    }
    vec4 eye = u_view * vec4(at, 1.0);
    eye.xyz -= normalize(eye.xyz) * min(9.0, size * 0.21); // in front of its own glass and post
    eye.xy += v_at * size;
    gl_Position = u_projection * eye;
}
)";
const char* halo_fragment_source = R"(#version 330 core
in vec2 v_at;
in vec3 v_color;
uniform float u_glow, u_mist;
out vec4 frag_color;
// Light scattered in the eye and the air round bright glass: a hot core, a
// soft glare that falls off about as 1/r, wider and stronger in mist and rain.
void main() {
    float r = length(v_at);
    if (r >= 1.0) discard;
    float edge = 1.0 - r * r, core = exp(-r * r * 260.0), glare = 0.028 / (r + 0.05) * edge * edge;
    float k = 0.8 * core + glare * (1.3 + 1.5 * u_mist) + 0.10 * edge * edge * edge * u_mist;
    frag_color = vec4(v_color * k * u_glow, 0.0);
}
)";

const char* backdrop_vertex_source = R"(#version 330 core
out vec2 v_at;
void main() {
    v_at = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2.0 - 1.0;
    gl_Position = vec4(v_at, 1.0, 1.0);
}
)";
const char* backdrop_fragment_source = R"(#version 330 core
in vec2 v_at;
uniform mat4 u_projection, u_view;
uniform vec3 u_zenith, u_horizon;
out vec4 frag_color;
)" RO_CITY_NOISE RO_CITY_SKY R"(
void main() {
    mat4 back = inverse(u_projection * u_view);
    vec4 from = back * vec4(v_at, -1.0, 1.0), to = back * vec4(v_at, 1.0, 1.0);
    vec3 way = normalize(to.xyz / to.w - from.xyz / from.w);
    vec3 color = mix(u_horizon, u_zenith, smoothstep(0.0, 0.75, abs(way.y)));
    float c = cloud(way.xz / (abs(way.y) + 0.12) * 3.2 + u_time * vec2(0.012, 0.005));
    float edge = mix(0.60, 0.35, u_cover);
    color = mix(color, u_horizon * 0.6 + grey(u_horizon) * 0.5, 0.65 * smoothstep(edge, edge + 0.28, c) * smoothstep(0.02, 0.2, abs(way.y)));
    color = mix(color, u_mist_color, clamp(u_mist * 1.3, 0.0, 0.85));
    frag_color = vec4(color, 1.0);
}
)";

// Characters in the shadow map (casters.hpp).
const char* caster_vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_place;
layout(location = 1) in vec2 a_uv;
uniform mat4 u_projection;
out vec2 v_uv;
void main() {
    v_uv = a_uv;
    gl_Position = u_projection * vec4(a_place, 1.0);
}
)";
const char* caster_fragment_source = R"(#version 330 core
in vec2 v_uv;
uniform sampler2D u_color_map;
void main() {
    if (texture(u_color_map, v_uv).r < 0.4) discard;
}
)";

// Rain and snow round the middle of the picture; every drop comes from its number.
const char* fall_vertex_source = R"(#version 330 core
uniform mat4 u_projection, u_view;
uniform vec3 u_eye, u_middle;
uniform float u_time, u_reach;
uniform bool u_flakes;
out vec2 v_at;
out float v_own;
float own(float n, float k) { return fract(sin(n * 12.9898 + k * 78.233) * 43758.5453); }
void main() {
    float n = float(gl_InstanceID);
    vec3 size = vec3(u_reach, 110.0, u_reach), at = vec3(own(n, 1.0), own(n, 2.0), own(n, 3.0)) * size;
    vec3 fall = u_flakes ? vec3(3.0, -11.0 - 6.0 * own(n, 4.0), 2.0) : vec3(16.0, -190.0 - 60.0 * own(n, 4.0), 8.0);
    at += fall * u_time;
    if (u_flakes) at.xz += 2.5 * vec2(sin(u_time * 0.9 + n), cos(u_time * 0.7 + n * 1.7));
    vec3 corner = u_middle - size * vec3(0.5, 0.06, 0.5);
    at = corner + mod(at - corner, size); // the box moves with the picture, the drops do not
    vec2 c = vec2(gl_VertexID & 1, gl_VertexID >> 1);
    vec3 along = u_flakes ? vec3(u_view[0].y, u_view[1].y, u_view[2].y) : normalize(fall), to_eye = normalize(u_eye - at);
    vec3 side = normalize(cross(along, to_eye));
    float wide = u_flakes ? 0.45 + 0.45 * own(n, 5.0) : 0.10, tall = u_flakes ? wide : 7.0 + 5.0 * own(n, 5.0);
    v_at = c * 2.0 - 1.0;
    v_own = own(n, 6.0);
    gl_Position = u_projection * u_view * vec4(at + side * v_at.x * wide * 0.5 + along * v_at.y * tall * 0.5, 1.0);
}
)";
const char* fall_fragment_source = R"(#version 330 core
in vec2 v_at;
in float v_own;
uniform vec3 u_sky;
uniform bool u_flakes;
out vec4 frag_color;
void main() {
    float shape = u_flakes ? smoothstep(1.0, 0.3, length(v_at)) : (1.0 - abs(v_at.x)) * (1.0 - v_at.y * v_at.y);
    vec3 color = pow(clamp(u_sky * 1.1 + 0.04, 0.0, 1.0), vec3(1.0 / 2.2));
    frag_color = vec4(color, shape * (u_flakes ? 0.9 : 0.22 + 0.18 * v_own));
}
)";

} // namespace

struct Renderer::Impl {
    // One kind of object: a mesh in a layer, and where it stands.
    struct Group {
        int mesh;
        Layer layer;
        bool mirrored;
        std::vector<Mat4> matrices;
        std::vector<std::array<float, 4>> spheres; // centre and radius, for culling
        Motion motion;
        Mat4 pose{};
    };
    struct GpuMesh {
        GLuint vao = 0, vertices = 0, indices = 0;
    };
    struct Program {
        GLuint id = 0;
        std::map<std::string, GLint, std::less<>> places;
    };

    Gl gl;
    std::vector<Material> materials;
    std::vector<std::vector<Primitive>> primitives;
    std::vector<std::size_t> triangles;
    std::vector<GpuMesh> meshes;
    std::vector<Group> groups;
    std::vector<GLuint> textures;
    GLuint white = 0, instance_buffer = 0, shadow_map = 0, shadow_target = 0;
    Program scene, shadow, water, tuft, fall, caster, backdrop, halo;
    GLuint caster_map = 0, caster_array = 0, caster_buffer = 0;
    std::vector<Caster> casters;
    int caster_height = 1; // of their sheet, in pixels
    GLuint wave_map = 0, shore_map = 0, flow_map = 0, fall_array = 0;
    std::array<float, 4> shore{0, 0, 1, 1}; // its corner, and one over its size
    std::vector<Lamp> lamps;
    GLuint lamp_map = 0, halo_array = 0, halo_buffer = 0;
    // Where each lamp that may throw a shadow sits in lamp_map (its second texel, in every square
    // it reaches), so that the layer holding its shadow map can be written beside its kind: a pixel
    // then finds the layer at once instead of comparing the lamp with every layer's.
    struct LampWay {
        std::array<float, 4> way;
        std::vector<std::array<int, 2>> places;
    };
    std::map<int, LampWay> lamp_ways;
    std::array<int, lamp_shadow_slots> tagged{-1, -1, -1, -1, -1, -1, -1, -1}; // the lamp each layer's tag is on
    void tag(int lamp, int layer) {
        const auto found = lamp_ways.find(lamp); // none: crowded out of every square it reaches
        if (found == lamp_ways.end()) return;
        auto way = found->second.way;
        if (layer >= 0) way[3] += lamp_shadow_tag * float(layer + 1);
        for (const auto& [x, y] : found->second.places) glTexSubImage2D(GL_TEXTURE_2D, 0, x, y, 1, 1, GL_RGBA, GL_FLOAT, way.data());
    }
    GLsizei halos = 0;
    Vec3 lamp_grid{}; // u_lamps
    GLuint tuft_buffer = 0, tuft_shapes[2]{}, tuft_arrays[2]{};
    GLsizei tuft_vertices[2]{};
    std::vector<TuftChunk> tuft_chunks;
    std::array<int, 6> ground_images{-1, -1, -1, -1, -1, -1}; // grass, earth, rock; then their relief
    Mat4 shadow_matrix{};
    GLuint lamp_shadow_map = 0, lamp_shadow_target = 0;
    int lamp_shadow_count = 0; // layers in use this frame (0 or all)
    ShadowLayers lamp_layers{lamp_shadow_slots};
    std::array<std::array<float, 4>, lamp_shadow_slots> lamp_shadow_places{};
    std::array<Mat4, lamp_shadow_slots> lamp_shadow_matrices{};
    Stats stats;
    // Basins and what falls into them (water.hpp): drawn in draw_water(), left out of every other pass.
    std::vector<Basin> basins;
    std::vector<Spill> spills;
    std::vector<bool> basin_materials, basin_meshes;
    Program basin, spill, spray, fall_sheet;
    // Falls from springs (river.hpp): a ribbon each, and spray where it lands.
    struct FallDraw {
        GLuint array = 0, buffer = 0;
        GLsizei vertices = 0;
        std::array<float, 4> sphere{};
        Vec3 lands{};
        float half = 0, splash = 0;
    };
    std::vector<FallDraw> fall_draws;
    GLuint mirror_target = 0, mirror_color = 0, mirror_depth = 0;
    int mirror_width = 0, mirror_height = 0;
    bool skip_basins = true;
    std::optional<float> water_level; // the water layer, when it lies level
    static constexpr std::initializer_list<const char*> water_uniforms{
        "u_basins", "u_basin_beds", "u_spills", "u_spill_shapes", "u_view_box", "u_mirror", "u_reflection", "u_spill", "u_spill_shape", "u_drops", "u_scene", "u_refract",
        "u_flow_map", "u_falls", "u_burst", "u_half", "u_basin_color"};
    // This frame's mirror (height, there is one, how far waves bend it), copy of the picture
    // under the water (there is one, how far waves bend it) and viewport.
    std::array<float, 4> mirror_now{}, refract_now{}, view_box{};
    PFNGLBLITFRAMEBUFFERPROC blit = nullptr;
    PFNGLGETFRAMEBUFFERATTACHMENTPARAMETERIVPROC attachment = nullptr;
    GLuint scene_target = 0, scene_color = 0;
    GLint scene_format = 0;
    int scene_width = 0, scene_height = 0;
    std::optional<std::array<float, 4>> keep_near; // draw_groups(): only what stands within this sphere
    const Program* current = nullptr;

    explicit Impl(GetProc get) : gl(get) {
        blit = reinterpret_cast<PFNGLBLITFRAMEBUFFERPROC>(get("glBlitFramebuffer"));
        attachment = reinterpret_cast<PFNGLGETFRAMEBUFFERATTACHMENTPARAMETERIVPROC>(get("glGetFramebufferAttachmentParameteriv"));
    }
    ~Impl() { release(); }

    void release() {
        for (auto& mesh : meshes) {
            gl.DeleteVertexArrays(1, &mesh.vao);
            gl.DeleteBuffers(1, &mesh.vertices);
            gl.DeleteBuffers(1, &mesh.indices);
        }
        gl.DeleteBuffers(1, &instance_buffer);
        if (!textures.empty()) glDeleteTextures(GLsizei(textures.size()), textures.data());
        glDeleteTextures(1, &white);
        glDeleteTextures(1, &shadow_map);
        glDeleteTextures(1, &wave_map);
        glDeleteTextures(1, &caster_map);
        gl.DeleteBuffers(1, &caster_buffer);
        gl.DeleteVertexArrays(1, &caster_array);
        glDeleteTextures(1, &shore_map);
        glDeleteTextures(1, &floor_map);
        glDeleteTextures(1, &flow_map);
        for (auto& f : fall_draws) {
            gl.DeleteVertexArrays(1, &f.array);
            gl.DeleteBuffers(1, &f.buffer);
        }
        glDeleteTextures(1, &lamp_map);
        gl.DeleteBuffers(1, &halo_buffer);
        gl.DeleteVertexArrays(1, &halo_array);
        gl.DeleteVertexArrays(1, &fall_array);
        gl.DeleteFramebuffers(1, &shadow_target);
        glDeleteTextures(1, &lamp_shadow_map);
        gl.DeleteFramebuffers(1, &lamp_shadow_target);
        gl.DeleteBuffers(1, &tuft_buffer);
        gl.DeleteBuffers(2, tuft_shapes);
        gl.DeleteVertexArrays(2, tuft_arrays);
        gl.DeleteFramebuffers(1, &mirror_target);
        gl.DeleteFramebuffers(1, &scene_target);
        glDeleteTextures(1, &scene_color);
        glDeleteTextures(1, &mirror_color);
        glDeleteTextures(1, &mirror_depth);
        for (const auto* program : {&scene, &shadow, &water, &tuft, &fall, &caster, &backdrop, &halo, &basin, &spill, &spray, &fall_sheet})
            if (program->id) gl.DeleteProgram(program->id);
    }

    Program link(const char* fragment, const char* vertex = vertex_source) {
        const auto compile = [&](GLenum kind, const char* source) {
            const auto id = gl.CreateShader(kind);
            gl.ShaderSource(id, 1, &source, nullptr);
            gl.CompileShader(id);
            GLint ok = 0;
            gl.GetShaderiv(id, GL_COMPILE_STATUS, &ok);
            if (!ok) {
                char log[2000]{};
                gl.GetShaderInfoLog(id, sizeof log, nullptr, log);
                throw std::runtime_error(std::string("City shader: ") + log);
            }
            return id;
        };
        Program program;
        const auto v = compile(GL_VERTEX_SHADER, vertex), f = compile(GL_FRAGMENT_SHADER, fragment);
        program.id = gl.CreateProgram();
        gl.AttachShader(program.id, v);
        gl.AttachShader(program.id, f);
        gl.LinkProgram(program.id);
        gl.DeleteShader(v);
        gl.DeleteShader(f);
        GLint ok = 0;
        gl.GetProgramiv(program.id, GL_LINK_STATUS, &ok);
        if (!ok) {
            char log[2000]{};
            gl.GetProgramInfoLog(program.id, sizeof log, nullptr, log);
            throw std::runtime_error(std::string("City program: ") + log);
        }
        for (const auto* name :
             {"u_projection", "u_view", "u_shadow", "u_sway", "u_leaf", "u_cloth", "u_cloth_long", "u_tied", "u_time", "u_shadow_texel", "u_color_map", "u_normal_map",
              "u_roughness_map", "u_shadow_map", "u_color", "u_emissive", "u_eye", "u_sun_direction", "u_sun_color",
              "u_sky", "u_ground", "u_fog_color", "u_fade_target", "u_roughness", "u_metallic", "u_normal_scale",
              "u_alpha_cut", "u_exposure", "u_foliage", "u_fog", "u_fade", "u_has_normal", "u_has_roughness",
              "u_use_shadow", "u_use_fog", "u_use_fade", "u_fade_count", "u_dither", "u_surface",
              "u_stone", "u_wave_map", "u_shore_map", "u_shore", "u_window", "u_zenith", "u_horizon", "u_cover", "u_glow", "u_wet", "u_snow", "u_mist",
              "u_rain", "u_mist_color", "u_tone", "u_vivid", "u_lamp_map", "u_lamps", "u_glow_map", "u_has_glow", "u_middle", "u_reach", "u_flakes",
              "u_grass_map", "u_earth_map", "u_rock_map", "u_grass_relief", "u_earth_relief", "u_rock_relief",
              "u_floor_map", "u_floor", "u_floor_over", "u_lamp_shadow_map", "u_lamp_shadows", "u_lamp_shadow_place[0]", "u_lamp_shadow_matrix[0]"})
            program.places[name] = gl.GetUniformLocation(program.id, name);
        return program;
    }

    GLint at(std::string_view name) const { return current->places.find(name)->second; }
    void set(std::string_view name, float value) { gl.Uniform1f(at(name), value); }
    void set(std::string_view name, bool value) { gl.Uniform1i(at(name), value); }
    void set(std::string_view name, const Vec3& value) { gl.Uniform3fv(at(name), 1, value.data()); }
    void set(std::string_view name, const Mat4& value) { gl.UniformMatrix4fv(at(name), 1, GL_FALSE, value.data()); }
    void use(const Program& program) {
        current = &program;
        gl.UseProgram(program.id);
        gl.Uniform1i(at("u_color_map"), 0);
        gl.Uniform1i(at("u_normal_map"), 1);
        gl.Uniform1i(at("u_roughness_map"), 2);
        gl.Uniform1i(at("u_shadow_map"), 3);
        int unit = 4;
        for (const auto* name :
             {"u_grass_map", "u_earth_map", "u_rock_map", "u_grass_relief", "u_earth_relief", "u_rock_relief"})
            gl.Uniform1i(at(name), unit++);
        gl.Uniform1i(at("u_wave_map"), 10);
        gl.Uniform1i(at("u_shore_map"), 11);
        gl.Uniform1i(at("u_lamp_map"), 12);
        gl.Uniform1i(at("u_glow_map"), 13);
        gl.Uniform1i(at("u_lamp_shadow_map"), 14);
        gl.Uniform1i(at("u_floor_map"), 16);
        gl.Uniform1i(at("u_lamp_shadows"), 0);
    }
    void bind(int unit, GLuint texture) {
        gl.ActiveTexture(GLenum(GL_TEXTURE0 + unit));
        glBindTexture(GL_TEXTURE_2D, texture);
    }
    void bind_image(int unit, int image) { bind(unit, image >= 0 ? textures[std::size_t(image)] : white); }

    GLuint upload(const Image& image) {
        GLuint id = 0;
        glGenTextures(1, &id);
        bind(0, id);
        glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
        glTexImage2D(GL_TEXTURE_2D, 0, image.srgb ? GL_SRGB8_ALPHA8 : GL_RGBA8, image.width, image.height, 0, GL_RGBA,
                     GL_UNSIGNED_BYTE, image.rgba.data());
        gl.GenerateMipmap(GL_TEXTURE_2D);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR_MIPMAP_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        glTexParameterf(GL_TEXTURE_2D, GL_TEXTURE_MAX_ANISOTROPY_EXT, 8);
        stats.texture_bytes += std::size_t(image.width) * std::size_t(image.height) * 4 * 4 / 3;
        return id;
    }

    // A room or dungeon keeps its own light whatever the sky outside (sky.hpp).
    std::optional<OwnLight> own_light;
    std::optional<Vec3> tint;
    float day_dim = 1, day_vivid = 1, floor_over = 0;
    Vec3 basin_color{1, 1, 1};
    GLuint floor_map = 0;
    std::array<float, 4> floor_scale{}; // u_floor
    Frame lit(const Frame& frame) const {
        Frame copy = frame;
        if (own_light) {
            light_inside(*own_light, copy);
            return copy;
        }
        if (tint)
            for (auto* color : {&copy.sun_color, &copy.sky_color, &copy.ground_color, &copy.zenith, &copy.horizon})
                for (std::size_t i = 0; i < 3; ++i) (*color)[i] *= (*tint)[i];
        const float dim = std::lerp(day_dim, 1.f, std::clamp(frame.glow, 0.f, 1.f));
        for (auto* color : {&copy.sun_color, &copy.sky_color, &copy.ground_color})
            for (auto& channel : *color) channel *= dim;
        return copy;
    }

    void init(const City& city) {
        own_light = city.own_light;
        tint = city.tint;
        day_dim = city.day_dim;
        day_vivid = city.day_vivid;
        floor_over = city.floor_light.width ? city.floor_over : 0;
        basin_color = city.basin_color;
        const auto &light = city.floor_light, &tiles = city.tile_color;
        if (const auto& floor = light.width ? light : tiles; floor.width) {
            // One above the other, so that the shaders need one sampler.
            const auto size = std::size_t(floor.width) * std::size_t(floor.height) * 4;
            const bool has_tiles = tiles.width == floor.width && tiles.height == floor.height;
            std::vector<unsigned char> both(size * 2);
            if (light.width) std::ranges::copy(light.values, both.begin());
            if (has_tiles) std::ranges::copy(tiles.values, both.begin() + std::ptrdiff_t(size));
            glGenTextures(1, &floor_map);
            bind(16, floor_map);
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, floor.width, floor.height * 2, 0, GL_RGBA, GL_UNSIGNED_BYTE, both.data());
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
            floor_scale = {1 / (floor.width * ground_cell), 1 / (floor.height * ground_cell), light.width ? painted_strength : 0.f,
                           has_tiles ? 1.f : 0.f};
        }
        scene = link(fragment_source);
        shadow = link(shadow_fragment_source);
        white = upload({1, 1, {255, 255, 255, 255}, false});
        for (const auto& image : city.images) textures.push_back(upload(image));
        materials = city.materials;
        for (const auto& material : materials)
            for (std::size_t i = 0; i < 3; ++i)
                if (material.name == std::array{"ground/grass", "ground/earth", "ground/rock"}[i]) {
                    ground_images[i] = material.color_image;
                    ground_images[i + 3] = material.normal_image;
                }
        init_tufts(city);
        init_water(city);
        water = link_with(water_glsl::layer_fragment, vertex_source, water_uniforms);
        init_basins(city);
        init_falls(city);
        init_casters();
        fall = link(fall_fragment_source, fall_vertex_source);
        backdrop = link(backdrop_fragment_source, backdrop_vertex_source);
        gl.GenVertexArrays(1, &fall_array);
        init_lamps(city);

        gl.GenBuffers(1, &instance_buffer);
        for (const auto& source : city.meshes) {
            GpuMesh mesh;
            gl.GenVertexArrays(1, &mesh.vao);
            gl.BindVertexArray(mesh.vao);
            gl.GenBuffers(1, &mesh.vertices);
            gl.BindBuffer(GL_ARRAY_BUFFER, mesh.vertices);
            gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(source.vertices.size() * sizeof(Vertex)), source.vertices.data(),
                          GL_STATIC_DRAW);
            const auto attribute = [&](GLuint place, GLint size, GLenum type, GLboolean norm, std::size_t offset) {
                gl.EnableVertexAttribArray(place);
                gl.VertexAttribPointer(place, size, type, norm, sizeof(Vertex), reinterpret_cast<void*>(offset));
            };
            attribute(0, 3, GL_FLOAT, GL_FALSE, offsetof(Vertex, position));
            attribute(1, 3, GL_FLOAT, GL_FALSE, offsetof(Vertex, normal));
            attribute(2, 2, GL_FLOAT, GL_FALSE, offsetof(Vertex, uv));
            attribute(3, 4, GL_UNSIGNED_BYTE, GL_TRUE, offsetof(Vertex, color));
            gl.GenBuffers(1, &mesh.indices);
            gl.BindBuffer(GL_ELEMENT_ARRAY_BUFFER, mesh.indices);
            gl.BufferData(GL_ELEMENT_ARRAY_BUFFER, GLsizeiptr(source.indices.size() * 4), source.indices.data(),
                          GL_STATIC_DRAW);
            gl.BindBuffer(GL_ARRAY_BUFFER, instance_buffer);
            for (GLuint i = 0; i < 4; ++i) {
                gl.EnableVertexAttribArray(4 + i);
                gl.VertexAttribDivisor(4 + i, 1);
            }
            meshes.push_back(mesh);
            primitives.push_back(source.primitives);
            triangles.push_back(source.indices.size() / 3);
        }
        gl.BindVertexArray(0);

        std::map<std::tuple<int, int, bool>, std::size_t> index;
        for (const auto& instance : city.instances) {
            const bool mirrored = determinant(instance.matrix) < 0;
            const auto [place, added] =
                index.try_emplace({int(instance.layer), instance.mesh, mirrored}, groups.size());
            if (added) groups.push_back({instance.mesh, instance.layer, mirrored, {}, {}, instance.motion});
            auto& group = groups[place->second];
            const auto& m = instance.matrix;
            const auto& mesh = city.meshes[std::size_t(instance.mesh)];
            std::array<float, 4> sphere{};
            float size = 0, grow = 0;
            for (std::size_t k = 0; k < 3; ++k) {
                // What moves is looked for wherever it may be about its pivot.
                const bool moves = instance.motion.kind != Motion::Kind::none;
                const float middle = moves ? 0 : (mesh.low[k] + mesh.high[k]) / 2;
                const float half = (moves ? std::max(-mesh.low[k], mesh.high[k]) + 8 : mesh.high[k] - middle);
                for (std::size_t row = 0; row < 3; ++row) sphere[row] += m[k * 4 + row] * middle;
                size += half * half;
                grow = std::max(grow, dot({m[k * 4], m[k * 4 + 1], m[k * 4 + 2]}, {m[k * 4], m[k * 4 + 1], m[k * 4 + 2]}));
            }
            for (std::size_t row = 0; row < 3; ++row) sphere[row] += m[12 + row];
            sphere[3] = std::sqrt(size * grow);
            group.matrices.push_back(m);
            group.spheres.push_back(sphere);
        }

        glGenTextures(1, &shadow_map);
        bind(3, shadow_map);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_DEPTH_COMPONENT24, shadow_size, shadow_size, 0, GL_DEPTH_COMPONENT, GL_FLOAT,
                     nullptr);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_COMPARE_MODE, GL_COMPARE_REF_TO_TEXTURE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_COMPARE_FUNC, GL_LEQUAL);
        GLint before = 0;
        glGetIntegerv(GL_FRAMEBUFFER_BINDING, &before);
        gl.GenFramebuffers(1, &shadow_target);
        gl.BindFramebuffer(GL_FRAMEBUFFER, shadow_target);
        gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_TEXTURE_2D, shadow_map, 0);
        glDrawBuffer(GL_NONE);
        glReadBuffer(GL_NONE);
        const bool complete = gl.CheckFramebufferStatus(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
        gl.BindFramebuffer(GL_FRAMEBUFFER, GLuint(before));
        if (!complete) throw std::runtime_error("Cannot make the city's shadow map");
        init_lamp_shadows();
        gl.ActiveTexture(GL_TEXTURE0);
    }

    // One layer a lamp, each a wide view straight down from the lamp.
    void init_lamp_shadows() {
        if (std::ranges::none_of(lamps, throws_shadows)) return;
        glGenTextures(1, &lamp_shadow_map);
        gl.ActiveTexture(GL_TEXTURE14);
        glBindTexture(GL_TEXTURE_2D_ARRAY, lamp_shadow_map);
        gl.TexImage3D(GL_TEXTURE_2D_ARRAY, 0, GL_DEPTH_COMPONENT24, lamp_shadow_size, lamp_shadow_size, lamp_shadow_slots, 0,
                      GL_DEPTH_COMPONENT, GL_FLOAT, nullptr);
        glTexParameteri(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_COMPARE_MODE, GL_COMPARE_REF_TO_TEXTURE);
        glTexParameteri(GL_TEXTURE_2D_ARRAY, GL_TEXTURE_COMPARE_FUNC, GL_LEQUAL);
        GLint before = 0;
        glGetIntegerv(GL_FRAMEBUFFER_BINDING, &before);
        gl.GenFramebuffers(1, &lamp_shadow_target);
        gl.BindFramebuffer(GL_FRAMEBUFFER, lamp_shadow_target);
        gl.FramebufferTextureLayer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, lamp_shadow_map, 0, 0);
        glDrawBuffer(GL_NONE);
        glReadBuffer(GL_NONE);
        const bool complete = gl.CheckFramebufferStatus(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
        gl.BindFramebuffer(GL_FRAMEBUFFER, GLuint(before));
        if (!complete) {
            // Lamps without shadows rather than no city.
            glDeleteTextures(1, &lamp_shadow_map);
            gl.DeleteFramebuffers(1, &lamp_shadow_target);
            lamp_shadow_map = lamp_shadow_target = 0;
        }
    }

    void draw_lamp_shadows(const Frame& frame) {
        lamp_shadow_count = 0;
        if (!lamp_shadow_map) return;
        const auto clip = multiply(frame.projection, frame.view);
        const auto planes = planes_of(clip);
        const float limit = std::clamp(frame.shadow_radius, 150.f, 420.f);
        std::vector<std::pair<float, std::size_t>> nearest;
        for (std::size_t i = 0; i < lamps.size(); ++i) {
            const auto& l = lamps[i];
            if (!throws_shadows(l)) continue;
            const auto& p = l.position;
            const float away = std::hypot(p[0] - frame.shadow_center[0], p[2] - frame.shadow_center[2]);
            if (away >= limit) continue;
            if (!std::ranges::all_of(planes, [&](const auto& q) { return q[0] * p[0] + q[1] * p[1] + q[2] * p[2] + q[3] > -l.radius; }))
                continue;
            nearest.emplace_back(away, i);
        }
        std::ranges::sort(nearest);
        if (nearest.size() > std::size_t(lamp_shadow_slots)) nearest.resize(lamp_shadow_slots);
        std::vector<int> wanted;
        for (const auto& [away, index] : nearest) wanted.push_back(int(index));
        const auto draw = lamp_layers.place(wanted);
        std::array<int, lamp_shadow_slots> held_lamp{};
        for (int layer = 0; layer < lamp_shadow_slots; ++layer) {
            const auto held = std::ranges::find_if(nearest, [&](const auto& n) { return int(n.second) == lamp_layers.lamp(layer); });
            auto& place = lamp_shadow_places[std::size_t(layer)];
            held_lamp[std::size_t(layer)] = held == nearest.end() ? -1 : int(held->second);
            if (held == nearest.end()) {
                place = {1e9f, 1e9f, 1e9f, 0}; // matches no lamp
                continue;
            }
            const auto& l = lamps[held->second];
            place = {l.position[0], l.position[1], l.position[2], 1 - std::clamp((held->first - limit * 0.75f) / (limit * 0.25f), 0.f, 1.f)};
            lamp_shadow_matrices[std::size_t(layer)] = looking_down(l.position, l.radius);
        }
        if (held_lamp != tagged) {
            // Untag the lamps that lost their layer, then tag those new in one.
            bind(0, lamp_map);
            for (std::size_t layer = 0; layer < held_lamp.size(); ++layer)
                if (tagged[layer] >= 0 && tagged[layer] != held_lamp[layer] && std::ranges::find(held_lamp, tagged[layer]) == held_lamp.end())
                    tag(tagged[layer], -1);
            for (std::size_t layer = 0; layer < held_lamp.size(); ++layer)
                if (held_lamp[layer] >= 0 && tagged[layer] != held_lamp[layer]) tag(held_lamp[layer], int(layer));
            tagged = held_lamp;
        }
        if (nearest.empty()) return;
        lamp_shadow_count = lamp_shadow_slots;
        if (draw.empty()) return;

        GLint before = 0, viewport[4];
        glGetIntegerv(GL_FRAMEBUFFER_BINDING, &before);
        glGetIntegerv(GL_VIEWPORT, viewport);
        const auto scissor = glIsEnabled(GL_SCISSOR_TEST);
        glDisable(GL_SCISSOR_TEST);
        gl.BindFramebuffer(GL_FRAMEBUFFER, lamp_shadow_target);
        glViewport(0, 0, lamp_shadow_size, lamp_shadow_size);
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
        glDepthMask(GL_TRUE);
        glDisable(GL_CULL_FACE);
        glEnable(GL_POLYGON_OFFSET_FILL);
        glPolygonOffset(2.0f, 4);
        use(shadow);
        set("u_view", Mat4{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1});
        set("u_shadow", shadow_matrix);
        set("u_time", float(frame.time));
        for (const int layer : draw) {
            const auto& m = lamp_shadow_matrices[std::size_t(layer)];
            gl.FramebufferTextureLayer(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, lamp_shadow_map, 0, layer);
            glClear(GL_DEPTH_BUFFER_BIT);
            set("u_projection", m);
            // The ground lies below every lamp and throws no shadow of its own on what stands on it.
            draw_groups(
                m, [&](const Group& g) { return g.layer != Layer::water && g.layer != Layer::terrain && frame.layers[std::size_t(g.layer)]; },
                [&](const Group& g, const Material& mat) {
                    set_wind(g, mat);
                    set("u_alpha_cut", mat.alpha_cut);
                    bind_image(0, mat.alpha_cut > 0 ? mat.color_image : -1);
                },
                false);
        }
        glDisable(GL_POLYGON_OFFSET_FILL);
        gl.BindFramebuffer(GL_FRAMEBUFFER, GLuint(before));
        glViewport(viewport[0], viewport[1], viewport[2], viewport[3]);
        if (scissor) glEnable(GL_SCISSOR_TEST);
    }

    // A view straight down from p, 150 degrees wide, out to `reach`; north is up in it.
    static Mat4 looking_down(const Vec3& p, float reach) {
        const float f = 1 / std::tan(75.f * 3.14159265f / 180), n = lamp_shadow_near, r = std::max(reach, n + 1);
        const float a = (r + n) / (n - r), b = 2 * r * n / (n - r);
        Mat4 m{};
        m[0] = f, m[12] = -f * p[0];                // x
        m[9] = f, m[13] = -f * p[2];                // y: north
        m[6] = a, m[14] = -a * p[1] + b;            // depth
        m[7] = -1, m[15] = p[1];                    // w: how far below the lamp
        return m;
    }

    // The ripples: many small waves that all fit the sheet, so it repeats
    // without a seam and its smaller copies stay smooth from far away.
    void init_water(const City& city) {
        constexpr int size = 256, count = 70;
        struct Wave {
            float x, y, high, phase;
        };
        std::vector<Wave> waves;
        std::mt19937 random(11);
        const auto next = [&] { return float(random() >> 8) / 16777216.f; };
        while (int(waves.size()) < count) {
            // Crests mostly across the current (v), with a good spread.
            const float first = next(), second = next();
            const float k = 2 + 22 * first * second, way = (next() + next() + next() - 1.5f) * 1.5f;
            const float x = std::round(k * std::sin(way)), y = std::round(k * std::cos(way));
            const float length = std::hypot(x, y);
            if (length < 1) continue;
            waves.push_back({x, y, 1 / std::pow(length, 1.25f), next() * 6.2831853f});
        }
        std::vector<std::array<float, 3>> sheet(std::size_t(size) * size);
        float steep = 0, high = 0;
        for (int y = 0; y < size; ++y)
            for (int x = 0; x < size; ++x) {
                auto& here = sheet[std::size_t(y) * size + std::size_t(x)];
                for (const auto& w : waves) {
                    const float a = 6.2831853f * (w.x * float(x) + w.y * float(y)) / size + w.phase;
                    // Sharper crests than troughs, as water has them.
                    const float s = std::sin(a), c = std::cos(a), slope = w.high * (c - 0.45f * std::sin(2 * a));
                    here[0] += slope * w.x;
                    here[1] += slope * w.y;
                    here[2] += w.high * (s + 0.225f * (1 - 2 * s * s));
                }
                steep = std::max({steep, std::abs(here[0]), std::abs(here[1])});
                high = std::max(high, std::abs(here[2]));
            }
        std::vector<std::uint8_t> pixels;
        pixels.reserve(sheet.size() * 4);
        const auto byte = [](float v) { return std::uint8_t(std::clamp(v * 0.5f + 0.5f, 0.f, 1.f) * 255 + 0.5f); };
        for (const auto& here : sheet)
            pixels.insert(pixels.end(), {byte(here[0] / steep), byte(here[1] / steep), byte(here[2] / high), 255});
        const auto before = stats.texture_bytes;
        wave_map = upload({size, size, std::move(pixels), false});
        stats.texture_bytes = before;

        const auto& s = city.shore;
        const std::vector<float> deep{20, 200};
        const bool known = !s.values.empty();
        glGenTextures(1, &shore_map);
        bind(0, shore_map);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RG16F, known ? s.width : 1, known ? s.height : 1, 0, GL_RG, GL_FLOAT,
                     known ? s.values.data() : deep.data());
        for (const auto wrap : {GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T})
            glTexParameteri(GL_TEXTURE_2D, GLenum(wrap), GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        if (known) shore = {s.x, s.z, 1 / s.size_x, 1 / s.size_z};
        // The current: still water where none was worked out.
        const bool runs = known && !s.flow.empty();
        const std::vector<float> still{0, 0, 0, 0};
        glGenTextures(1, &flow_map);
        bind(0, flow_map);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA16F, runs ? s.flow_width : 1, runs ? s.flow_height : 1, 0, GL_RGBA, GL_FLOAT,
                     runs ? s.flow.data() : still.data());
        for (const auto wrap : {GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T})
            glTexParameteri(GL_TEXTURE_2D, GLenum(wrap), GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    }

    // Each fall a ribbon down its path, five vertices across, standing a little off the ground.
    void init_falls(const City& city) {
        for (const auto& fall : city.falls) {
            const auto& path = fall.path;
            if (path.size() < 3) continue;
            const auto run = run_down(fall);
            struct Corner {
                float position[3], normal[3], run[4];
            };
            std::vector<std::array<Corner, 5>> rows;
            float from = 0, widest = 0;
            Vec3 side{1, 0, 0};
            for (std::size_t i = 0; i < path.size(); ++i) {
                if (i > 0) from += std::hypot(path[i][0] - path[i - 1][0], path[i][1] - path[i - 1][1], path[i][2] - path[i - 1][2]);
                const auto& a = path[i > 0 ? i - 1 : 0];
                const auto& b = path[std::min(i + 1, path.size() - 1)];
                const Vec3 along = normalize({b[0] - a[0], b[1] - a[1], b[2] - a[2]});
                if (std::hypot(along[0], along[2]) > 1e-3f) side = normalize({-along[2], 0, along[0]});
                auto up = normalize(cross(side, along));
                if (up[1] < 0) up = {-up[0], -up[1], -up[2]};
                const float steep = std::min(run.steep[i], 2.5f);
                const float width = fall.width * std::clamp(0.35f + from / 12, 0.35f, 1.f) * (1 + 0.1f * steep);
                widest = std::max(widest, width);
                std::array<Corner, 5> row{};
                for (int k = 0; k < 5; ++k) {
                    const float across = float(k - 2) / 2, lift = 0.7f + 0.5f * steep + 0.35f * (1 - across * across);
                    auto& c = row[std::size_t(k)];
                    for (std::size_t r = 0; r < 3; ++r) c.position[r] = path[i][r] + side[r] * across * width / 2 + up[r] * lift, c.normal[r] = up[r];
                    c.run[0] = across * width, c.run[1] = run.seconds[i], c.run[2] = run.steep[i], c.run[3] = from;
                }
                rows.push_back(row);
            }
            for (auto& row : rows)
                for (auto& c : row) c.run[0] /= std::max(widest, 0.1f);
            std::vector<Corner> corners;
            for (std::size_t i = 0; i + 1 < rows.size(); ++i)
                for (std::size_t k = 0; k + 1 < 5; ++k)
                    for (const auto& [r, q] : {std::pair{i, k}, std::pair{i + 1, k}, std::pair{i + 1, k + 1}, std::pair{i, k}, std::pair{i + 1, k + 1}, std::pair{i, k + 1}})
                        corners.push_back(rows[r][q]);
            FallDraw draw;
            draw.vertices = GLsizei(corners.size());
            draw.half = widest / 2;
            draw.lands = path.back();
            draw.splash = fall.width * 0.45f;
            Vec3 low = path[0], high = path[0];
            for (const auto& p : path)
                for (std::size_t r = 0; r < 3; ++r) low[r] = std::min(low[r], p[r]), high[r] = std::max(high[r], p[r]);
            draw.sphere = {(low[0] + high[0]) / 2, (low[1] + high[1]) / 2, (low[2] + high[2]) / 2,
                           std::hypot(high[0] - low[0], high[1] - low[1], high[2] - low[2]) / 2 + fall.width + 10};
            gl.GenVertexArrays(1, &draw.array);
            gl.BindVertexArray(draw.array);
            gl.GenBuffers(1, &draw.buffer);
            gl.BindBuffer(GL_ARRAY_BUFFER, draw.buffer);
            gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(corners.size() * sizeof(Corner)), corners.data(), GL_STATIC_DRAW);
            for (const auto& [place, size, offset] : {std::tuple{0u, 3, offsetof(Corner, position)}, std::tuple{1u, 3, offsetof(Corner, normal)},
                                                      std::tuple{2u, 4, offsetof(Corner, run)}}) {
                gl.EnableVertexAttribArray(place);
                gl.VertexAttribPointer(place, size, GL_FLOAT, GL_FALSE, sizeof(Corner), reinterpret_cast<void*>(offset));
            }
            gl.BindVertexArray(0);
            fall_draws.push_back(draw);
        }
        if (fall_draws.empty()) return;
        fall_sheet = link_with(water_glsl::fall_sheet_fragment, water_glsl::fall_sheet_vertex, water_uniforms);
        if (!spray.id) spray = link_with(water_glsl::spray_fragment, water_glsl::spray_vertex, water_uniforms);
    }

    void init_lamps(const City& city) {
        lamps = city.lamps;
        const auto grid = spread(lamps);
        const int across = std::max(grid.width, 1), layer = std::max(grid.height, 1);
        std::vector<std::array<float, 4>> texels(std::size_t(across) * std::size_t(layer) * LampGrid::slots * 2);
        const std::size_t squares = std::size_t(across) * std::size_t(layer);
        for (std::size_t i = 0; i < grid.lamps.size(); ++i) {
            if (grid.lamps[i] < 0) continue;
            const auto& lamp = lamps[std::size_t(grid.lamps[i])];
            const auto& p = lamp.position;
            const std::size_t slot = i / squares, square = i % squares;
            texels[slot * 2 * squares + square] = {p[0], p[1], p[2], lamp.radius};
            texels[(slot * 2 + 1) * squares + square] = lamp.tint ? std::array<float, 4>{(*lamp.tint)[0], (*lamp.tint)[1], (*lamp.tint)[2], 2.f}
                                                                 : std::array<float, 4>{lamp.facing[0], lamp.facing[1], lamp.facing[2], float(kind_of(lamp))};
            if (throws_shadows(lamp)) {
                const auto at = (slot * 2 + 1) * squares + square;
                lamp_ways.try_emplace(grid.lamps[i], texels[at]).first->second.places.push_back({int(at % std::size_t(across)), int(at / std::size_t(across))});
            }
        }
        lamp_grid = {grid.x, grid.z, 1 / LampGrid::step};
        glGenTextures(1, &lamp_map);
        bind(0, lamp_map);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA32F, across, layer * LampGrid::slots * 2, 0, GL_RGBA, GL_FLOAT, texels.data());
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);

        std::vector<std::array<float, 4>> places; // where each halo shines, and its kind
        for (const auto& lamp : lamps)
            if (lamp.fire && !lamp.tint) places.push_back({lamp.position[0], lamp.position[1] - (lamp.flame ? 3.f : 1.f), lamp.position[2], float(kind_of(lamp))});
        halos = GLsizei(places.size());
        if (places.empty()) return;
        halo = link(halo_fragment_source, halo_vertex_source);
        gl.GenVertexArrays(1, &halo_array);
        gl.BindVertexArray(halo_array);
        gl.GenBuffers(1, &halo_buffer);
        gl.BindBuffer(GL_ARRAY_BUFFER, halo_buffer);
        gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(places.size() * sizeof(places[0])), places.data(), GL_STATIC_DRAW);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 4, GL_FLOAT, GL_FALSE, 0, nullptr);
        gl.VertexAttribDivisor(0, 1);
        gl.BindVertexArray(0);
    }

    void draw_halos(const Frame& frame) {
        if (!halos || frame.glow <= 0) return;
        start(halo, frame);
        glDepthMask(GL_FALSE);
        glEnable(GL_BLEND);
        glBlendFunc(GL_ONE, GL_ONE);
        glDisable(GL_CULL_FACE);
        gl.BindVertexArray(halo_array);
        gl.DrawArraysInstanced(GL_TRIANGLE_STRIP, 0, 4, halos);
        gl.BindVertexArray(0);
        glDisable(GL_BLEND);
        glDepthMask(GL_TRUE);
    }

    void init_tufts(const City& city) {
        tuft_chunks = city.tuft_chunks;
        if (city.tufts.empty()) return;
        tuft = link(tuft_fragment_source, tuft_vertex_source);
        gl.GenBuffers(1, &tuft_buffer);
        gl.BindBuffer(GL_ARRAY_BUFFER, tuft_buffer);
        gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(city.tufts.size() * sizeof(Tuft)), city.tufts.data(), GL_STATIC_DRAW);
        gl.GenVertexArrays(2, tuft_arrays);
        gl.GenBuffers(2, tuft_shapes);
        for (std::size_t kind = 0; kind < 2; ++kind) {
            const auto shape = kind ? stone_mesh() : grass_mesh();
            tuft_vertices[kind] = GLsizei(shape.size());
            gl.BindVertexArray(tuft_arrays[kind]);
            gl.BindBuffer(GL_ARRAY_BUFFER, tuft_shapes[kind]);
            gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(shape.size() * sizeof(TuftVertex)), shape.data(), GL_STATIC_DRAW);
            for (GLuint i = 0; i < 2; ++i) {
                gl.EnableVertexAttribArray(i);
                gl.VertexAttribPointer(i, 3, GL_FLOAT, GL_FALSE, sizeof(TuftVertex), reinterpret_cast<void*>(std::size_t(i) * 12));
            }
            for (GLuint i = 2; i < 5; ++i) {
                gl.EnableVertexAttribArray(i);
                gl.VertexAttribDivisor(i, 1);
            }
        }
        gl.BindVertexArray(0);
    }

    static std::array<std::array<float, 4>, 6> planes_of(const Mat4& clip) {
        // The clip box's planes in world space; a sphere behind one is out.
        std::array<std::array<float, 4>, 6> planes;
        for (std::size_t i = 0; i < 6; ++i) {
            const float sign = i % 2 ? -1.f : 1.f;
            for (std::size_t k = 0; k < 4; ++k) planes[i][k] = clip[k * 4 + 3] + sign * clip[k * 4 + i / 2];
            const float length = std::sqrt(dot({planes[i][0], planes[i][1], planes[i][2]}, {planes[i][0], planes[i][1], planes[i][2]}));
            if (length > 0)
                for (auto& value : planes[i]) value /= length;
        }
        return planes;
    }

    void draw_tufts(const Frame& frame) {
        if (tuft_chunks.empty() || !frame.layers[std::size_t(Layer::terrain)]) return;
        start(tuft, frame);
        glDisable(GL_CULL_FACE);
        const auto planes = planes_of(multiply(frame.projection, frame.view));
        for (const auto& chunk : tuft_chunks) {
            const auto& s = chunk.middle;
            if (!std::ranges::all_of(planes, [&](const auto& p) {
                    return p[0] * s[0] + p[1] * s[1] + p[2] * s[2] + p[3] > -chunk.radius;
                }))
                continue;
            gl.BindVertexArray(tuft_arrays[chunk.stone]);
            gl.BindBuffer(GL_ARRAY_BUFFER, tuft_buffer);
            const auto place = [&](GLuint at, GLint size, GLenum type, GLboolean norm, std::size_t offset) {
                gl.VertexAttribPointer(at, size, type, norm, sizeof(Tuft),
                                       reinterpret_cast<void*>(chunk.first * sizeof(Tuft) + offset));
            };
            place(2, 3, GL_FLOAT, GL_FALSE, offsetof(Tuft, position));
            place(3, 2, GL_FLOAT, GL_FALSE, offsetof(Tuft, angle));
            place(4, 4, GL_UNSIGNED_BYTE, GL_TRUE, offsetof(Tuft, color));
            set("u_stone", chunk.stone);
            gl.DrawArraysInstanced(GL_TRIANGLES, 0, tuft_vertices[chunk.stone], GLsizei(chunk.count));
            ++stats.draw_calls;
            stats.triangles += chunk.count * std::size_t(tuft_vertices[chunk.stone] / 3);
        }
        gl.BindVertexArray(0);
    }

    // Draws the groups `wanted` says yes to, without what lies outside clip.
    template <class Wanted, class Prepare>
    void draw_groups(const Mat4& clip, Wanted wanted, Prepare prepare, bool count) {
        const auto planes = planes_of(clip);
        std::vector<Mat4> all;
        struct Run {
            const Group* group;
            std::size_t first, count;
        };
        std::vector<Run> runs;
        for (const auto& group : groups) {
            if (!wanted(group)) continue;
            const auto first = all.size();
            for (std::size_t i = 0; i < group.matrices.size(); ++i) {
                const auto& s = group.spheres[i];
                if (keep_near && std::hypot(s[0] - (*keep_near)[0], s[1] - (*keep_near)[1], s[2] - (*keep_near)[2]) > (*keep_near)[3] + s[3]) continue;
                if (std::ranges::all_of(planes, [&](const auto& p) {
                        return p[0] * s[0] + p[1] * s[1] + p[2] * s[2] + p[3] > -s[3];
                    }))
                    all.push_back(group.motion.kind == Motion::Kind::none ? group.matrices[i] : multiply(group.matrices[i], group.pose));
            }
            if (all.size() > first) runs.push_back({&group, first, all.size() - first});
        }
        if (all.empty()) return;
        gl.BindBuffer(GL_ARRAY_BUFFER, instance_buffer);
        gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(all.size() * sizeof(Mat4)), all.data(), GL_STREAM_DRAW);
        for (const auto& run : runs) {
            const auto mesh = std::size_t(run.group->mesh);
            gl.BindVertexArray(meshes[mesh].vao);
            gl.BindBuffer(GL_ARRAY_BUFFER, instance_buffer);
            for (std::size_t i = 0; i < 4; ++i)
                gl.VertexAttribPointer(GLuint(4 + i), 4, GL_FLOAT, GL_FALSE, sizeof(Mat4),
                                       reinterpret_cast<void*>(run.first * sizeof(Mat4) + i * 16));
            static const Material plain;
            for (const auto& primitive : primitives[mesh]) {
                const auto& material = primitive.material >= 0 ? materials[std::size_t(primitive.material)] : plain;
                if (skip_basins && primitive.material >= 0 && basin_materials[std::size_t(primitive.material)]) continue;
                if constexpr (std::is_same_v<std::invoke_result_t<Prepare&, const Group&, const Material&>, bool>) {
                    if (!prepare(*run.group, material)) continue;
                } else {
                    prepare(*run.group, material);
                }
                gl.DrawElementsInstanced(GL_TRIANGLES, GLsizei(primitive.count), GL_UNSIGNED_INT,
                                         reinterpret_cast<void*>(std::size_t(primitive.first) * 4), GLsizei(run.count));
                if (count) ++stats.draw_calls;
            }
            if (count) {
                stats.instances += run.count;
                stats.triangles += run.count * triangles[mesh];
            }
        }
        gl.BindVertexArray(0);
    }

    void init_casters() {
        caster = link(caster_fragment_source, caster_vertex_source);
        gl.GenVertexArrays(1, &caster_array);
        gl.GenBuffers(1, &caster_buffer);
        gl.BindVertexArray(caster_array);
        gl.BindBuffer(GL_ARRAY_BUFFER, caster_buffer);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 3, GL_FLOAT, GL_FALSE, 5 * sizeof(float), nullptr);
        gl.EnableVertexAttribArray(1);
        gl.VertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 5 * sizeof(float), reinterpret_cast<const void*>(3 * sizeof(float)));
        gl.BindVertexArray(0);
        glGenTextures(1, &caster_map);
        bind(0, caster_map);
        for (const auto wrap : {GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T}) glTexParameteri(GL_TEXTURE_2D, GLenum(wrap), GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    }

    // Flat pictures have no side to show the sun: each stands upright, turned
    // towards it, with its left and right as the player sees them.
    void draw_casters(const Frame& frame, const Vec3& to_sun) {
        if (casters.empty()) return;
        auto right = normalize(Vec3{to_sun[2], 0, -to_sun[0]});
        if (right[0] * frame.view[0] + right[2] * frame.view[8] < 0) right = {-right[0], 0, -right[2]};
        // Under a high sun a shadow would end behind its own person, who faces
        // the player: it reaches at least 1.8 times their height.
        const float taller = std::max(1.f, 1.8f * to_sun[1] / std::max(std::hypot(to_sun[0], to_sun[2]), 0.1f));
        std::vector<float> corners;
        corners.reserve(casters.size() * 30);
        for (const auto& c : casters) {
            const auto corner = [&](bool far_side, bool high) {
                const float across = far_side ? c.right : c.left, up = high ? c.top : c.bottom;
                corners.insert(corners.end(), {c.feet[0] + right[0] * across, c.feet[1] + (up > 0 ? up * taller : up), c.feet[2] + right[2] * across,
                                               far_side ? c.u1 : c.u0, (high ? c.v0 : c.v1) / float(caster_height)});
            };
            corner(false, false), corner(true, false), corner(false, true);
            corner(true, false), corner(true, true), corner(false, true);
        }
        use(caster);
        set("u_projection", shadow_matrix);
        bind(0, caster_map);
        gl.BindVertexArray(caster_array);
        gl.BindBuffer(GL_ARRAY_BUFFER, caster_buffer);
        gl.BufferData(GL_ARRAY_BUFFER, GLsizeiptr(corners.size() * sizeof(float)), corners.data(), GL_DYNAMIC_DRAW);
        gl.DrawArraysInstanced(GL_TRIANGLES, 0, GLsizei(corners.size() / 5), 1);
        gl.BindVertexArray(0);
    }

    // Leaves, flags and all else that the vertex shader moves.
    void set_wind(const Group& g, const Material& m) {
        const bool foliage = g.layer == Layer::foliage;
        const bool tied = g.motion.kind == Motion::Kind::tied, cloth = tied || g.motion.kind == Motion::Kind::cloth;
        set("u_sway", foliage ? 1.f : 0.f);
        set("u_leaf", foliage && m.alpha_cut > 0 ? 1.f : 0.f);
        const auto& a = g.motion.axis;
        const std::array<float, 4> waves{a[0], a[1], a[2], cloth ? g.motion.keys[0][0] : 0.f};
        gl.Uniform4fv(at("u_cloth"), 1, waves.data());
        set("u_cloth_long", cloth ? g.motion.keys[0][1] : 1.f);
        set("u_tied", tied);
    }

    void draw_shadow_map(const Frame& frame) {
        const auto to_sun = normalize(frame.sun_direction);
        const auto side = normalize(cross(std::abs(to_sun[1]) > 0.99f ? Vec3{1, 0, 0} : Vec3{0, 1, 0}, to_sun));
        const auto up = cross(to_sun, side);
        const float r = frame.shadow_radius, depth = r + 400; // tall things outside still cast in
        // The middle moves in whole texels, so edges do not crawl.
        const float texel = 2 * r / shadow_size;
        const float x = std::round(dot(side, frame.shadow_center) / texel) * texel;
        const float y = std::round(dot(up, frame.shadow_center) / texel) * texel;
        const float z = dot(to_sun, frame.shadow_center);
        shadow_matrix = {side[0] / r, up[0] / r, -to_sun[0] / depth, 0, side[1] / r, up[1] / r, -to_sun[1] / depth, 0,
                         side[2] / r, up[2] / r, -to_sun[2] / depth, 0, -x / r,      -y / r,    z / depth,          1};

        GLint before = 0, viewport[4];
        glGetIntegerv(GL_FRAMEBUFFER_BINDING, &before);
        glGetIntegerv(GL_VIEWPORT, viewport);
        const auto scissor = glIsEnabled(GL_SCISSOR_TEST);
        glDisable(GL_SCISSOR_TEST);
        gl.BindFramebuffer(GL_FRAMEBUFFER, shadow_target);
        glViewport(0, 0, shadow_size, shadow_size);
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
        glDepthMask(GL_TRUE);
        glClear(GL_DEPTH_BUFFER_BIT);
        glDisable(GL_CULL_FACE);
        glEnable(GL_POLYGON_OFFSET_FILL);
        glPolygonOffset(1.5f, 3);
        use(shadow);
        set("u_projection", shadow_matrix);
        set("u_view", Mat4{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1});
        set("u_shadow", shadow_matrix);
        set("u_time", float(frame.time));
        draw_groups(
            shadow_matrix,
            [&](const Group& g) { return g.layer != Layer::water && frame.layers[std::size_t(g.layer)]; },
            [&](const Group& g, const Material& m) {
                set_wind(g, m);
                set("u_alpha_cut", m.alpha_cut);
                bind_image(0, m.alpha_cut > 0 ? m.color_image : -1);
            },
            false);
        draw_casters(frame, to_sun);
        glDisable(GL_POLYGON_OFFSET_FILL);
        gl.BindFramebuffer(GL_FRAMEBUFFER, GLuint(before));
        glViewport(viewport[0], viewport[1], viewport[2], viewport[3]);
        if (scissor) glEnable(GL_SCISSOR_TEST);
    }

    // --- basins, spills and their mirror (water.hpp, water_shaders.hpp) -----

    Program link_with(const char* fragment, const char* vertex, std::initializer_list<const char*> more) {
        auto program = link(fragment, vertex);
        for (const auto* name : more) program.places[name] = gl.GetUniformLocation(program.id, name);
        return program;
    }

    void init_basins(const City& city) {
        basin_materials.clear();
        for (const auto& material : materials) basin_materials.push_back(is_basin_water(material.name));
        basin_meshes.assign(city.meshes.size(), false);
        for (std::size_t i = 0; i < city.meshes.size(); ++i)
            for (const auto& primitive : city.meshes[i].primitives)
                if (primitive.material >= 0 && basin_materials[std::size_t(primitive.material)]) basin_meshes[i] = true;
        basins = find_basins(city);
        spills = find_spills(basins);
        // The water layer is mirrored when it lies level, as rivers and moats here do.
        float low = 1e30f, high = -1e30f;
        for (const auto& instance : city.instances) {
            if (instance.layer != Layer::water) continue;
            const auto& m = instance.matrix;
            for (const auto& v : city.meshes[std::size_t(instance.mesh)].vertices) {
                const float y = m[1] * v.position[0] + m[5] * v.position[1] + m[9] * v.position[2] + m[13];
                low = std::min(low, y), high = std::max(high, y);
            }
        }
        if (low <= high && high - low < 0.1f) water_level = (low + high) / 2;
        if (std::ranges::none_of(basin_meshes, [](bool b) { return b; })) return;
        basin = link_with(water_glsl::basin_fragment, vertex_source, water_uniforms);
        if (spills.empty()) return;
        spill = link_with(water_glsl::spill_fragment, water_glsl::spill_vertex, water_uniforms);
        spray = link_with(water_glsl::spray_fragment, water_glsl::spray_vertex, water_uniforms);
    }

    static Vec3 eye_of(const Mat4& v) {
        Vec3 eye{};
        for (std::size_t k = 0; k < 3; ++k) eye[k] = -(v[k * 4] * v[12] + v[k * 4 + 1] * v[13] + v[k * 4 + 2] * v[14]);
        return eye;
    }

    // The picture seen in the water at height y, drawn from under it at half size.
    void draw_mirror(const Frame& frame, float y, const std::array<float, 4>& reach, const std::array<GLint, 4>& box) {
        GLint before = 0;
        glGetIntegerv(GL_FRAMEBUFFER_BINDING, &before);
        // Half size, and no wider than about a thousand: the waves bend it anyway.
        const int shrink = std::max(2, (box[2] + 999) / 1000);
        const int width = std::max(box[2] / shrink, 1), height = std::max(box[3] / shrink, 1);
        if (!mirror_target || width != mirror_width || height != mirror_height) {
            if (!mirror_target) {
                gl.GenFramebuffers(1, &mirror_target);
                glGenTextures(1, &mirror_color);
                glGenTextures(1, &mirror_depth);
            }
            bind(14, mirror_color);
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, width, height, 0, GL_RGBA, GL_UNSIGNED_BYTE, nullptr);
            for (const auto wrap : {GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T}) glTexParameteri(GL_TEXTURE_2D, GLenum(wrap), GL_CLAMP_TO_EDGE);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            bind(14, mirror_depth);
            glTexImage2D(GL_TEXTURE_2D, 0, GL_DEPTH_COMPONENT24, width, height, 0, GL_DEPTH_COMPONENT, GL_FLOAT, nullptr);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            gl.BindFramebuffer(GL_FRAMEBUFFER, mirror_target);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, mirror_color, 0);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_DEPTH_ATTACHMENT, GL_TEXTURE_2D, mirror_depth, 0);
            mirror_width = width, mirror_height = height;
        }
        const auto scissor = glIsEnabled(GL_SCISSOR_TEST);
        glDisable(GL_SCISSOR_TEST);
        gl.BindFramebuffer(GL_FRAMEBUFFER, mirror_target);
        glDrawBuffer(GL_COLOR_ATTACHMENT0);
        glViewport(0, 0, width, height);
        glDisable(GL_BLEND);
        glDepthMask(GL_TRUE);
        glClear(GL_DEPTH_BUFFER_BIT);
        Frame mirror = frame;
        mirror.view = mirrored_view(frame.view, y);
        mirror.fade = false;
        start(backdrop, mirror);
        set("u_zenith", frame.zenith);
        set("u_horizon", frame.horizon);
        glDisable(GL_DEPTH_TEST);
        glDisable(GL_CULL_FACE);
        gl.BindVertexArray(fall_array);
        gl.DrawArraysInstanced(GL_TRIANGLE_STRIP, 0, 4, 1);
        gl.BindVertexArray(0);
        mirror.projection = clipped_projection(frame.projection, mirror.view, y - 0.3f);
        start(scene, mirror);
        for (std::size_t i = 0; i < 6; ++i) bind_image(int(4 + i), ground_images[i]);
        const bool mirrored_view = determinant(mirror.view) < 0;
        keep_near = reach;
        draw_groups(
            multiply(mirror.projection, mirror.view),
            [&](const Group& g) { return g.layer != Layer::water && frame.layers[std::size_t(g.layer)]; },
            [&](const Group& g, const Material& m) {
                set_wind(g, m);
                const bool laid = m.splat && ground_images[0] >= 0;
                gl.Uniform1i(at("u_surface"), g.layer == Layer::building ? 3 : g.layer != Layer::terrain ? 0 : laid ? 1 : 2);
                set("u_foliage", g.layer == Layer::foliage && m.alpha_cut > 0 ? 1.f : 0.f);
                set("u_use_fade", false);
                set("u_window", g.layer == Layer::building && m.name.starts_with("lattice_") ? 1.f : 0.f);
                gl.Uniform4fv(at("u_color"), 1, m.color.data());
                set("u_emissive", m.emissive);
                set("u_roughness", m.roughness);
                set("u_metallic", m.metallic);
                set("u_normal_scale", m.normal_scale);
                set("u_alpha_cut", m.alpha_cut);
                set("u_has_normal", m.normal_image >= 0);
                set("u_has_glow", m.glow_image >= 0);
                bind_image(13, m.glow_image);
                set("u_has_roughness", m.roughness_image >= 0);
                bind_image(0, m.color_image);
                bind_image(1, m.normal_image);
                bind_image(2, m.roughness_image);
                m.two_sided ? glDisable(GL_CULL_FACE) : glEnable(GL_CULL_FACE);
                glFrontFace(mirrored_view != g.mirrored ? GL_CW : GL_CCW);
            },
            false);
        keep_near.reset();
        glDisable(GL_CULL_FACE);
        glFrontFace(GL_CCW);
        gl.BindFramebuffer(GL_FRAMEBUFFER, GLuint(before));
        glViewport(box[0], box[1], box[2], box[3]);
        if (scissor) glEnable(GL_SCISSOR_TEST);
    }

    // Uniforms every water surface shares: the mirror and the picture under the water.
    void share_water() {
        gl.Uniform4fv(at("u_view_box"), 1, view_box.data());
        gl.Uniform4fv(at("u_mirror"), 1, mirror_now.data());
        gl.Uniform4fv(at("u_refract"), 1, refract_now.data());
        gl.Uniform1i(at("u_reflection"), 14);
        gl.Uniform1i(at("u_scene"), 15);
        bind(14, mirror_color);
        bind(15, scene_color);
    }

    // Copies what is drawn so far, the bed under the water, so the waves can bend it.
    // Only from a target whose colour this can match; otherwise the bed is not bent.
    void copy_scene(const std::array<GLint, 4>& box) {
        refract_now = {};
        if (!blit || !attachment) return;
        GLint before = 0;
        glGetIntegerv(GL_FRAMEBUFFER_BINDING, &before);
        if (before == 0) return;
        GLint kind = 0, red = 0, type = 0, srgb = 0;
        attachment(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_FRAMEBUFFER_ATTACHMENT_OBJECT_TYPE, &kind);
        if (kind == GL_NONE) return;
        attachment(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_FRAMEBUFFER_ATTACHMENT_RED_SIZE, &red);
        attachment(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_FRAMEBUFFER_ATTACHMENT_COMPONENT_TYPE, &type);
        attachment(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_FRAMEBUFFER_ATTACHMENT_COLOR_ENCODING, &srgb);
        const GLint format = type == GL_FLOAT ? (red == 32 ? GL_RGBA32F : GL_RGBA16F) : red == 8 ? (srgb == GL_SRGB ? GL_SRGB8_ALPHA8 : GL_RGBA8) : 0;
        if (!format) return;
        const int width = box[2], height = box[3];
        if (!scene_target || width != scene_width || height != scene_height || format != scene_format) {
            if (!scene_target) {
                gl.GenFramebuffers(1, &scene_target);
                glGenTextures(1, &scene_color);
            }
            bind(15, scene_color);
            glTexImage2D(GL_TEXTURE_2D, 0, format, width, height, 0, GL_RGBA, GL_UNSIGNED_BYTE, nullptr);
            for (const auto wrap : {GL_TEXTURE_WRAP_S, GL_TEXTURE_WRAP_T}) glTexParameteri(GL_TEXTURE_2D, GLenum(wrap), GL_CLAMP_TO_EDGE);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            gl.BindFramebuffer(GL_FRAMEBUFFER, scene_target);
            gl.FramebufferTexture2D(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, scene_color, 0);
            scene_width = width, scene_height = height, scene_format = format;
        }
        const auto scissor = glIsEnabled(GL_SCISSOR_TEST);
        glDisable(GL_SCISSOR_TEST);
        gl.BindFramebuffer(GL_READ_FRAMEBUFFER, GLuint(before));
        gl.BindFramebuffer(GL_DRAW_FRAMEBUFFER, scene_target);
        blit(box[0], box[1], box[0] + width, box[1] + height, 0, 0, width, height, GL_COLOR_BUFFER_BIT, GL_NEAREST);
        gl.BindFramebuffer(GL_FRAMEBUFFER, GLuint(before));
        if (scissor) glEnable(GL_SCISSOR_TEST);
        refract_now = {1, 0.012f, 0, 0};
    }

    // Before any water is drawn: its mirror, and the copy of what lies under it.
    void prepare_water(const Frame& frame) {
        mirror_now = {};
        refract_now = {};
        std::array<GLint, 4> box{};
        glGetIntegerv(GL_VIEWPORT, box.data());
        view_box = {float(box[0]), float(box[1]), float(box[2]), float(box[3])};
        const auto planes = planes_of(multiply(frame.projection, frame.view));
        const auto seen = [&](const std::array<float, 4>& s) {
            return std::ranges::all_of(planes, [&](const auto& p) { return p[0] * s[0] + p[1] * s[1] + p[2] * s[2] + p[3] > -s[3]; });
        };
        const auto eye = eye_of(frame.view);
        const auto& middle = frame.shadow_center;
        // The widest near basin, or the level water layer, whichever the picture is about.
        const Basin* best = nullptr;
        if (basin.id && frame.layers[std::size_t(Layer::building)])
            for (const auto& b : basins)
                if (b.radius >= 8 && seen({b.center[0], b.center[1], b.center[2], b.rim}) &&
                    std::hypot(b.center[0] - eye[0], b.center[1] - eye[1], b.center[2] - eye[2]) < 900 &&
                    std::hypot(b.center[0] - middle[0], b.center[2] - middle[2]) < 400 && (!best || b.radius > best->radius))
                    best = &b;
        bool water_seen = false;
        if (frame.layers[std::size_t(Layer::water)])
            for (const auto& g : groups)
                if (g.layer == Layer::water)
                    for (const auto& s : g.spheres) water_seen = water_seen || seen(s);
        const bool river = !best && water_level && water_seen;
        const bool basin_seen = basin.id && frame.layers[std::size_t(Layer::building)] &&
                                std::ranges::any_of(basins, [&](const Basin& b) { return seen({b.center[0], b.center[1], b.center[2], b.rim}); });
        // Bending the bed costs a copy of the whole (supersampled, multisampled) picture:
        // about 0.85 ms at 1920x1080 on an RTX 3090, too much for what it shows. Off.
        constexpr bool bend_bed = false;
        if (bend_bed && (water_seen || basin_seen)) copy_scene(box);
        if (best) {
            draw_mirror(frame, best->center[1], {best->center[0], best->center[1], best->center[2], 260 + best->radius}, box);
            mirror_now = {best->center[1], 1, 0.018f, 0};
        } else if (river) {
            draw_mirror(frame, *water_level, {middle[0], *water_level, middle[2], std::max(frame.shadow_radius * 1.6f, 300.f)}, box);
            mirror_now = {*water_level, 1, 0.012f, 0};
        }
    }

    void draw_basins(const Frame& frame) {
        if (!basin.id || !frame.layers[std::size_t(Layer::building)]) return;
        const auto clip = multiply(frame.projection, frame.view);
        const auto planes = planes_of(clip);
        const auto eye = eye_of(frame.view);
        const auto seen = [&](const Vec3& c, float r) {
            return std::ranges::all_of(planes, [&](const auto& p) { return p[0] * c[0] + p[1] * c[1] + p[2] * c[2] + p[3] > -r; });
        };
        const auto away = [&](const Vec3& c) { return std::hypot(c[0] - eye[0], c[1] - eye[1], c[2] - eye[2]); };
        std::vector<const Basin*> nearby;
        for (const auto& b : basins)
            if (seen(b.center, b.rim + 2)) nearby.push_back(&b);
        std::ranges::sort(nearby, {}, [&](const Basin* b) { return away(b->center); });
        if (nearby.size() > 8) nearby.resize(8);
        std::vector<const Spill*> falling;
        for (const auto& s : spills)
            if (seen({s.center[0], s.center[1] - s.drop / 2, s.center[2]}, s.lands + s.drop + 3)) falling.push_back(&s);
        std::ranges::sort(falling, {}, [&](const Spill* s) { return away(s->center); });
        if (falling.size() > 4) falling.resize(4);


        std::array<std::array<float, 4>, 8> places{}, beds{};
        for (std::size_t i = 0; i < nearby.size(); ++i) {
            places[i] = {nearby[i]->center[0], nearby[i]->center[1], nearby[i]->center[2], nearby[i]->radius};
            beds[i] = {nearby[i]->depth, nearby[i]->closed ? 1.f : 0.f, 0, 0};
        }
        std::array<std::array<float, 4>, 4> drops{}, shapes{};
        for (std::size_t i = 0; i < falling.size(); ++i) {
            const auto& s = *falling[i];
            drops[i] = {s.center[0], s.center[1] - s.drop, s.center[2], s.lands};
            shapes[i] = {s.lip, s.drop, s.speed, s.seconds()};
        }
        const auto share = [&] {
            gl.Uniform4fv(at("u_basins"), 8, places[0].data());
            gl.Uniform4fv(at("u_basin_beds"), 8, beds[0].data());
            gl.Uniform4fv(at("u_spills"), 4, drops[0].data());
            gl.Uniform4fv(at("u_spill_shapes"), 4, shapes[0].data());
            set("u_zenith", frame.zenith);
            set("u_horizon", frame.horizon);
        };

        start(basin, frame);
        set("u_basin_color", basin_color);
        share();
        share_water();
        // The surface hides what lies behind it from the falling water and the spray.
        glDepthMask(GL_TRUE);
        glEnable(GL_BLEND);
        glBlendFunc(GL_ONE, GL_SRC1_COLOR);
        glDisable(GL_CULL_FACE);
        skip_basins = false;
        draw_groups(
            clip, [&](const Group& g) { return basin_meshes[std::size_t(g.mesh)] && frame.layers[std::size_t(g.layer)]; },
            [&](const Group&, const Material& m) {
                set("u_sway", 0.f);
                const std::array<float, 4> still{0, 1, 0, 0};
                gl.Uniform4fv(at("u_cloth"), 1, still.data());
                return is_basin_water(m.name);
            },
            true);
        skip_basins = true;
        glDepthMask(GL_FALSE);

        if (!falling.empty()) {
            glBlendFunc(GL_ONE, GL_ONE_MINUS_SRC_ALPHA);
            gl.BindVertexArray(fall_array);
            start(spill, frame);
            share();
            for (std::size_t i = 0; i < falling.size(); ++i) {
                gl.Uniform4fv(at("u_spill"), 1, drops[i].data());
                gl.Uniform4fv(at("u_spill_shape"), 1, shapes[i].data());
                glDrawArrays(GL_TRIANGLES, 0, 160 * 14 * 6);
            }
            start(spray, frame);
            constexpr int drop_count = 260, mist = 24;
            gl.Uniform1i(at("u_drops"), drop_count);
            set("u_burst", 1.f);
            for (std::size_t i = 0; i < falling.size(); ++i) {
                gl.Uniform4fv(at("u_spill"), 1, drops[i].data());
                gl.Uniform4fv(at("u_spill_shape"), 1, shapes[i].data());
                gl.DrawArraysInstanced(GL_TRIANGLE_STRIP, 0, 4, drop_count + mist);
            }
            gl.BindVertexArray(0);
        }
        glDepthMask(GL_TRUE);
        glDisable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    }

    // Falls over what is drawn, then their spray and mist where they land.
    void draw_falls(const Frame& frame) {
        if (fall_draws.empty()) return;
        const auto planes = planes_of(multiply(frame.projection, frame.view));
        std::vector<const FallDraw*> seen;
        for (const auto& f : fall_draws)
            if (std::ranges::all_of(planes, [&](const auto& p) { return p[0] * f.sphere[0] + p[1] * f.sphere[1] + p[2] * f.sphere[2] + p[3] > -f.sphere[3]; }))
                seen.push_back(&f);
        if (seen.empty()) return;
        glDepthMask(GL_FALSE);
        glEnable(GL_BLEND);
        glBlendFunc(GL_ONE, GL_ONE_MINUS_SRC_ALPHA);
        glDisable(GL_CULL_FACE);
        glEnable(GL_POLYGON_OFFSET_FILL);
        glPolygonOffset(-1.f, -4);
        start(fall_sheet, frame);
        set("u_zenith", frame.zenith);
        set("u_horizon", frame.horizon);
        for (const auto* f : seen) {
            set("u_half", f->half);
            gl.BindVertexArray(f->array);
            glDrawArrays(GL_TRIANGLES, 0, f->vertices);
        }
        glDisable(GL_POLYGON_OFFSET_FILL);
        start(spray, frame);
        constexpr int drop_count = 420, mist = 48;
        gl.Uniform1i(at("u_drops"), drop_count);
        set("u_burst", 2.2f);
        gl.BindVertexArray(fall_array);
        for (const auto* f : seen) {
            const std::array<float, 4> where{f->lands[0], f->lands[1], f->lands[2], f->splash};
            gl.Uniform4fv(at("u_spill"), 1, where.data());
            gl.DrawArraysInstanced(GL_TRIANGLE_STRIP, 0, 4, drop_count + mist);
        }
        gl.BindVertexArray(0);
        glDisable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    }

    void start(const Program& program, const Frame& frame) {
        use(program);
        set("u_projection", frame.projection);
        set("u_view", frame.view);
        set("u_shadow", shadow_matrix);
        set("u_time", float(frame.time));
        set("u_shadow_texel", 2 * frame.shadow_radius / shadow_size);
        const auto& v = frame.view;
        Vec3 eye{};
        for (std::size_t k = 0; k < 3; ++k) eye[k] = -(v[k * 4] * v[12] + v[k * 4 + 1] * v[13] + v[k * 4 + 2] * v[14]);
        set("u_eye", eye);
        set("u_sun_direction", normalize(frame.sun_direction));
        set("u_sun_color", frame.sun_color);
        set("u_sky", frame.sky_color);
        set("u_ground", frame.ground_color);
        set("u_exposure", frame.exposure);
        set("u_cover", frame.clouds ? frame.cover : -12.f); // far past any cloud: open_sky() gives 1
        set("u_glow", frame.glow);
        set("u_wet", frame.wet);
        set("u_snow", frame.lying_snow);
        set("u_rain", frame.rain);
        set("u_mist", frame.mist);
        set("u_mist_color", frame.mist_color);
        set("u_middle", frame.shadow_center);
        gl.Uniform4fv(at("u_tone"), 1, frame.tone.data());
        set("u_vivid", own_light ? day_vivid - 1 : (day_vivid - 1) * (1 - std::clamp(frame.glow, 0.f, 1.f)));
        gl.Uniform4fv(at("u_shore"), 1, shore.data());
        set("u_lamps", lamp_grid);
        if (floor_map) bind(16, floor_map);
        gl.Uniform4fv(at("u_floor"), 1, floor_scale.data());
        // By night the lamps that cast the painted light burn themselves.
        set("u_floor_over", own_light ? floor_over : floor_over * (1 - 0.7f * std::clamp(frame.glow, 0.f, 1.f)));
        bind(12, lamp_map);
        bind(10, wave_map);
        bind(11, shore_map);
        set("u_use_shadow", frame.shadows);
        set("u_use_fog", frame.fog);
        set("u_fog_color", frame.fog_color);
        gl.Uniform2f(at("u_fog"), frame.fog_near, std::max(frame.fog_far, frame.fog_near + 1));
        gl.Uniform3fv(at("u_fade_target"), GLsizei(frame.fade_targets.size()), frame.fade_targets[0].data());
        gl.Uniform1i(at("u_fade_count"), frame.fade_count);
        GLint samples = 0;
        glGetIntegerv(GL_SAMPLES, &samples);
        set("u_dither", samples < 2);
        gl.Uniform2f(at("u_fade"), frame.fade_radius, frame.fade_opacity);
        bind(3, shadow_map);
        gl.ActiveTexture(GL_TEXTURE14);
        glBindTexture(GL_TEXTURE_2D_ARRAY, lamp_shadow_map);
        gl.Uniform1i(at("u_lamp_shadows"), frame.shadows && frame.lamp_shadows && frame.glow > 0 ? lamp_shadow_count : 0);
        if (lamp_shadow_count > 0) {
            gl.Uniform4fv(at("u_lamp_shadow_place[0]"), lamp_shadow_count, lamp_shadow_places[0].data());
            gl.UniformMatrix4fv(at("u_lamp_shadow_matrix[0]"), lamp_shadow_count, GL_FALSE, lamp_shadow_matrices[0].data());
        }
        glEnable(GL_DEPTH_TEST);
        glDepthFunc(GL_LEQUAL);
    }
};

Renderer::Renderer(const City& city, GetProc get_proc) : impl_(std::make_unique<Impl>(get_proc)) { impl_->init(city); }
Renderer::~Renderer() = default;
const Renderer::Stats& Renderer::stats() const { return impl_->stats; }
bool Renderer::own_light() const { return impl_->own_light.has_value(); }

void Renderer::draw(const Frame& given) {
    auto& my = *impl_;
    const Frame frame = my.lit(given);
    my.stats.draw_calls = my.stats.instances = my.stats.triangles = 0;
    for (auto& group : my.groups)
        if (group.motion.kind != Motion::Kind::none) group.pose = pose(group.motion, frame.time, frame.hour);
    if (frame.shadows) my.draw_shadow_map(frame);
    my.lamp_shadow_count = 0;
    if (frame.shadows && frame.lamp_shadows && frame.glow > 0) my.draw_lamp_shadows(frame);
    glEnable(GL_DEPTH_TEST);
    my.start(my.scene, frame);
    for (std::size_t i = 0; i < 6; ++i) my.bind_image(int(4 + i), my.ground_images[i]);
    glDepthMask(GL_TRUE);
    glDisable(GL_BLEND);
    glCullFace(GL_BACK);
    // ro_client's view mirrors Z, which turns every triangle round on screen.
    const bool mirrored_view = determinant(frame.view) < 0;
    my.draw_groups(
        multiply(frame.projection, frame.view),
        [&](const Impl::Group& g) { return g.layer != Layer::water && frame.layers[std::size_t(g.layer)]; },
        [&](const Impl::Group& g, const Material& m) {
            const bool foliage = g.layer == Layer::foliage, fade = frame.fade && g.layer != Layer::terrain;
            my.set_wind(g, m);
            const bool laid = m.splat && my.ground_images[0] >= 0;
            const bool basin = m.name == "pron_water" || m.name == "water_still" || m.name.ends_with(":water");
            my.gl.Uniform1i(my.at("u_surface"), basin ? 4 : g.layer == Layer::building ? 3 : g.layer != Layer::terrain ? 0 : laid ? 1 : 2);
            my.set("u_foliage", foliage && m.alpha_cut > 0 ? 1.f : 0.f);
            my.set("u_use_fade", fade);
            my.set("u_window", !m.name.starts_with("lattice_") ? 0.f : m.name.find("lamp") != m.name.npos ? 2.f : g.layer == Layer::building ? 1.f : 0.f);
            my.gl.Uniform4fv(my.at("u_color"), 1, m.color.data());
            auto shine = m.emissive;
            if (m.name == "flame" || m.name == "ember")
                for (auto& value : shine) value *= 0.86f + 0.12f * float(std::sin(frame.time * 9)) + 0.08f * float(std::sin(frame.time * 23 + 1));
            my.set("u_emissive", shine);
            my.set("u_roughness", m.roughness);
            my.set("u_metallic", m.metallic);
            my.set("u_normal_scale", m.normal_scale);
            my.set("u_alpha_cut", m.alpha_cut);
            my.set("u_has_normal", m.normal_image >= 0);
            my.set("u_has_glow", m.glow_image >= 0);
            my.bind_image(13, m.glow_image);
            my.set("u_has_roughness", m.roughness_image >= 0);
            my.bind_image(0, m.color_image);
            my.bind_image(1, m.normal_image);
            my.bind_image(2, m.roughness_image);
            fade || m.alpha_cut > 0 ? glEnable(GL_SAMPLE_ALPHA_TO_COVERAGE) : glDisable(GL_SAMPLE_ALPHA_TO_COVERAGE);
            m.two_sided ? glDisable(GL_CULL_FACE) : glEnable(GL_CULL_FACE);
            glFrontFace(mirrored_view != g.mirrored ? GL_CW : GL_CCW);
        },
        true);
    glDisable(GL_SAMPLE_ALPHA_TO_COVERAGE);
    my.draw_tufts(frame);
    // The sky after the town, at the far plane: drawn only where nothing stands (the depth still
    // clear), so its pixels are not shaded under every roof and wall first.
    my.start(my.backdrop, frame);
    my.set("u_zenith", frame.zenith);
    my.set("u_horizon", frame.horizon);
    glDepthMask(GL_FALSE);
    glDisable(GL_BLEND);
    glDisable(GL_CULL_FACE);
    my.gl.BindVertexArray(my.fall_array);
    my.gl.DrawArraysInstanced(GL_TRIANGLE_STRIP, 0, 4, 1);
    my.gl.BindVertexArray(0);
    glDepthMask(GL_TRUE);
    my.draw_halos(frame);
    glDisable(GL_CULL_FACE);
    glFrontFace(GL_CCW);
    my.gl.UseProgram(0);
    my.gl.ActiveTexture(GL_TEXTURE0);
}

void Renderer::draw_water(const Frame& given) {
    auto& my = *impl_;
    const Frame frame = my.lit(given);
    my.prepare_water(frame);
    my.draw_basins(frame);
    if (!frame.layers[std::size_t(Layer::water)]) {
        my.gl.UseProgram(0);
        my.gl.ActiveTexture(GL_TEXTURE0);
        return;
    }
    my.start(my.water, frame);
    my.share_water();
    my.set("u_zenith", frame.zenith);
    my.set("u_horizon", frame.horizon);
    my.gl.Uniform1i(my.at("u_flow_map"), 9);
    my.bind(9, my.flow_map);
    std::array<std::array<float, 4>, 4> lands{};
    for (std::size_t i = 0; i < std::min<std::size_t>(my.fall_draws.size(), 4); ++i) {
        const auto& f = my.fall_draws[i];
        lands[i] = {f.lands[0], f.lands[1], f.lands[2], f.splash};
    }
    my.gl.Uniform4fv(my.at("u_falls"), 4, lands[0].data());
    glDepthMask(GL_FALSE);
    glEnable(GL_BLEND);
    glBlendFunc(GL_ONE, GL_SRC1_COLOR);
    glDisable(GL_CULL_FACE);
    my.draw_groups(
        multiply(frame.projection, frame.view), [](const Impl::Group& g) { return g.layer == Layer::water; },
        [&](const Impl::Group&, const Material& m) {
            my.set("u_sway", 0.f);
            my.gl.Uniform4fv(my.at("u_color"), 1, m.color.data());
        },
        true);
    my.bind_image(9, my.ground_images[5]);
    my.draw_falls(frame);
    glDepthMask(GL_TRUE);
    glDisable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    my.gl.UseProgram(0);
    my.gl.ActiveTexture(GL_TEXTURE0);
}

void Renderer::set_casters(const Casters& casters) {
    auto& my = *impl_;
    my.casters = casters.all();
    my.caster_height = casters.height();
    if (my.casters.empty()) return;
    my.gl.ActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, my.caster_map);
    GLint before = 4;
    glGetIntegerv(GL_UNPACK_ALIGNMENT, &before);
    glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_R8, Casters::width, casters.height(), 0, GL_RED, GL_UNSIGNED_BYTE, casters.sheet().data());
    glPixelStorei(GL_UNPACK_ALIGNMENT, before);
}

void Renderer::draw_weather(const Frame& given) {
    auto& my = *impl_;
    const Frame frame = my.lit(given);
    for (const bool flakes : {false, true}) {
        const float amount = flakes ? frame.snowfall : frame.rain;
        if (amount <= 0) continue;
        my.start(my.fall, frame);
        const float reach = std::clamp(frame.shadow_radius * 1.4f, 150.f, 700.f);
        my.set("u_flakes", flakes);
        my.set("u_reach", reach);
        glDepthMask(GL_FALSE);
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
        glDisable(GL_CULL_FACE);
        my.gl.BindVertexArray(my.fall_array);
        const float per_area = flakes ? 0.030f : 0.022f;
        my.gl.DrawArraysInstanced(GL_TRIANGLE_STRIP, 0, 4, GLsizei(std::min(amount * per_area * reach * reach, 9000.f)));
        my.gl.BindVertexArray(0);
        glDepthMask(GL_TRUE);
        glDisable(GL_BLEND);
    }
    my.gl.UseProgram(0);
    my.gl.ActiveTexture(GL_TEXTURE0);
}

Vec3 Renderer::light_on(const Frame& given, const Vec3& place) const {
    const Frame frame = impl_->lit(given);
    // Against the light the city was made in, as the screen shows it.
    static const Frame day;
    Vec3 total{};
    if (frame.glow > 0)
        for (const auto& lamp : impl_->lamps) {
            const auto& p = lamp.position;
            const Vec3 d{p[0] - place[0], p[1] - place[1], p[2] - place[2]};
            const float d2 = d[0] * d[0] + d[1] * d[1] + d[2] * d[2];
            float k = lamp_falloff(d2, lamp.radius, size_of(lamp));
            if (kind_of(lamp) == LampKind::glass) k *= lamp_cone(d[1] / std::max(std::sqrt(d2), 1e-3f));
            if (kind_of(lamp) == LampKind::paper_window) k *= window_below(place[1] - p[1]);
            if (k <= 0 || (looks_out(kind_of(lamp)) && d[0] * lamp.facing[0] + d[1] * lamp.facing[1] + d[2] * lamp.facing[2] > 0)) continue;
            // A standing picture faces the eye: about half of it turns to the lamp.
            for (std::size_t c = 0; c < 3; ++c) total[c] += light_of(lamp)[c] * frame.glow * k * 0.6f;
        }
    for (std::size_t c = 0; c < 3; ++c) {
        const auto plain = [c](const Frame& f) { return f.sky_color[c] + f.sun_color[c] * 0.5f; };
        total[c] = std::clamp(std::pow((total[c] + plain(frame)) / plain(day), 1 / 2.2f) * 0.92f + 0.08f, 0.f, 1.f);
    }
    // In a town that keeps the original's coloured dark, people stand out as they do there: it does not dim them.
    if (impl_->own_light && impl_->floor_scale[2] > 0)
        for (auto& c : total) c = 0.45f * c + 0.55f;
    return total;
}

} // namespace ro_city
