#include "render/supersample.hpp"

#include "render/gl.hpp"

#include <SDL3/SDL_video.h>

#include <algorithm>
#include <iostream>
#include <sstream>

using namespace gl;

#ifndef GL_TIME_ELAPSED
#define GL_TIME_ELAPSED 0x88BF
#endif

namespace {

// Framebuffer entry points gl.hpp does not load, loaded here as
// post_process.cpp does, so the shared loader stays as it is.
PFNGLGENFRAMEBUFFERSPROC gen_framebuffers = nullptr;
PFNGLBINDFRAMEBUFFERPROC bind_framebuffer = nullptr;
PFNGLDELETEFRAMEBUFFERSPROC delete_framebuffers = nullptr;
PFNGLFRAMEBUFFERTEXTURE2DPROC framebuffer_texture = nullptr;
PFNGLCHECKFRAMEBUFFERSTATUSPROC check_framebuffer = nullptr;
PFNGLGENRENDERBUFFERSPROC gen_renderbuffers = nullptr;
PFNGLBINDRENDERBUFFERPROC bind_renderbuffer = nullptr;
PFNGLDELETERENDERBUFFERSPROC delete_renderbuffers = nullptr;
PFNGLRENDERBUFFERSTORAGEPROC renderbuffer_storage = nullptr;
PFNGLRENDERBUFFERSTORAGEMULTISAMPLEPROC renderbuffer_storage_multisample = nullptr;
PFNGLFRAMEBUFFERRENDERBUFFERPROC framebuffer_renderbuffer = nullptr;
PFNGLBLITFRAMEBUFFERPROC blit_framebuffer = nullptr;
PFNGLUNIFORM2FPROC uniform2f = nullptr;

template <typename T>
bool load(T& out, const char* name) {
    out = reinterpret_cast<T>(SDL_GL_GetProcAddress(name));
    return out != nullptr;
}

const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec2 aPosition;
out vec2 vUv;
void main() {
    vUv = aPosition * 0.5 + 0.5;
    gl_Position = vec4(aPosition, 0.0, 1.0);
}
)";

// Filter::box2_linear: the window pixel's centre is the corner shared by
// its 2x2 block in the big picture, where one linear fetch is their mean.
const char* box2_source = R"(#version 330 core
uniform sampler2D uTexture;
in vec2 vUv;
out vec4 fragColor;
void main() { fragColor = vec4(texture(uTexture, vUv).rgb, 1.0); }
)";

// Filter::area: the texels under the window pixel's footprint
// [i * ratio, (i + 1) * ratio), each weighted by the part of it covered
// (supersample_plan.hpp area_taps). Up to 5 texels per axis (ratio <= 4).
const char* area_source = R"(#version 330 core
uniform sampler2D uTexture;
uniform vec2 uRatio;
uniform vec2 uOrigin;
out vec4 fragColor;
void main() {
    ivec2 size = textureSize(uTexture, 0);
    vec2 i = floor(gl_FragCoord.xy - uOrigin);
    vec2 a = i * uRatio, b = (i + 1.0) * uRatio;
    ivec2 lo = ivec2(floor(a));
    vec3 sum = vec3(0.0);
    float total = 0.0;
    for (int y = 0; y < 5; ++y) {
        float ty = float(lo.y + y);
        if (ty >= b.y) break;
        float wy = min(b.y, ty + 1.0) - max(a.y, ty);
        for (int x = 0; x < 5; ++x) {
            float tx = float(lo.x + x);
            if (tx >= b.x) break;
            float w = (min(b.x, tx + 1.0) - max(a.x, tx)) * wy;
            ivec2 at = clamp(ivec2(lo.x + x, lo.y + y), ivec2(0), size - 1);
            sum += texelFetch(uTexture, at, 0).rgb * w;
            total += w;
        }
    }
    fragColor = vec4(sum / max(total, 1e-6), 1.0);
}
)";

GLuint compile(GLenum type, const char* source) {
    const GLuint s = glCreateShader(type);
    glShaderSource(s, 1, &source, nullptr);
    glCompileShader(s);
    GLint ok = 0;
    glGetShaderiv(s, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[1024];
        glGetShaderInfoLog(s, sizeof log, nullptr, log);
        std::cerr << "supersample shader: " << log << '\n';
        glDeleteShader(s);
        return 0;
    }
    return s;
}

