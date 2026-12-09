#pragma once

#include <SDL3/SDL_opengl.h>

#include <array>
#include <string>

// hd2d: --gpu-timing. GL timestamps at three points of every frame (before
// the 3D scene, before the post-process passes, after them) read back four
// frames later so nothing waits for the GPU, and averaged over about two
// seconds: the scene's GPU time, the post-process passes' GPU time and the
// frame time on the CPU clock. Printed to stderr as one line
// ("gpu-timing: ...") for docs/development/ro-client-features/hd2d.md.
class GpuTimer {
public:
    GpuTimer() = default;
    ~GpuTimer();
    GpuTimer(const GpuTimer&) = delete;
    GpuTimer& operator=(const GpuTimer&) = delete;

    void enable() { wanted_ = true; }
    [[nodiscard]] bool enabled() const { return wanted_ && !failed_; }
    // mark 0: start of the scene, 1: before the post-process passes, 2: after.
    void mark(int point);
    // Once per frame, after mark 2: reads an old frame's marks and prints
    // the averages every report_frames frames.
    void end_frame(double now_ms);
    // hd2d phase 2: the CPU time spent issuing the post-process passes this
    // frame (added to the line as "post cpu"): when the GPU waits for those
    // commands, the GPU time between the marks includes the wait.
    void add_post_cpu(double ms) { post_cpu_ms_ += ms; }
    // hd2d phase 2 (--post-bench): the GPU time of `work` run `times` times
    // in a row, after as many runs to wake the GPU's clocks (a busy GPU runs
    // at its top clock; frames at 200 fps leave it at a lower one and every
    // pass looks slower, hd2d.md §4.6). Waits for the GPU; for tests only.
    // Milliseconds per run, or -1 without timer queries.
    double measure(int times, void (*work)(void*), void* context);

private:
    static constexpr int ring = 4, report_frames = 120;
    bool init();
    bool wanted_ = false, ready_ = false, failed_ = false;
    std::array<std::array<GLuint, 3>, ring> queries_{};
    std::array<bool, ring> used_{};
    int slot_ = 0;
    double scene_ms_ = 0, post_ms_ = 0, frame_ms_ = 0, last_ms_ = -1, post_cpu_ms_ = 0;
    int frames_ = 0, gpu_frames_ = 0;
};
