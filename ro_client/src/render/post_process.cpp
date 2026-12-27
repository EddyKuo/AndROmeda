#include "render/post_process.hpp"

#include "render/dof_math.hpp"
#include "render/gl.hpp"

#include <SDL3/SDL_video.h>

#include <algorithm>
#include <cmath>
#include <iostream>
#include <string>

using namespace gl;

namespace {

// Entry points gl.hpp does not load (framebuffers): loaded here, so the
// shared loader is left as it is.
PFNGLGENFRAMEBUFFERSPROC gen_framebuffers = nullptr;
PFNGLBINDFRAMEBUFFERPROC bind_framebuffer = nullptr;
PFNGLDELETEFRAMEBUFFERSPROC delete_framebuffers = nullptr;
PFNGLFRAMEBUFFERTEXTURE2DPROC framebuffer_texture = nullptr;
PFNGLCHECKFRAMEBUFFERSTATUSPROC check_framebuffer = nullptr;
PFNGLGENRENDERBUFFERSPROC gen_renderbuffers = nullptr;
PFNGLBINDRENDERBUFFERPROC bind_renderbuffer = nullptr;
PFNGLDELETERENDERBUFFERSPROC delete_renderbuffers = nullptr;
PFNGLRENDERBUFFERSTORAGEPROC renderbuffer_storage = nullptr;
PFNGLFRAMEBUFFERRENDERBUFFERPROC framebuffer_renderbuffer = nullptr;
PFNGLUNIFORM2FPROC uniform2f = nullptr;
// hd2d: the multisampled scene buffer and its resolve.
PFNGLRENDERBUFFERSTORAGEMULTISAMPLEPROC renderbuffer_storage_multisample = nullptr;
PFNGLBLITFRAMEBUFFERPROC blit_framebuffer = nullptr;

template <typename T>
bool load(T& out, const char* name) {
    out = reinterpret_cast<T>(SDL_GL_GetProcAddress(name));
    return out != nullptr;
}

// Common.vs
const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec2 aPosition;
out vec2 vUv;
void main() {
    vUv = aPosition * 0.5 + 0.5;
    gl_Position = vec4(aPosition, 0.0, 1.0);
}
)";

const char* head = R"(#version 330 core
uniform sampler2D uTexture;
uniform vec2 uTexelSize;
in vec2 vUv;
out vec4 fragColor;
)";

// The scaled scene to the window (Upsampling.js: plain linear filtering).
const char* copy_source = R"(
void main() { fragColor = vec4(texture(uTexture, vUv).rgb, 1.0); }
)";

// GLSL/Vibrance.fs
const char* vibrance_source = R"(
uniform float uVibrance;
uniform vec3 uVibranceRGBBalance;
void main() {
    vec3 color = texture(uTexture, vUv).rgb;
    vec3 coefLuma = vec3(0.212656, 0.715158, 0.072186);
    float luma = dot(coefLuma, color);
    float max_color = max(color.r, max(color.g, color.b));
    float min_color = min(color.r, min(color.g, color.b));
    float color_saturation = max_color - min_color;
    vec3 coeffVibrance = uVibranceRGBBalance * uVibrance;
    float strength = 1.0 + (coeffVibrance.r * (1.0 - (sign(coeffVibrance.r) * color_saturation)));
    color.r = mix(luma, color.r, strength);
    strength = 1.0 + (coeffVibrance.g * (1.0 - (sign(coeffVibrance.g) * color_saturation)));
    color.g = mix(luma, color.g, strength);
    strength = 1.0 + (coeffVibrance.b * (1.0 - (sign(coeffVibrance.b) * color_saturation)));
    color.b = mix(luma, color.b, strength);
    fragColor = vec4(color, 1.0);
}
)";

// GLSL/CAS.fs
const char* cas_source = R"(
uniform float uContrast;
uniform float uSharpening;
void main() {
    vec3 a = texture(uTexture, vUv + vec2(-uTexelSize.x, -uTexelSize.y)).rgb;
    vec3 b = texture(uTexture, vUv + vec2(0.0, -uTexelSize.y)).rgb;
    vec3 c = texture(uTexture, vUv + vec2(uTexelSize.x, -uTexelSize.y)).rgb;
    vec3 d = texture(uTexture, vUv + vec2(-uTexelSize.x, 0.0)).rgb;
    vec3 e = texture(uTexture, vUv).rgb;
    vec3 f = texture(uTexture, vUv + vec2(uTexelSize.x, 0.0)).rgb;
    vec3 g = texture(uTexture, vUv + vec2(-uTexelSize.x, uTexelSize.y)).rgb;
    vec3 h = texture(uTexture, vUv + vec2(0.0, uTexelSize.y)).rgb;
    vec3 i = texture(uTexture, vUv + vec2(uTexelSize.x, uTexelSize.y)).rgb;
    vec3 mnRGB = min(min(min(d, e), min(f, b)), h);
    vec3 mnRGB2 = min(mnRGB, min(min(a, c), min(g, i)));
    mnRGB += mnRGB2;
    vec3 mxRGB = max(max(max(d, e), max(f, b)), h);
    vec3 mxRGB2 = max(mxRGB, max(max(a, c), max(g, i)));
    mxRGB += mxRGB2;
    // review full R1: CAS.fs divides by mxRGB (0 on black) and takes
    // inversesqrt(ampRGB) (0 when a channel's minimum is 0), both undefined
    // in GLSL. -1 / (inversesqrt(a) * peak) is -sqrt(a) / peak (FidelityFX
    // CAS's form), the same for a > 0 and 0 (no sharpening) at a = 0.
    vec3 rcpMRGB = 1.0 / max(mxRGB, vec3(1e-6));
    vec3 ampRGB = clamp(min(mnRGB, 2.0 - mxRGB) * rcpMRGB, 0.0, 1.0);
    ampRGB = sqrt(ampRGB);
    float peak = -3.0 * uContrast + 8.0;
    vec3 wRGB = -ampRGB / peak;
    vec3 rcpWeightRGB = 1.0 / (4.0 * wRGB + 1.0);
    vec3 window = (b + d) + (f + h);
    vec3 outColor = clamp((window * wRGB + e) * rcpWeightRGB, 0.0, 1.0);
    fragColor = vec4(mix(e, outColor, uSharpening), 1.0);
}
)";

