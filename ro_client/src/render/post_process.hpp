#pragma once

#include "render/graphics_option.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>

// roBrowserLegacy src/Renderer/Effects/PostProcess.js: the 3D scene is drawn
// into an off-screen buffer, then each active effect reads one buffer and
// writes the other (ping-pong), the last one to the screen. The effects and
// their order are MapRenderer.js registerPostProcessModules: Bloom,
// GaussianBlur, FXAA, CAS, Cartoon, Vibrance (shaders from
// Renderer/Effects/Shaders/GLSL/*.fs). The buffer is also how "Details"
// (Renderer.js resize: quality %) and performance mode (75 %) lower the
// scene's resolution; the last pass scales it to the window.
//
// Names, windows and screen effects are drawn after finish(), on the
// screen at full size (in roBrowserLegacy they are HTML or later passes).
//
// hd2d (docs/9-archive/91-plans/916-hd2d-camera-and-postprocess.md): with a
// multisampled window the scene is drawn into a multisampled buffer of the
// same sample count and resolved into the first ping-pong texture, so the
// alpha-to-coverage edges of leaves and fences (map_renderer.cpp) and the
// HD pack's mipmap cutoff (hd_pack::coverage_cutoff) stay what they are
// without post-processing. Added passes: five-level bloom and the grade
// pass (tone mapping, warm/cool grading, vignette).
//
// hd2d phase 2: with an HD-2D picture option on (GraphicsOptions::
// hdr_scene) the scene buffer is RGBA16F, so where additive effects pile
// up the light goes past 1 into bloom and the tone mapping; the map
// shaders still clamp each fragment as an 8-bit buffer would. Otherwise the
// buffer stays 8-bit, as before.
//
// hd2d phase 2: depth of field (dof_math.hpp) is the first pass. The
// scene's depth (the multisampled one's first sample, or the single-sampled
// buffer's) is copied into a depth texture; the colour keeps its resolved,
// antialiased edges. Water, effects and weather write no depth and take the
// blur of what lies behind them (311-hd2d.md §4.10).
class PostProcess {
public:
    PostProcess() = default;
    ~PostProcess();
    void release_buffers(); // The scene's and all passes'; the programs stay.
    PostProcess(const PostProcess&) = delete;
    PostProcess& operator=(const PostProcess&) = delete;

    // Binds the scene buffer when an effect is on or the scale is under 1,
    // and sets the viewport; otherwise draws straight to the screen.
    void begin(int width, int height, const GraphicsOptions& g);
    // Runs the effects into the screen and restores the viewport.
    void finish();
    // hd2d phase 2 (--post-bench): runs the last frame's passes again (the
    // scene buffer still holds it); nothing when that frame had none.
    void finish_again() {
        if (!last_active_) return;
        active_ = true;
        finish();
    }
    [[nodiscard]] bool active() const { return active_; }
    // hd2d phase 2: the depth of field's focus for the next finish(): its
    // eye distance and its height on screen (0 bottom .. 1 top).
    void set_dof_focus(float eye_depth, float screen_y) { dof_focus_ = eye_depth, dof_focus_y_ = screen_y; }
    [[nodiscard]] float dof_focus() const { return dof_focus_; }

private:
    struct Target {
        GLuint fbo = 0, texture = 0, depth = 0;
        int w = 0, h = 0;
        bool broken = false; // could not be made at w x h (review full R3)
        bool with_depth = false;
        GLenum format = GL_RGBA8; // GL_RGBA16F where values over 1 must last
    };
    // hd2d: the multisampled scene buffer (colour and depth renderbuffers).
    struct Multisampled {
        GLuint fbo = 0, color = 0, depth = 0;
        int w = 0, h = 0, samples = 0;
        bool broken = false;
        GLenum format = GL_RGBA8; // hd2d phase 2: GL_RGBA16F with hdr_scene()
    };
    bool init();
    // Whether the buffer is usable at w x h.
    bool resize(Target& t, int w, int h, bool with_depth, GLenum format = GL_RGBA8);
    bool resize(Multisampled& m, int w, int h, int samples, GLenum format);
    void release(Target& t);
    void release(Multisampled& m);
    void bloom_mips(GLuint input, int levels);
    bool resize_depth(int w, int h); // hd2d phase 2
    void pass(GLuint program, GLuint input, const Target* output, int out_w, int out_h);

    bool ready_ = false, failed_ = false, active_ = false, last_active_ = false;
    int screen_w_ = 0, screen_h_ = 0;
    GLuint output_ = 0; // the framebuffer the finished picture goes to: the window
    GraphicsOptions g_;
    std::array<Target, 2> ping_{};
    Target bloom_{};
    static constexpr int mip_count = 5; // doc 27 §2.3: 1/2 .. 1/32
    std::array<Target, mip_count> mips_{};
    Multisampled scene_ms_{};
    bool use_ms_ = false;  // this frame's scene went to scene_ms_
    bool dof_on_ = false;  // hd2d phase 2: this frame runs the depth of field
    int window_samples_ = 0; // GL_SAMPLES of the window, read once in init()
    GLuint vao_ = 0, vbo_ = 0;
    GLuint copy_ = 0, vibrance_ = 0, cas_ = 0, fxaa_ = 0, cartoon_ = 0, blur_ = 0, bloom_pre_ = 0, bloom_mix_ = 0;
    GLuint bloom_down_ = 0, bloom_up_ = 0, grade_ = 0; // hd2d
    // hd2d phase 2: depth of field.
    void release_depth();
    GLuint dof_ = 0, depth_fbo_ = 0, depth_texture_ = 0;
    int depth_w_ = 0, depth_h_ = 0;
    bool depth_broken_ = false;
    float dof_focus_ = 0, dof_focus_y_ = 0.5f;
};
