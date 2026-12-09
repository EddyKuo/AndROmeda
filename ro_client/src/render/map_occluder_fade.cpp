#include "render/map_occluder_fade.hpp"

#include "render/gl.hpp"

#include <algorithm>

namespace {
// OccluderFade.js: FADE_IN_MS, FADE_OUT_MS; dt capped at 100 ms.
constexpr double fade_in_ms = 150, fade_out_ms = 300;
} // namespace

OccluderFade::~OccluderFade() {
    if (query_) gl::glDeleteQueries(1, &query_);
}

void OccluderFade::begin_frame(const Mat4& view, double now_ms) {
    const auto inverse_view = inverse(view);
    eye_ = {inverse_view[12], inverse_view[13], inverse_view[14]};
    const double dt = last_ms_ >= 0 ? std::min(now_ms - last_ms_, 100.0) : 0.0;
    last_ms_ = now_ms;
    if (!active()) {
        strength_ = 0;
        return;
    }
    // pollQuery: read the result only once it is available.
    if (pending_) {
        GLuint available = 0;
        gl::glGetQueryObjectuiv(query_, GL_QUERY_RESULT_AVAILABLE, &available);
        if (available) {
            GLuint passed = 0;
            gl::glGetQueryObjectuiv(query_, GL_QUERY_RESULT, &passed);
            hit_ = passed != 0;
            pending_ = false;
        }
    }
    strength_ = hit_ ? float(std::min(1.0, strength_ + dt / fade_in_ms))
                     : float(std::max(0.0, strength_ - dt / fade_out_ms));
}

int OccluderFade::opaque_mode() const {
    if (!fading()) return occluder_mode::off;
    return setting == OccluderFadeSetting::alpha ? occluder_mode::alpha_opaque : occluder_mode::dither;
}

bool OccluderFade::begin_query() {
    if (!active() || pending_) return false;
    if (!query_) gl::glGenQueries(1, &query_);
    // ANY_SAMPLES_PASSED_CONSERVATIVE in WebGL 2; plain ANY_SAMPLES_PASSED is
    // the OpenGL 3.3 core equivalent.
    gl::glBeginQuery(GL_ANY_SAMPLES_PASSED, query_);
    return true;
}

void OccluderFade::end_query() {
    gl::glEndQuery(GL_ANY_SAMPLES_PASSED);
    pending_ = true;
}

// OccluderFade.glsl with OCCLUDER_FADE_END (0.5 cell) and the query cut
// (-0.5 cell) in world units.
// hd2d: up to 4 capsules (u_occluder_focus[0..u_occluder_count-1]); the
// fade is the largest of them and the query passes for any. With one target
// it is the same arithmetic as before.
const char* const occluder_fade_glsl = R"(
uniform int u_occluder_mode;
uniform vec3 u_occluder_eye;
uniform vec3 u_occluder_focus[4];
uniform int u_occluder_count;
uniform float u_occluder_radius, u_occluder_opacity, u_occluder_strength;
const float OCCLUDER_FADE_BAYER[16] = float[16](
     0.0,  8.0,  2.0, 10.0,
    12.0,  4.0, 14.0,  6.0,
     3.0, 11.0,  1.0,  9.0,
    15.0,  7.0, 13.0,  5.0);
const float OCCLUDER_FADE_END = 2.5;
vec2 occluder_fade_cylinder(vec3 world, vec3 focus) {
    vec3 axis = focus - u_occluder_eye;
    vec3 rel = world - u_occluder_eye;
    float len = max(length(axis), 0.01);
    float t = clamp(dot(rel, axis) / (len * len), 0.0, 1.0);
    vec3 level = vec3(axis.x, 0.0, axis.z);
    float flatness = length(level) / len;
    vec3 hdir = level / max(length(level), 0.01);
    vec3 cut = normalize(mix(axis / len, hdir, smoothstep(0.3, 0.6, flatness)));
    return vec2(length(rel - axis * t), dot(world - focus, cut));
}
float occluder_fade_amount(vec3 world) {
    float best = 0.0;
    for (int i = 0; i < 4; ++i) {
        if (i >= u_occluder_count) break;
        vec2 c = occluder_fade_cylinder(world, u_occluder_focus[i]);
        float radial = 1.0 - smoothstep(u_occluder_radius * 0.5, u_occluder_radius, c.x);
        float along = 1.0 - smoothstep(-OCCLUDER_FADE_END, 0.0, c.y);
        best = max(best, radial * along);
    }
    return best * u_occluder_strength;
}
bool occluder_fade(vec3 world, inout float alpha) {
    if (u_occluder_mode == 0) return true;
    if (u_occluder_mode == 4) {
        for (int i = 0; i < 4; ++i) {
            if (i >= u_occluder_count) break;
            vec2 c = occluder_fade_cylinder(world, u_occluder_focus[i]);
            if (c.x < u_occluder_radius && c.y < -2.5) return true;
        }
        return false;
    }
    float fade = occluder_fade_amount(world);
    float visibility = 1.0 - fade * (1.0 - u_occluder_opacity);
    if (u_occluder_mode == 1) {
        ivec2 p = ivec2(gl_FragCoord.xy) & 3;
        float threshold = (OCCLUDER_FADE_BAYER[p.x + p.y * 4] + 0.5) / 16.0;
        return visibility > threshold;
    }
    if (u_occluder_mode == 2) return fade < 0.01;
    if (fade < 0.01) return false;
    alpha *= visibility;
    return true;
}
)";