// GLSL/FXAA.fs
const char* fxaa_source = R"(
uniform float uSubpix;
uniform float uEdgeThreshold;
uniform float uEdgeThresholdMin;
float luminance(vec3 rgb) { return dot(rgb, vec3(0.299, 0.587, 0.114)); }
void main() {
    vec3 rgbM = texture(uTexture, vUv).rgb;
    vec3 rgbNW = texture(uTexture, vUv + vec2(-uTexelSize.x, -uTexelSize.y)).rgb;
    vec3 rgbNE = texture(uTexture, vUv + vec2(uTexelSize.x, -uTexelSize.y)).rgb;
    vec3 rgbSW = texture(uTexture, vUv + vec2(-uTexelSize.x, uTexelSize.y)).rgb;
    vec3 rgbSE = texture(uTexture, vUv + vec2(uTexelSize.x, uTexelSize.y)).rgb;
    float lumaM = luminance(rgbM);
    float lumaNW = luminance(rgbNW);
    float lumaNE = luminance(rgbNE);
    float lumaSW = luminance(rgbSW);
    float lumaSE = luminance(rgbSE);
    float lumaMin = min(lumaM, min(min(lumaNW, lumaNE), min(lumaSW, lumaSE)));
    float lumaMax = max(lumaM, max(max(lumaNW, lumaNE), max(lumaSW, lumaSE)));
    float lumaRange = lumaMax - lumaMin;
    if (lumaRange < max(uEdgeThresholdMin, lumaMax * uEdgeThreshold)) {
        fragColor = vec4(rgbM, 1.0);
        return;
    }
    vec2 dir;
    dir.x = -((lumaNW + lumaNE) - (lumaSW + lumaSE));
    dir.y = ((lumaNW + lumaSW) - (lumaNE + lumaSE));
    float dirReduce = max((lumaNW + lumaNE + lumaSW + lumaSE) * 0.03125, 0.0078125);
    float rcpDirMin = 1.0 / (min(abs(dir.x), abs(dir.y)) + dirReduce);
    dir = min(vec2(8.0), max(vec2(-8.0), dir * rcpDirMin)) * uTexelSize;
    vec3 rgbA = 0.5 * (texture(uTexture, vUv + dir * (1.0 / 3.0 - 0.5)).rgb +
                       texture(uTexture, vUv + dir * (2.0 / 3.0 - 0.5)).rgb);
    vec3 rgbB = rgbA * 0.5 + 0.25 * (texture(uTexture, vUv + dir * -0.5).rgb + texture(uTexture, vUv + dir * 0.5).rgb);
    float lumaB = luminance(rgbB);
    fragColor = vec4((lumaB < lumaMin) || (lumaB > lumaMax) ? rgbA : rgbB, 1.0);
}
)";

// GLSL/Cartoon.fs
const char* cartoon_source = R"(
uniform float uPower;
uniform float uEdgeSlope;
void main() {
    vec3 color = texture(uTexture, vUv).rgb;
    const vec3 coefLuma = vec3(0.2126, 0.7152, 0.0722);
    float diff1 = dot(coefLuma, texture(uTexture, vUv + uTexelSize).rgb);
    diff1 = dot(vec4(coefLuma, -1.0), vec4(texture(uTexture, vUv - uTexelSize).rgb, diff1));
    float diff2 = dot(coefLuma, texture(uTexture, vUv + uTexelSize * vec2(1, -1)).rgb);
    diff2 = dot(vec4(coefLuma, -1.0), vec4(texture(uTexture, vUv + uTexelSize * vec2(-1, 1)).rgb, diff2));
    float edge = dot(vec2(diff1, diff2), vec2(diff1, diff2));
    vec3 result = clamp(pow(abs(edge), uEdgeSlope) * -uPower + color, 0.0, 1.0);
    fragColor = vec4(result, 1.0);
}
)";

// GLSL/GaussianBlur.fs: blur away from the middle of the screen.
const char* blur_source = R"(
uniform float uFocusRadius;
uniform float uFocusFalloff;
vec3 load_and_reduce(vec2 uv, vec2 texelSize, float intensity) {
    vec2 offset = texelSize * (intensity * 0.5);
    vec3 c0 = texture(uTexture, uv + vec2(-offset.x, -offset.y)).rgb;
    vec3 c1 = texture(uTexture, uv + vec2(offset.x, -offset.y)).rgb;
    vec3 c2 = texture(uTexture, uv + vec2(-offset.x, offset.y)).rgb;
    vec3 c3 = texture(uTexture, uv + vec2(offset.x, offset.y)).rgb;
    return (c0 + c1 + c2 + c3) * 0.25;
}
void main() {
    float dist = distance(vUv, vec2(0.5));
    vec3 original = texture(uTexture, vUv).rgb;
    float effectMask = smoothstep(uFocusRadius, uFocusRadius + uFocusFalloff, dist);
    if (effectMask <= 0.01) {
        fragColor = vec4(original, 1.0);
        return;
    }
    vec3 blurred = load_and_reduce(vUv, uTexelSize, effectMask);
    fragColor = vec4(mix(original, blurred, effectMask), 1.0);
}
)";

// In front of both bloom filters. A pixel of the scene that is no number (a
// shader's normalize(vec3(0)) or pow of a negative) would otherwise spread at
// each smaller level and come back as a black square of hundreds of pixels
// (seen at Prontera's fountain, 2026-12-27). It counts as unlit instead.
#define RO_BLOOM_NUMBERS R"(
vec3 number(vec3 c) { return any(isnan(c)) || any(isinf(c)) ? vec3(0.0) : c; }
)"