GLuint program(const char* fragment) {
    const GLuint vs = compile(GL_VERTEX_SHADER, vertex_source), fs = compile(GL_FRAGMENT_SHADER, fragment);
    if (!vs || !fs) {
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
        std::cerr << "supersample shader link: " << log << '\n';
        glDeleteProgram(p);
        return 0;
    }
    return p;
}

} // namespace

Supersample::~Supersample() {
    release();
    for (const auto p : {box2_, area_}) {
        if (p) glDeleteProgram(p);
    }
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    for (auto& q : queries_) {
        if (q) glDeleteQueries(1, &q);
    }
}

bool Supersample::init() {
    if (ready_ || failed_) return ready_;
    failed_ = true;
    if (!load(gen_framebuffers, "glGenFramebuffers") || !load(bind_framebuffer, "glBindFramebuffer") ||
        !load(delete_framebuffers, "glDeleteFramebuffers") || !load(framebuffer_texture, "glFramebufferTexture2D") ||
        !load(check_framebuffer, "glCheckFramebufferStatus") || !load(gen_renderbuffers, "glGenRenderbuffers") ||
        !load(bind_renderbuffer, "glBindRenderbuffer") || !load(delete_renderbuffers, "glDeleteRenderbuffers") ||
        !load(renderbuffer_storage, "glRenderbufferStorage") ||
        !load(renderbuffer_storage_multisample, "glRenderbufferStorageMultisample") ||
        !load(framebuffer_renderbuffer, "glFramebufferRenderbuffer") || !load(blit_framebuffer, "glBlitFramebuffer") ||
        !load(uniform2f, "glUniform2f")) {
        std::cerr << "supersample: framebuffer entry points missing\n";
        return false;
    }
    box2_ = program(box2_source);
    area_ = program(area_source);
    if (!box2_ || !area_) return false;
    const float quad[]{-1, -1, 1, -1, -1, 1, -1, 1, 1, -1, 1, 1};
    GLint vao_before = 0, buffer_before = 0;
    glGetIntegerv(GL_VERTEX_ARRAY_BINDING, &vao_before);
    glGetIntegerv(GL_ARRAY_BUFFER_BINDING, &buffer_before);
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glBufferData(GL_ARRAY_BUFFER, sizeof quad, quad, GL_STATIC_DRAW);
    glEnableVertexAttribArray(0);
    glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 0, nullptr);
    glBindVertexArray(GLuint(vao_before));
    glBindBuffer(GL_ARRAY_BUFFER, GLuint(buffer_before));
    failed_ = false;
    ready_ = true;
    return true;
}

void Supersample::release() {
    if (!built_.made && !fbo_ && !ms_fbo_) return;
    if (fbo_) delete_framebuffers(1, &fbo_);
    if (texture_) glDeleteTextures(1, &texture_);
    if (depth_) delete_renderbuffers(1, &depth_);
    if (ms_fbo_) delete_framebuffers(1, &ms_fbo_);
    if (ms_color_) delete_renderbuffers(1, &ms_color_);
    if (ms_depth_) delete_renderbuffers(1, &ms_depth_);
    fbo_ = texture_ = depth_ = ms_fbo_ = ms_color_ = ms_depth_ = 0;
    built_ = {};
}

