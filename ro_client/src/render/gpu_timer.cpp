#include "render/gpu_timer.hpp"

#include "render/gl.hpp"

#include <SDL3/SDL_video.h>

#include <cstdio>
#include <iostream>

namespace {
// GL 3.3 (ARB_timer_query) entry points gl.hpp does not load.
PFNGLQUERYCOUNTERPROC query_counter = nullptr;
PFNGLGETQUERYOBJECTUI64VPROC query_result64 = nullptr;
} // namespace

GpuTimer::~GpuTimer() {
    if (!ready_) return;
    for (auto& frame : queries_) gl::glDeleteQueries(GLsizei(frame.size()), frame.data());
}

bool GpuTimer::init() {
    if (ready_ || failed_) return ready_;
    query_counter = reinterpret_cast<PFNGLQUERYCOUNTERPROC>(SDL_GL_GetProcAddress("glQueryCounter"));
    query_result64 = reinterpret_cast<PFNGLGETQUERYOBJECTUI64VPROC>(SDL_GL_GetProcAddress("glGetQueryObjectui64v"));
    if (!query_counter || !query_result64) {
        std::cerr << "gpu-timing: glQueryCounter missing\n";
        failed_ = true;
        return false;
    }
    for (auto& frame : queries_) gl::glGenQueries(GLsizei(frame.size()), frame.data());
    ready_ = true;
    return true;
}

void GpuTimer::mark(int point) {
    if (!wanted_ || point < 0 || point > 2 || !init()) return;
    query_counter(queries_[std::size_t(slot_)][std::size_t(point)], GL_TIMESTAMP);
    if (point == 2) used_[std::size_t(slot_)] = true;
}

double GpuTimer::measure(int times, void (*work)(void*), void* context) {
    if (times <= 0 || !init()) return -1;
    for (int i = 0; i < times; ++i) work(context);
    GLuint q[2];
    gl::glGenQueries(2, q);
    query_counter(q[0], GL_TIMESTAMP);
    for (int i = 0; i < times; ++i) work(context);
    query_counter(q[1], GL_TIMESTAMP);
    GLuint64 t0 = 0, t1 = 0;
    query_result64(q[0], GL_QUERY_RESULT, &t0); // waits
    query_result64(q[1], GL_QUERY_RESULT, &t1);
    gl::glDeleteQueries(2, q);
    return double(t1 - t0) / 1e6 / times;
}

void GpuTimer::end_frame(double now_ms) {
    if (!wanted_ || !ready_) return;
    if (last_ms_ >= 0) frame_ms_ += now_ms - last_ms_, ++frames_;
    last_ms_ = now_ms;
    // The oldest slot: written `ring` frames ago, so normally ready.
    slot_ = (slot_ + 1) % ring;
    if (used_[std::size_t(slot_)]) {
        const auto& q = queries_[std::size_t(slot_)];
        GLuint available = 0;
        gl::glGetQueryObjectuiv(q[2], GL_QUERY_RESULT_AVAILABLE, &available);
        if (available) {
            GLuint64 t[3]{};
            for (int i = 0; i < 3; ++i) query_result64(q[std::size_t(i)], GL_QUERY_RESULT, &t[i]);
            scene_ms_ += double(t[1] - t[0]) / 1e6;
            post_ms_ += double(t[2] - t[1]) / 1e6;
            ++gpu_frames_;
        }
        used_[std::size_t(slot_)] = false;
    }
    if (frames_ >= report_frames && gpu_frames_ > 0) {
        char line[200];
        std::snprintf(line, sizeof line,
                      "gpu-timing: frames %d, frame %.2f ms (%.1f fps), scene gpu %.3f ms, post gpu %.3f ms, post cpu %.3f ms\n",
                      frames_, frame_ms_ / frames_, 1000.0 * frames_ / frame_ms_, scene_ms_ / gpu_frames_,
                      post_ms_ / gpu_frames_, post_cpu_ms_ / frames_);
        std::cerr << line;
        frames_ = gpu_frames_ = 0;
        frame_ms_ = scene_ms_ = post_ms_ = post_cpu_ms_ = 0;
    }
}