// GLSL/Bloom.fs: bright parts, at a quarter of the size.
const char* bloom_pre_source = RO_BLOOM_NUMBERS R"(
uniform float uBloomThreshold;
uniform float uBloomSoftKnee;
float luminance(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }
float threshold(float l, float threshold, float knee) {
    float soft = l - threshold + knee;
    soft = clamp(soft, 0.0, 2.0 * knee);
    return max(soft * soft / (4.0 * knee + 1e-6), l - threshold) / max(l, 1e-6);
}
void main() {
    vec2 offset = uTexelSize * 0.5;
    vec3 color = (number(texture(uTexture, vUv + vec2(-offset.x, -offset.y)).rgb) +
                  number(texture(uTexture, vUv + vec2(offset.x, -offset.y)).rgb) +
                  number(texture(uTexture, vUv + vec2(-offset.x, offset.y)).rgb) +
                  number(texture(uTexture, vUv + vec2(offset.x, offset.y)).rgb)) * 0.25;
    float l = luminance(color);
    fragColor = vec4(color * threshold(l, uBloomThreshold, uBloomThreshold * uBloomSoftKnee), 1.0);
}
)";

// GLSL/BloomUpsampling.fs
const char* bloom_mix_source = R"(
uniform sampler2D uBloomTexture;
uniform float uBloomIntensity;
void main() {
    vec3 original = texture(uTexture, vUv).rgb;
    vec3 bloom = texture(uBloomTexture, vUv).rgb;
    fragColor = vec4(original + bloom * uBloomIntensity, 1.0);
}
)";

// hd2d (doc 27 §2.3): bloom over five levels. The downsample is the
// 13-tap filter of Jimenez, "Next Generation Post Processing in Call of
// Duty: Advanced Warfare" (SIGGRAPH 2014): five overlapping 2x2 boxes,
// the middle one weighted 0.5 and the four corners 0.125. On the first level
// each box is weighted 1 / (1 + luma) (Karis average, the same talk) so one
// very bright pixel does not flicker as the camera turns, then the bright
// part is kept with Bloom.js's soft knee (knee 0.45) over bloom_mip_threshold.
const char* bloom_down_source = RO_BLOOM_NUMBERS R"(
uniform float uKaris;
uniform float uThreshold;
uniform float uKnee;
float luma(vec3 c) { return dot(c, vec3(0.2126, 0.7152, 0.0722)); }
vec3 tap(float x, float y) { return number(texture(uTexture, vUv + uTexelSize * vec2(x, y)).rgb); }
float weight(vec3 c) { return uKaris > 0.5 ? 1.0 / (1.0 + luma(c)) : 1.0; }
void main() {
    vec3 a = tap(-2.0, 2.0), b = tap(0.0, 2.0), c = tap(2.0, 2.0);
    vec3 d = tap(-2.0, 0.0), e = tap(0.0, 0.0), f = tap(2.0, 0.0);
    vec3 g = tap(-2.0, -2.0), h = tap(0.0, -2.0), i = tap(2.0, -2.0);
    vec3 j = tap(-1.0, 1.0), k = tap(1.0, 1.0), l = tap(-1.0, -1.0), m = tap(1.0, -1.0);
    vec3 boxes[5] = vec3[5]((j + k + l + m) * 0.25, (a + b + d + e) * 0.25, (b + c + e + f) * 0.25,
                            (d + e + g + h) * 0.25, (e + f + h + i) * 0.25);
    float shares[5] = float[5](0.5, 0.125, 0.125, 0.125, 0.125);
    vec3 sum = vec3(0.0);
    float total = 0.0;
    for (int n = 0; n < 5; ++n) {
        float w = shares[n] * weight(boxes[n]);
        sum += boxes[n] * w;
        total += w;
    }
    vec3 color = sum / max(total, 1e-6);
    if (uThreshold > 0.0) {
        float l = luma(color);
        float knee = uThreshold * uKnee;
        float soft = clamp(l - uThreshold + knee, 0.0, 2.0 * knee);
        color *= max(soft * soft / (4.0 * knee + 1e-6), l - uThreshold) / max(l, 1e-6);
    }
    fragColor = vec4(color, 1.0);
}
)";

// hd2d: 3x3 tent upsample (weights 1 2 1 / 2 4 2 / 1 2 1 over 16, the same
// talk), added onto the next larger level with blending, times uScatter.
const char* bloom_up_source = R"(
uniform float uScatter;
vec3 tap(float x, float y) { return texture(uTexture, vUv + uTexelSize * vec2(x, y)).rgb; }
void main() {
    vec3 sum = tap(0.0, 0.0) * 4.0;
    sum += (tap(-1.0, 0.0) + tap(1.0, 0.0) + tap(0.0, -1.0) + tap(0.0, 1.0)) * 2.0;
    sum += tap(-1.0, -1.0) + tap(1.0, -1.0) + tap(-1.0, 1.0) + tap(1.0, 1.0);
    fragColor = vec4(sum / 16.0 * uScatter, 1.0);
}
)";

// hd2d (doc 27 §2.4): tone mapping, warm/cool grading and vignette in one
// pass. Tone mapping: a full filmic curve would darken the whole 8-bit
// look; a shoulder from 0.95 on the largest channel (hue kept) instead
// brings what goes over 1 back smoothly (1.0 becomes 0.975, 2.0 about
// 0.995). Grading tints are doc 27's. The shoulder start and the
// vignette's radii (0.45 inside, 1.0 outside) were tuned on prontera,
// payon, geffen, pay_dun00, niflheim and prt_church (311-hd2d.md §4.9; phase
// one had 0.9 and 0.35 / 0.95, 推論 values).
const char* grade_source = R"(
uniform float uToneMap;
uniform float uGrade;
uniform float uWarmCool;
uniform float uVignette;
uniform float uVignetteStrength;
uniform float uAspect;
uniform sampler2D uBloomTexture;
uniform float uBloomOn;
uniform float uBloomIntensity;
void main() {
    vec3 c = max(texture(uTexture, vUv).rgb, vec3(0.0));
    // hd2d phase 2: the bloom added here when the grade follows it (one
    // full-screen pass and one buffer write fewer, BloomUpsampling.fs).
    if (uBloomOn > 0.5) c += texture(uBloomTexture, vUv).rgb * uBloomIntensity;
    if (uToneMap > 0.5) {
        const float k = 0.95;
        float m = max(c.r, max(c.g, c.b));
        if (m > k) {
            float t = (m - k) / (1.0 - k);
            c *= (k + (1.0 - k) * t / (1.0 + t)) / m;
        }
    }
    if (uGrade > 0.5) {
        float l = dot(c, vec3(0.2126, 0.7152, 0.0722));
        vec3 tint = mix(vec3(0.93, 0.96, 1.04), vec3(1.03, 1.00, 0.95), smoothstep(0.15, 0.75, l));
        c *= mix(vec3(1.0), tint, uWarmCool);
    }
    if (uVignette > 0.5) {
        vec2 centered = (vUv - vec2(0.5)) * vec2(uAspect * 0.75, 1.0);
        c *= 1.0 - uVignetteStrength * smoothstep(0.45, 1.0, length(centered));
    }
    fragColor = vec4(clamp(c, 0.0, 1.0), 1.0);
}
)";

