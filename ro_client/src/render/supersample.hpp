#pragma once

#include "render/supersample_plan.hpp"

#include <SDL3/SDL_opengl.h>

#include <string>

// hd-render: supersampling (SSAA). With a render scale over 1 the 3D world
// (draw phases 1-7 up to the weather: ground, models, water, units,
// effects, weather) is drawn into an offscreen picture round(w * s) x
// round(h * s), which finish() averages back down into whatever the world
// was going to be drawn into (the window, or PostProcess's scene buffer when
// a GraphicsOption effect or "Details" is on). Names, HP bars, windows and
// the cursor are drawn afterwards at the window's own size, so text stays
// sharp and every screen coordinate is unchanged.
//
// The structure follows korangar (MIT, upstream/korangar): the forward pass
// draws into a bigger "supersampled" target and a blit pass samples it back
// to the screen size (korangar/src/graphics/mod.rs create_supersampled_texture,
// graphics/engine.rs, shaders/passes/postprocessing/blitter.slang). The
// filters are this project's own (supersample_plan.hpp Filter).
//
// At scale 1 (the default) begin() and finish() return before any GL call
// and the frame is drawn exactly as before.
class Supersample {
public:
    Supersample() = default;
    ~Supersample();
    Supersample(const Supersample&) = delete;
    Supersample& operator=(const Supersample&) = delete;

    // Call right after the world's target is bound and its viewport set.
    // percent: supersample_plan.hpp choices; samples: MSAA samples inside the
    // offscreen picture (0 for none, negative: as many as the target has).
    void begin(int percent, int samples);
    // Downsamples into the target bound at begin(), restores its viewport and
    // clears its depth (as PostProcess::finish does).
    void finish();

    // --gpu-timing: GPU time from begin() to the end of finish(), averaged
    // over 120 frames (GL_TIME_ELAPSED). Off by default: no queries.
    void set_timing(bool on) { timing_ = on; }
    [[nodiscard]] double gpu_ms() const { return gpu_ms_; }

    [[nodiscard]] int width() const { return built_.made ? built_.width : 0; }
    [[nodiscard]] int height() const { return built_.made ? built_.height : 0; }
    [[nodiscard]] int samples() const { return built_.made ? built_.samples : 0; }
    [[nodiscard]] std::string describe() const;

private:
    bool init();
    bool build(const supersample::Plan& plan, int samples);
    void release();
    void timer_begin();
    void timer_end();

    bool ready_ = false, failed_ = false, active_ = false;
    supersample::Built built_;
    supersample::Plan plan_;
    int failed_w_ = 0, failed_h_ = 0, failed_samples_ = -1; // not retried every frame at the same size
    GLint target_fbo_ = 0;
    GLint target_viewport_[4]{};
    // Single-sample picture the filter reads; with MSAA the scene goes to
    // the multisample buffers first and is resolved into it.
    GLuint fbo_ = 0, texture_ = 0, depth_ = 0;
    GLuint ms_fbo_ = 0, ms_color_ = 0, ms_depth_ = 0;
    GLuint vao_ = 0, vbo_ = 0, box2_ = 0, area_ = 0;
    // --gpu-timing
    bool timing_ = false, timer_running_ = false;
    GLuint queries_[2]{};
    int query_next_ = 0;
    bool query_pending_[2]{};
    double sum_ms_ = 0;
    int samples_n_ = 0;
    double gpu_ms_ = 0;
};
