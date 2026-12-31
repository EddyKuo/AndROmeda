#include "net/server_clock.hpp"

#include <algorithm>
#include <cmath>

void ServerClock::pong(std::uint32_t server_time, double local_ms) {
    ping_ms_ = sent_ms_ >= 0 ? std::max(0.0, local_ms - sent_ms_) : 0;
    base_server_ = double(server_time) + ping_ms_ / 2; // MapEngine.js onPong
    base_local_ = local_ms;
    known_ = true;
    if (answered_ < asked_) ++answered_;
}

double ServerClock::now(double local_ms) const {
    if (!known_) return 0;
    return base_server_ + (local_ms - base_local_); // Renderer.js: serverTick += frame delta
}

double walk_skip_ms(double server_now, std::uint32_t move_start_time, double path_ms, double max_ms) {
    if (!move_start_time || server_now <= 0) return 0;
    double elapsed = server_now - double(move_start_time);
    if (!std::isfinite(elapsed) || elapsed <= 0) return 0;
    if (path_ms > 0) {
        if (elapsed > path_ms * 4) return 0;
        return std::min(elapsed, max_ms);
    }
    return std::min(elapsed, max_ms >= 0 ? max_ms : 1000.0);
}