// hd2d phase 2: depth of field (doc 27 §2.2), the formulas of
// dof_math.hpp (linear_depth, tilt_mask, coc, vogel, tap_weight) in GLSL.
// Values over 1 pass through (the HDR scene).
const char* dof_source = R"(
uniform sampler2D uDepth;
uniform float uNear, uFar, uFocus, uFocusY, uClear, uRange, uTilt, uMaxRadius;
float linearDepth(float d) {
    float z = 2.0 * d - 1.0;
    return 2.0 * uNear * uFar / (uFar + uNear - z * (uFar - uNear));
}
float coc(float z, float y) {
    float byDepth = clamp((abs(z - uFocus) - uClear) / max(uRange, 1.0), 0.0, 1.0);
    float tilt = smoothstep(0.15, 0.5, abs(y - uFocusY)) * uTilt;
    return clamp(max(byDepth, tilt), 0.0, 1.0);
}
void main() {
    vec3 color = texture(uTexture, vUv).rgb;
    float z0 = linearDepth(texture(uDepth, vUv).r);
    float r0 = coc(z0, vUv.y) * uMaxRadius;
    if (r0 < 0.5) {
        fragColor = vec4(color, 1.0);
        return;
    }
    vec3 sum = color;
    float total = 1.0;
    for (int i = 0; i < 16; ++i) {
        float r = sqrt((float(i) + 0.5) / 16.0), a = float(i) * 2.39996323;
        vec2 offset = vec2(cos(a), sin(a)) * r * r0;
        vec2 uv = vUv + offset * uTexelSize;
        float z = linearDepth(texture(uDepth, uv).r);
        float w = z >= z0 ? 1.0 : clamp(coc(z, uv.y) * uMaxRadius - length(offset) + 1.0, 0.0, 1.0);
        sum += texture(uTexture, uv).rgb * w;
        total += w;
    }
    fragColor = vec4(sum / total, 1.0);
}
)";

GLuint compile(GLenum type, const std::string& source) {
    const GLuint shader = glCreateShader(type);
    const char* text = source.c_str();
    glShaderSource(shader, 1, &text, nullptr);
    glCompileShader(shader);
    GLint ok = 0;
    glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[1024];
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        std::cerr << "post process shader: " << log << '\n';
        glDeleteShader(shader);
        return 0;
    }
    return shader;
}

GLuint program(const char* body) {
    const auto vs = compile(GL_VERTEX_SHADER, vertex_source);
    const auto fs = compile(GL_FRAGMENT_SHADER, std::string(head) + body);
    if (!vs || !fs) {
        // review full R3: free the one that did compile.
        if (vs) glDeleteShader(vs);
        if (fs) glDeleteShader(fs);
        return 0;
    }
    const GLuint p = glCreateProgram();
    glAttachShader(p, vs);
    glAttachShader(p, fs);
    glLinkProgram(p);
    glDeleteShader(vs);
    glDeleteShader(fs);
    GLint ok = 0;
    glGetProgramiv(p, GL_LINK_STATUS, &ok);
    if (!ok) {
        char log[1024];
        glGetProgramInfoLog(p, sizeof log, nullptr, log);
        std::cerr << "post process shader link: " << log << '\n';
        glDeleteProgram(p);
        return 0;
    }
    return p;
}

// hd2d (doc 27 §2.3): each smaller level added at 0.75 of the one above.
constexpr float bloom_scatter = 0.75f;
// 推論: the five levels spread the same light over a far larger area, so
// it is lifted a little. Measured on prontera at the default intensity
// (docs/3-features/31-render/311-hd2d.md §4): Bloom.js's level adds
// 7.1 grey levels a pixel on average, five levels at gain 2.5 added 14.6
// (a haze over the bright paving), at 1.5 about 9.9.
constexpr float bloom_mip_gain = 1.5f;
// hd2d phase 2: the five levels start at 0.95 instead of Bloom.js's 0.88:
// at 0.88 prontera's light paving (0.85 to 0.95) glowed as a whole and the
// dark gaps between the stones filled with haze (311-hd2d.md §4.9). The old
// one-level Bloom keeps 0.88.
constexpr float bloom_mip_threshold = 0.95f;

void set1f(GLuint p, const char* name, float v) { glUniform1f(glGetUniformLocation(p, name), v); }
void set2f(GLuint p, const char* name, float x, float y) { uniform2f(glGetUniformLocation(p, name), x, y); }

} // namespace

PostProcess::~PostProcess() {
    // review full R3: also after an init() that failed part way (the
    // programs it made); release() only runs entry points for objects that
    // exist, so the framebuffer pointers are loaded whenever it calls them.
    release_buffers();
    for (const auto p :
         {copy_, vibrance_, cas_, fxaa_, cartoon_, blur_, bloom_pre_, bloom_mix_, bloom_down_, bloom_up_, grade_, dof_}) {
        if (p) glDeleteProgram(p);
    }
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
}