bool Supersample::build(const supersample::Plan& plan, int samples) {
    release();
    const int w = plan.width, h = plan.height;
    GLint texture_before = 0;
    glGetIntegerv(GL_TEXTURE_BINDING_2D, &texture_before);
    glGenTextures(1, &texture_);
    glBindTexture(GL_TEXTURE_2D, texture_);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, w, h, 0, GL_RGBA, GL_UNSIGNED_BYTE, nullptr);
    // LINEAR for box2_linear's single fetch; the area filter uses texelFetch.
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    glBindTexture(GL_TEXTURE_2D, GLuint(texture_before));
    gen_framebuffers(1, &fbo_);
    bind_framebuffer(GL_FRAMEBUFFER, fbo_);
    framebuffer_texture(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_TEXTURE_2D, texture_, 0);
    bool complete = true;
    if (samples == 0) {
        gen_renderbuffers(1, &depth_);
        bind_renderbuffer(GL_RENDERBUFFER, depth_);
        renderbuffer_storage(GL_RENDERBUFFER, GL_DEPTH24_STENCIL8, w, h);
        framebuffer_renderbuffer(GL_FRAMEBUFFER, GL_DEPTH_STENCIL_ATTACHMENT, GL_RENDERBUFFER, depth_);
        complete = check_framebuffer(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
    } else {
        complete = check_framebuffer(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
        gen_framebuffers(1, &ms_fbo_);
        bind_framebuffer(GL_FRAMEBUFFER, ms_fbo_);
        gen_renderbuffers(1, &ms_color_);
        bind_renderbuffer(GL_RENDERBUFFER, ms_color_);
        renderbuffer_storage_multisample(GL_RENDERBUFFER, samples, GL_RGBA8, w, h);
        framebuffer_renderbuffer(GL_FRAMEBUFFER, GL_COLOR_ATTACHMENT0, GL_RENDERBUFFER, ms_color_);
        gen_renderbuffers(1, &ms_depth_);
        bind_renderbuffer(GL_RENDERBUFFER, ms_depth_);
        renderbuffer_storage_multisample(GL_RENDERBUFFER, samples, GL_DEPTH24_STENCIL8, w, h);
        framebuffer_renderbuffer(GL_FRAMEBUFFER, GL_DEPTH_STENCIL_ATTACHMENT, GL_RENDERBUFFER, ms_depth_);
        complete = complete && check_framebuffer(GL_FRAMEBUFFER) == GL_FRAMEBUFFER_COMPLETE;
    }
    bind_renderbuffer(GL_RENDERBUFFER, 0);
    bind_framebuffer(GL_FRAMEBUFFER, GLuint(target_fbo_));
    built_ = {w, h, samples, true};
    if (!complete) {
        std::cerr << "supersample: framebuffer incomplete (" << w << "x" << h << ", msaa " << samples << ")\n";
        release();
        return false;
    }
    std::cerr << "supersample: " << describe() << '\n';
    return true;
}

std::string Supersample::describe() const {
    std::ostringstream out;
    if (!built_.made) return "off";
    out << built_.width << "x" << built_.height << " for " << target_viewport_[2] << "x" << target_viewport_[3]
        << (plan_.filter == supersample::Filter::box2_linear ? " box2_linear" : " area") << " msaa " << built_.samples;
    return out.str();
}

void Supersample::timer_begin() {
    if (!timing_ || timer_running_) return;
    if (!queries_[0]) glGenQueries(2, queries_);
    // Two queries in turn: the one started two frames ago is read now.
    GLuint& q = queries_[query_next_];
    if (query_pending_[query_next_]) {
        GLuint ns = 0;
        glGetQueryObjectuiv(q, GL_QUERY_RESULT, &ns);
        query_pending_[query_next_] = false;
        sum_ms_ += double(ns) / 1e6;
        if (++samples_n_ == 120) {
            gpu_ms_ = sum_ms_ / samples_n_;
            std::cerr << "supersample: gpu world " << gpu_ms_ << " ms (" << describe() << ")\n";
            sum_ms_ = 0;
            samples_n_ = 0;
        }
    }
    glBeginQuery(GL_TIME_ELAPSED, q);
    timer_running_ = true;
}

void Supersample::timer_end() {
    if (!timer_running_) return;
    glEndQuery(GL_TIME_ELAPSED);
    query_pending_[query_next_] = true;
    query_next_ = 1 - query_next_;
    timer_running_ = false;
}

void Supersample::begin(int percent, int samples) {
    timer_begin();
    // Scale 1 with nothing made: not one GL call, the old path untouched.
    if (percent <= supersample::off && !built_.made) return;
    glGetIntegerv(GL_DRAW_FRAMEBUFFER_BINDING, &target_fbo_);
    glGetIntegerv(GL_VIEWPORT, target_viewport_);
    GLint max_texture = 0, max_renderbuffer = 0, max_samples = 0;
    glGetIntegerv(GL_MAX_TEXTURE_SIZE, &max_texture);
    glGetIntegerv(GL_MAX_RENDERBUFFER_SIZE, &max_renderbuffer);
    glGetIntegerv(GL_MAX_SAMPLES, &max_samples);
    const int max_size = std::min(max_texture, max_renderbuffer);
    const auto want = supersample::plan(target_viewport_[2], target_viewport_[3], percent, max_size);
    // Auto (negative): as many samples as the target has, so the world gets
    // the same MSAA and alpha to coverage (map_renderer.cpp draw) as at scale
    // 1, only on more pixels. Without it a single-sample picture ignores
    // alpha to coverage and leaves, fences and thin gaps turn hard
    // (docs/development/ro-client-features/supersampling.md §3).
    if (samples < 0) {
        GLint target_samples = 0;
        glGetIntegerv(GL_SAMPLES, &target_samples);
        samples = target_samples;
    }
    samples = std::clamp(samples, 0, int(max_samples));
    if (supersample::needs_release(built_, want)) {
        release();
        bind_framebuffer(GL_FRAMEBUFFER, GLuint(target_fbo_));
        std::cerr << "supersample: off, buffers freed\n";
    }
    if (!want.active || !init()) return;
    plan_ = want;
    if (supersample::needs_rebuild(built_, want, samples)) {
        if (failed_w_ == want.width && failed_h_ == want.height && failed_samples_ == samples) return;
        if (!build(want, samples)) {
            failed_w_ = want.width, failed_h_ = want.height, failed_samples_ = samples;
            return;
        }
    }
    active_ = true;
    bind_framebuffer(GL_FRAMEBUFFER, built_.samples ? ms_fbo_ : fbo_);
    glViewport(0, 0, built_.width, built_.height);
}

void Supersample::finish() {
    if (!active_) {
        timer_end();
        return;
    }
    active_ = false;
    if (built_.samples) { // resolve the multisample scene into the texture
        bind_framebuffer(GL_READ_FRAMEBUFFER, ms_fbo_);
        bind_framebuffer(GL_DRAW_FRAMEBUFFER, fbo_);
        blit_framebuffer(0, 0, built_.width, built_.height, 0, 0, built_.width, built_.height, GL_COLOR_BUFFER_BIT,
                         GL_NEAREST);
    }
    bind_framebuffer(GL_FRAMEBUFFER, GLuint(target_fbo_));
    const GLint* vp = target_viewport_;
    glViewport(vp[0], vp[1], vp[2], vp[3]);

    // Kept for the 2D drawing after it, as PostProcess::finish does.
    const GLboolean blend = glIsEnabled(GL_BLEND), depth = glIsEnabled(GL_DEPTH_TEST), cull = glIsEnabled(GL_CULL_FACE);
    GLboolean depth_mask = GL_TRUE;
    glGetBooleanv(GL_DEPTH_WRITEMASK, &depth_mask);
    GLint vao = 0, program_in_use = 0, texture = 0, active_texture = 0, buffer = 0;
    glGetIntegerv(GL_VERTEX_ARRAY_BINDING, &vao);
    glGetIntegerv(GL_CURRENT_PROGRAM, &program_in_use);
    glGetIntegerv(GL_ACTIVE_TEXTURE, &active_texture);
    glGetIntegerv(GL_ARRAY_BUFFER_BINDING, &buffer);
    gl::glActiveTexture(GL_TEXTURE0);
    glGetIntegerv(GL_TEXTURE_BINDING_2D, &texture);
    glDisable(GL_BLEND);
    glDisable(GL_DEPTH_TEST);
    glDisable(GL_CULL_FACE);

    const bool box2 = plan_.filter == supersample::Filter::box2_linear;
    const GLuint p = box2 ? box2_ : area_;
    glUseProgram(p);
    glBindTexture(GL_TEXTURE_2D, texture_);
    glUniform1i(glGetUniformLocation(p, "uTexture"), 0);
    if (!box2) {
        uniform2f(glGetUniformLocation(p, "uRatio"), float(built_.width) / float(vp[2]),
                  float(built_.height) / float(vp[3]));
        uniform2f(glGetUniformLocation(p, "uOrigin"), float(vp[0]), float(vp[1]));
    }
    glBindVertexArray(vao_);
    glDrawArrays(GL_TRIANGLES, 0, 6);

    glBindTexture(GL_TEXTURE_2D, GLuint(texture));
    gl::glActiveTexture(GLenum(active_texture));
    glBindVertexArray(GLuint(vao));
    glBindBuffer(GL_ARRAY_BUFFER, GLuint(buffer));
    glUseProgram(GLuint(program_in_use));
    if (blend) glEnable(GL_BLEND);
    if (depth) glEnable(GL_DEPTH_TEST);
    if (cull) glEnable(GL_CULL_FACE);
    // The target's depth was not drawn this frame; later passes start clean.
    glDepthMask(GL_TRUE);
    glClear(GL_DEPTH_BUFFER_BIT);
    glDepthMask(depth_mask);
    timer_end();
}
