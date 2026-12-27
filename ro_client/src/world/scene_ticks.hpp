// The clock of what is drawn: SDL's.
#pragma once

#include "world/scene_clock.hpp"

#include <SDL3/SDL_timer.h>

#include <chrono>

namespace client::scene_clock {

[[nodiscard]] inline double now_ms() {
    return double(SDL_GetTicks());
}
[[nodiscard]] inline Uint64 ticks() {
    return SDL_GetTicks();
}
[[nodiscard]] inline double unix_seconds() {
    return std::chrono::duration<double>(std::chrono::system_clock::now().time_since_epoch()).count();
}

} // namespace client::scene_clock