void PostProcess::release_depth() {
    if (depth_fbo_) delete_framebuffers(1, &depth_fbo_);
    if (depth_texture_) glDeleteTextures(1, &depth_texture_);
    depth_fbo_ = depth_texture_ = 0;
    depth_w_ = depth_h_ = 0;
    depth_broken_ = false;
}

void PostProcess::release_buffers() {
    for (auto& t : ping_) release(t);
    release(bloom_);
    for (auto& t : mips_) release(t);
    release(scene_ms_);
    release_depth();
}

bool PostProcess::init() {
    if (ready_ || failed_) return ready_;
    failed_ = true;
    if (!load(gen_framebuffers, "glGenFramebuffers") || !load(bind_framebuffer, "glBindFramebuffer") ||
        !load(delete_framebuffers, "glDeleteFramebuffers") || !load(framebuffer_texture, "glFramebufferTexture2D") ||
        !load(check_framebuffer, "glCheckFramebufferStatus") || !load(gen_renderbuffers, "glGenRenderbuffers") ||
        !load(bind_renderbuffer, "glBindRenderbuffer") || !load(delete_renderbuffers, "glDeleteRenderbuffers") ||
        !load(renderbuffer_storage, "glRenderbufferStorage") ||
        !load(framebuffer_renderbuffer, "glFramebufferRenderbuffer") || !load(uniform2f, "glUniform2f") ||
        !load(renderbuffer_storage_multisample, "glRenderbufferStorageMultisample") ||
        !load(blit_framebuffer, "glBlitFramebuffer")) {
        std::cerr << "post process: framebuffer entry points missing\n";
        return false;
    }
    copy_ = program(copy_source);
    vibrance_ = program(vibrance_source);
    cas_ = program(cas_source);
    fxaa_ = program(fxaa_source);
    cartoon_ = program(cartoon_source);
    blur_ = program(blur_source);
    bloom_pre_ = program(bloom_pre_source);
    bloom_mix_ = program(bloom_mix_source);
    bloom_down_ = program(bloom_down_source);
    bloom_up_ = program(bloom_up_source);
    grade_ = program(grade_source);
    dof_ = program(dof_source);
    if (!copy_ || !vibrance_ || !cas_ || !fxaa_ || !cartoon_ || !blur_ || !bloom_pre_ || !bloom_mix_ || !bloom_down_ ||
        !bloom_up_ || !grade_ || !dof_) {
        return false;
    }
    // hd2d: the window's samples (begin() runs init() with the window bound;
    // client_run.cpp asks for 4, or none with --no-msaa or when refused).
    glGetIntegerv(GL_SAMPLES, &window_samples_);
    const float quad[]{-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1};
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glBufferData(GL_ARRAY_BUFFER, sizeof quad, quad, GL_STATIC_DRAW);
    glEnableVertexAttribArray(0);
    glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 0, nullptr);
    glBindVertexArray(0);
    failed_ = false;
    ready_ = true;
    return true;
}

void PostProcess::release(Target& t) {
    if (t.fbo) delete_framebuffers(1, &t.fbo);
    if (t.texture) glDeleteTextures(1, &t.texture);
    if (t.depth) delete_renderbuffers(1, &t.depth);
    t = {};
}

void PostProcess::release(Multisampled& m) {
    if (m.fbo) delete_framebuffers(1, &m.fbo);
    if (m.color) delete_renderbuffers(1, &m.color);
    if (m.depth) delete_renderbuffers(1, &m.depth);
    m = {};
}

