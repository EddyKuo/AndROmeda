// The random seeds of what is drawn, in one place. No SDL here: scene_ticks.hpp has the clock.
#pragma once

#include <cstdint>
#include <random>

namespace client::scene_clock {

// The first value of a generator.
[[nodiscard]] inline std::uint32_t seed() {
    return std::random_device{}();
}

} // namespace client::scene_clock