bool PostProcess::resize(Multisampled& m, int w, int h, int samples, GLenum format) {
    if (m.w == w && m.h == h && m.samples == samples && m.format == format && (m.fbo || m.broken)) return m.fbo != 0;
    release(m);
    m.w = w, m.h = h, m.samples = samples, m.format = format;
    gen_framebuffers(1, &m.fbo);
    bind_framebuffer(GL_FRAMEBUFFER, m.fbo);
    gen_renderbuffers(1, &m.color);
    bind_renderbuffer(GL_RENDERBUFFER, m.color);
    renderbuffer_storage_multisample(GL_RENDERBUFFER, samples, format, w, h);
    framebuffer_renderbuffer(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_RENDERBUFFER, m.color);
    gen_renderbuffers(1, &m.depth);
    bind_renderbuffer(GL_RENDERBUFFER, m.depth);
    renderbuffer_storage_multisample(GL_RENDERBUFFER, samples, GL_DEPTH24_STENCIL8, w, h);
    framebuffer_renderbuffer(GL_FRAMEBUFFER, GL_DEPTH_STENCIL_ATTACHMENT, GL_RENDERBUFFER, m.depth);
    const bool complete = check_framebuffer(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
    bind_renderbuffer(GL_RENDERBUFFER, 0);
    if (!complete) {
        std::cerr << "post process: multisampled framebuffer incomplete (" << w << "x" << h << ", " << samples
                  << " samples); the scene buffer is single-sampled\n";
        bind_framebuffer(GL_FRAMEBUFFER, output_);
        release(m);
        m.w = w, m.h = h, m.samples = samples, m.format = format;
        m.broken = true;
        return false;
    }
    return true;
}

bool PostProcess::resize(Target& t, int w, int h, bool with_depth, GLenum format) {
    // review full R3: a buffer that could not be made at this size is not
    // tried again until the size changes (no retry and log every frame),
    // and no longer turns the post process off for good.
    if (t.w == w && t.h == h && t.with_depth == with_depth && t.format == format && (t.fbo || t.broken)) {
        return t.fbo != 0;
    }
    release(t);
    t.w = w;
    t.h = h;
    t.with_depth = with_depth;
    t.format = format;
    // review full R5: put back the 2D texture binding and leave no
    // renderbuffer bound (begin() binds the framebuffer it needs).
    GLint texture_before = 0;
    glGetIntegerv(GL_TEXTURE_BINDING_2D, &texture_before);
    glGenTextures(1, &t.texture);
    glBindTexture(GL_TEXTURE_2D, t.texture);
    glTexImage2D(GL_TEXTURE_2D, 0, GLint(format), w, h, 0, format == GL_R11F_G11F_B10F ? GL_RGB : GL_RGBA,
                 format == GL_RGBA8 ? GL_UNSIGNED_BYTE : GL_FLOAT, nullptr);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    gen_framebuffers(1, &t.fbo);
    bind_framebuffer(GL_FRAMEBUFFER, t.fbo);
    framebuffer_texture(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, t.texture, 0);
    if (with_depth) {
        gen_renderbuffers(1, &t.depth);
        bind_renderbuffer(GL_RENDERBUFFER, t.depth);
        renderbuffer_storage(GL_RENDERBUFFER, GL_DEPTH24_STENCIL8, w, h);
        framebuffer_renderbuffer(GL_FRAMEBUFFER, GL_DEPTH_STENCIL_ATTACHMENT, GL_RENDERBUFFER, t.depth);
    }
    const bool complete = check_framebuffer(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
    if (with_depth) bind_renderbuffer(GL_RENDERBUFFER, 0);
    glBindTexture(GL_TEXTURE_2D, GLuint(texture_before));
    if (!complete) {
        std::cerr << "post process: framebuffer incomplete (" << w << "x" << h << ")\n";
        bind_framebuffer(GL_FRAMEBUFFER, output_);
        release(t);
        t.w = w;
        t.h = h;
        t.with_depth = with_depth;
        t.format = format;
        t.broken = true;
        return false;
    }
    return true;
}

// hd2d phase 2: the depth texture the depth of field reads, filled by a
// blit from the scene buffer's depth (same DEPTH24_STENCIL8 format).
bool PostProcess::resize_depth(int w, int h) {
    if (depth_w_ == w && depth_h_ == h && (depth_fbo_ || depth_broken_)) return depth_fbo_ != 0;
    release_depth();
    depth_w_ = w, depth_h_ = h;
    GLint texture_before = 0;
    glGetIntegerv(GL_TEXTURE_BINDING_2D, &texture_before);
    glGenTextures(1, &depth_texture_);
    glBindTexture(GL_TEXTURE_2D, depth_texture_);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_DEPTH24_STENCIL8, w, h, 0, GL_DEPTH_STENCIL, GL_UNSIGNED_INT_24_8, nullptr);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    gen_framebuffers(1, &depth_fbo_);
    bind_framebuffer(GL_FRAMEBUFFER, depth_fbo_);
    framebuffer_texture(GL_FRAMEBUFFER, GL_DEPTH_STENCIL_ATTACHMENT, GL_TEXTURE_2D, depth_texture_, 0);
    glDrawBuffer(GL_NONE);
    glReadBuffer(GL_NONE);
    const bool complete = check_framebuffer(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
    glBindTexture(GL_TEXTURE_2D, GLuint(texture_before));
    if (!complete) {
        std::cerr << "post process: depth texture framebuffer incomplete (" << w << "x" << h << "); no depth of field\n";
        delete_framebuffers(1, &depth_fbo_);
        glDeleteTextures(1, &depth_texture_);
        depth_fbo_ = depth_texture_ = 0;
        depth_broken_ = true;
        return false;
    }
    return true;
}

void PostProcess::begin(int width, int height, const GraphicsOptions& g) {
    g_ = g;
    screen_w_ = width;
    screen_h_ = height;
    const float scale = g.scene_scale();
    active_ = width > 0 && height > 0 && (g.any_post() || scale < 0.999f) && init();
    if (!active_) return release_buffers(); // some 550 MB at 3840 x 2160: not kept for an option that is off
    const int w = std::max(1, int(std::floor(float(width) * scale))), h = std::max(1, int(std::floor(float(height) * scale)));
    bool made = true;
    // hd2d: the scene into a multisampled buffer when the window has
    // samples; the first ping-pong texture then only takes the resolve.
    // hd2d phase 2: RGBA16F with an HD-2D picture option (the resolve needs
    // the same format on both sides).
    const GLenum scene_format = g.hdr_scene() ? GL_RGBA16F : GL_RGBA8;
    use_ms_ = window_samples_ > 1 && resize(scene_ms_, w, h, window_samples_, scene_format);
    made = resize(ping_[0], w, h, !use_ms_, scene_format) && made;
    // hd2d phase 2: bloom over 1 reaches the tone mapping inside the grade
    // pass now (fold_bloom in finish), so the second buffer stays 8-bit;
    // with depth of field first it holds the blurred scene, in the scene's
    // format.
    made = resize(ping_[1], w, h, false, g.dof ? scene_format : GL_RGBA8) && made;
    // A depth texture that cannot be made only drops the depth of field.
    dof_on_ = g.dof && resize_depth(w, h);
    // Bloom.js: a quarter of the size (an eighth in performance mode).
    const float bloom_scale = g.performance ? 0.125f : 0.25f;
    if (!use_ms_ && scene_ms_.fbo) release(scene_ms_);
    if (!g.dof) release_depth();
    if (!g.bloom || g.bloom_mips) release(bloom_);
    if (!g.bloom_mips) for (auto& t : mips_) release(t);
    if (g.bloom && !g.bloom_mips) {
        made = resize(bloom_, std::max(1, int(float(w) * bloom_scale)), std::max(1, int(float(h) * bloom_scale)), false) &&
               made;
    }
    if (g.bloom_mips) {
        // hd2d: 1/2 .. 1/32 of the scene (doc 27 §2.3), in floats so the sum
        // over the levels does not band. hd2d phase 2: R11G11B10F instead of
        // RGBA16F, half the bytes; bloom needs no alpha and no negatives
        // (311-hd2d.md §4.6).
        for (int i = 0; i < mip_count; ++i) {
            made = resize(mips_[std::size_t(i)], std::max(1, w >> (i + 1)), std::max(1, h >> (i + 1)), false,
                          GL_R11F_G11F_B10F) &&
                   made;
        }
    }
    if (!made) {
        active_ = false;
        bind_framebuffer(GL_FRAMEBUFFER, output_);
        return;
    }
    bind_framebuffer(GL_FRAMEBUFFER, use_ms_ ? scene_ms_.fbo : ping_[0].fbo);
    glViewport(0, 0, w, h);
}

void PostProcess::pass(GLuint p, GLuint input, const Target* output, int out_w, int out_h) {
    bind_framebuffer(GL_FRAMEBUFFER, output ? output->fbo : output_);
    glViewport(0, 0, out_w, out_h);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, input);
    glUniform1i(glGetUniformLocation(p, "uTexture"), 0);
    glBindVertexArray(vao_);
    glDrawArrays(GL_TRIANGLES, 0, 6);
}

void PostProcess::bloom_mips(GLuint input, int levels) {
    // Down: the scene to 1/2 (Karis average and threshold), then each level
    // to the next.
    glUseProgram(bloom_down_);
    set1f(bloom_down_, "uKaris", 1.0f);
    set1f(bloom_down_, "uThreshold", bloom_mip_threshold);
    set1f(bloom_down_, "uKnee", 0.45f);
    set2f(bloom_down_, "uTexelSize", 1.0f / float(ping_[0].w), 1.0f / float(ping_[0].h));
    pass(bloom_down_, input, &mips_[0], mips_[0].w, mips_[0].h);
    set1f(bloom_down_, "uKaris", 0.0f);
    set1f(bloom_down_, "uThreshold", 0.0f);
    for (int i = 1; i < levels; ++i) {
        const auto& from = mips_[std::size_t(i - 1)];
        set2f(bloom_down_, "uTexelSize", 1.0f / float(from.w), 1.0f / float(from.h));
        pass(bloom_down_, from.texture, &mips_[std::size_t(i)], mips_[std::size_t(i)].w, mips_[std::size_t(i)].h);
    }
    // Up: each level tent-filtered and added onto the next larger one.
    glUseProgram(bloom_up_);
    set1f(bloom_up_, "uScatter", bloom_scatter);
    glEnable(GL_BLEND);
    glBlendFunc(GL_ONE, GL_ONE);
    for (int i = levels - 2; i >= 0; --i) {
        const auto& from = mips_[std::size_t(i + 1)];
        set2f(bloom_up_, "uTexelSize", 1.0f / float(from.w), 1.0f / float(from.h));
        pass(bloom_up_, from.texture, &mips_[std::size_t(i)], mips_[std::size_t(i)].w, mips_[std::size_t(i)].h);
    }
    glDisable(GL_BLEND);
}

void PostProcess::finish() {
    last_active_ = active_;
    if (!active_) return;
    active_ = false;
    // Kept as main.cpp's later 2D drawing expects them.
    const GLboolean blend = glIsEnabled(GL_BLEND), depth = glIsEnabled(GL_DEPTH_TEST), cull = glIsEnabled(GL_CULL_FACE);
    GLint vao = 0, program_in_use = 0, texture = 0, active_texture = 0, buffer = 0;
    glGetIntegerv(GL_VERTEX_ARRAY_BINDING, &vao);
    glGetIntegerv(GL_CURRENT_PROGRAM, &program_in_use);
    glGetIntegerv(GL_ACTIVE_TEXTURE, &active_texture);
    glGetIntegerv(GL_ARRAY_BUFFER_BINDING, &buffer);
    gl::glActiveTexture(GL_TEXTURE0);
    glGetIntegerv(GL_TEXTURE_BINDING_2D, &texture);
    GLint blend_src = 0, blend_dst = 0, blend_src_alpha = 0, blend_dst_alpha = 0;
    glGetIntegerv(GL_BLEND_SRC_RGB, &blend_src);
    glGetIntegerv(GL_BLEND_DST_RGB, &blend_dst);
    glGetIntegerv(GL_BLEND_SRC_ALPHA, &blend_src_alpha);
    glGetIntegerv(GL_BLEND_DST_ALPHA, &blend_dst_alpha);
    glDisable(GL_BLEND);
    glDisable(GL_DEPTH_TEST);
    glDisable(GL_CULL_FACE);
    if (use_ms_) {
        // hd2d: resolve the multisampled scene into the first texture.
        bind_framebuffer(GL_READ_FRAMEBUFFER, scene_ms_.fbo);
        bind_framebuffer(GL_DRAW_FRAMEBUFFER, ping_[0].fbo);
        blit_framebuffer(0, 0, scene_ms_.w, scene_ms_.h, 0, 0, ping_[0].w, ping_[0].h, GL_COLOR_BUFFER_BIT, GL_NEAREST);
    }
    if (dof_on_) {
        // hd2d phase 2: the scene's depth into the depth texture (from a
        // multisampled buffer the blit keeps one sample a pixel).
        bind_framebuffer(GL_READ_FRAMEBUFFER, use_ms_ ? scene_ms_.fbo : ping_[0].fbo);
        bind_framebuffer(GL_DRAW_FRAMEBUFFER, depth_fbo_);
        blit_framebuffer(0, 0, depth_w_, depth_h_, 0, 0, depth_w_, depth_h_, GL_DEPTH_BUFFER_BIT, GL_NEAREST);
    }

    const auto& g = g_;
    const int w = ping_[0].w, h = ping_[0].h;
    const float tx = 1.0f / float(w), ty = 1.0f / float(h);
    // The chain: Bloom, GaussianBlur, FXAA, CAS, Cartoon, Vibrance
    // (registerPostProcessModules), then a copy to the screen when the
    // scene is smaller than the window or nothing else ran.
    struct Step {
        GLuint program;
        int kind;
    };
    std::vector<Step> steps;
    // hd2d phase 2: depth of field first, on the scene as drawn (doc 27
    // §2.4 puts the grade after bloom and DoF).
    if (dof_on_) steps.push_back({dof_, 8});
    // hd2d phase 2: with the grade on, bloom is added in the grade pass.
    const bool fold_bloom = g.any_bloom() && g.any_grade();
    if (g.any_bloom() && !fold_bloom) steps.push_back({bloom_mix_, 0});
    // hd2d: the grade right after bloom (doc 27 §2.4: after bloom, before
    // FXAA and CAS), while ping_[1] still holds values over 1.
    if (g.any_grade()) steps.push_back({grade_, 7});
    if (g.blur) steps.push_back({blur_, 1});
    if (g.fxaa) steps.push_back({fxaa_, 2});
    if (g.cas) steps.push_back({cas_, 3});
    if (g.cartoon) steps.push_back({cartoon_, 4});
    if (g.vibrance) steps.push_back({vibrance_, 5});
    const bool scaled = w != screen_w_ || h != screen_h_;
    if (steps.empty() || scaled) steps.push_back({copy_, 6});
    int read = 0;
    for (std::size_t i = 0; i < steps.size(); ++i) {
        const auto [p, kind] = steps[i];
        const bool last = i + 1 == steps.size();
        const bool with_bloom = kind == 0 || (kind == 7 && fold_bloom);
        if (with_bloom && g.bloom_mips) bloom_mips(ping_[read].texture, mip_count);
        else if (with_bloom) {
            // Bloom.js render: prefilter (threshold 0.88, knee 0.45) into the small buffer.
            glUseProgram(bloom_pre_);
            set1f(bloom_pre_, "uBloomThreshold", 0.88f);
            set1f(bloom_pre_, "uBloomSoftKnee", 0.45f);
            set2f(bloom_pre_, "uTexelSize", tx, ty);
            pass(bloom_pre_, ping_[read].texture, &bloom_, bloom_.w, bloom_.h);
        }
        glUseProgram(p);
        set2f(p, "uTexelSize", tx, ty);
        if (with_bloom) {
            // hd2d: the five levels summed with 1, s, s^2 ... are brought
            // back to one level's weight.
            float levels = 0, share = 1;
            for (int m = 0; m < mip_count; ++m) levels += share, share *= bloom_scatter;
            set1f(p, "uBloomIntensity", g.bloom_mips ? g.bloom_intensity * bloom_mip_gain / levels : g.bloom_intensity);
            gl::glActiveTexture(GL_TEXTURE1);
            glBindTexture(GL_TEXTURE_2D, g.bloom_mips ? mips_[0].texture : bloom_.texture);
            glUniform1i(glGetUniformLocation(p, "uBloomTexture"), 1);
        }
        switch (kind) {
        case 0: break;
        case 8: {
            const auto d = dof::params(g.dof_strength, g.dof_aperture, g.dof_tilt, h);
            set1f(p, "uNear", dof::near_plane);
            set1f(p, "uFar", dof::far_plane);
            set1f(p, "uFocus", dof_focus_);
            set1f(p, "uFocusY", dof_focus_y_);
            set1f(p, "uClear", d.clear);
            set1f(p, "uRange", d.range);
            set1f(p, "uTilt", d.tilt);
            set1f(p, "uMaxRadius", d.max_radius);
            gl::glActiveTexture(GL_TEXTURE2);
            glBindTexture(GL_TEXTURE_2D, depth_texture_);
            glUniform1i(glGetUniformLocation(p, "uDepth"), 2);
            break;
        }
        case 7:
            set1f(p, "uBloomOn", fold_bloom ? 1.0f : 0.0f);
            set1f(p, "uToneMap", g.tone_map ? 1.0f : 0.0f);
            set1f(p, "uGrade", g.grading ? 1.0f : 0.0f);
            set1f(p, "uWarmCool", g.warm_cool);
            set1f(p, "uVignette", g.vignette ? 1.0f : 0.0f);
            set1f(p, "uVignetteStrength", g.vignette_strength);
            set1f(p, "uAspect", float(screen_w_) / float(std::max(screen_h_, 1)));
            break;
        case 1: // GaussianBlur.js: focus radius blurArea / 100, falloff 0.5, texel * blurIntensity
            set1f(p, "uFocusRadius", g.blur_area / 100.0f);
            set1f(p, "uFocusFalloff", 0.5f);
            set2f(p, "uTexelSize", tx * g.blur_intensity, ty * g.blur_intensity);
            break;
        case 2:
            set1f(p, "uSubpix", g.fxaa_subpix);
            set1f(p, "uEdgeThreshold", g.fxaa_edge);
            set1f(p, "uEdgeThresholdMin", 0.0f);
            break;
        case 3:
            set1f(p, "uContrast", g.cas_contrast);
            set1f(p, "uSharpening", g.cas_sharpening);
            break;
        case 4:
            set1f(p, "uPower", g.cartoon_power);
            set1f(p, "uEdgeSlope", g.cartoon_edge);
            break;
        case 5:
            set1f(p, "uVibrance", g.vibrance_amount);
            glUniform3f(glGetUniformLocation(p, "uVibranceRGBBalance"), 1.0f, 1.0f, 1.0f);
            break;
        default: break;
        }
        // The last pass writes the screen only when it is the copy or the
        // scene is full size; a scaled chain ends with the copy.
        if (last) pass(p, ping_[read].texture, nullptr, screen_w_, screen_h_);
        else {
            pass(p, ping_[read].texture, &ping_[1 - read], w, h);
            read = 1 - read;
        }
    }

    bind_framebuffer(GL_FRAMEBUFFER, output_);
    glViewport(0, 0, screen_w_, screen_h_);
    if (dof_on_) {
        gl::glActiveTexture(GL_TEXTURE2);
        glBindTexture(GL_TEXTURE_2D, 0);
    }
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, GLuint(texture));
    gl::glActiveTexture(GLenum(active_texture));
    glBindVertexArray(GLuint(vao));
    glBindBuffer(GL_ARRAY_BUFFER, GLuint(buffer));
    glUseProgram(GLuint(program_in_use));
    gl::glBlendFuncSeparate(GLenum(blend_src), GLenum(blend_dst), GLenum(blend_src_alpha), GLenum(blend_dst_alpha));
    if (blend) glEnable(GL_BLEND);
    if (depth) glEnable(GL_DEPTH_TEST);
    if (cull) glEnable(GL_CULL_FACE);
    glClear(GL_DEPTH_BUFFER_BIT); // the screen's depth was not drawn; later passes start clean
}
