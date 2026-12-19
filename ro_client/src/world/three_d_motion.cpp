#include "world/three_d_motion.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace three_d_motion {
namespace {

// ThreeDEffect.js randBetween: min(lo + random * (hi - lo), hi), to 3 places.
float rand_between(double low, double high, std::mt19937& random) {
    const double r = std::uniform_real_distribution<double>(0, 1)(random);
    return float(std::round(std::min(low + r * (high - low), high) * 1000) / 1000);
}

// _soulStrikeFirstEffect: the last duplicate 0 of a soul / drain row.
std::optional<SoulShape> first_shape;

} // namespace

std::optional<SoulShape> soul_shape(bool soul_strike, bool drain, int duplicate, double start_ms, double duration_ms,
                                    float retreat, float arc, std::mt19937& random) {
    if (!soul_strike && !drain) return std::nullopt;
    if (duplicate == 0 || drain) {
        int hit = 0;
        if (drain) {
            hit = duplicate + 1;
        } else if (duration_ms > 0) {
            hit = int(std::floor(std::fmod(start_ms / duration_ms, 5.0)));
        }
        const double turn = hit * 72.0, radius = 2;
        SoulShape shape;
        shape.dx = float(std::cos(turn * std::numbers::pi / 180) * radius);
        shape.dy = float(std::sin(turn * std::numbers::pi / 180) * radius);
        shape.retreat = retreat * (1 + hit * 0.2f) + (drain ? rand_between(0, 2, random) : 0.0f);
        shape.arc = arc * (1 + hit * 0.1f) + (drain ? rand_between(0, 2, random) : 0.0f);
        shape.angle = float(turn);
        first_shape = shape;
        return shape;
    }
    // A later soul duplicate: the first one's values (none yet: the JS
    // leaves them undefined, which turns the start into NaN and draws
    // nothing; here the row's own values stay).
    if (first_shape) return first_shape;
    return SoulShape{0, 0, retreat, arc, 0};
}

double arrow_flight_ms(double cells) {
    constexpr double frame_ms = 24, frames = 8, min_speed_units = 40, units_per_cell = 5;
    const double units = std::max(cells, 0.0) * units_per_cell;
    return frames * frame_ms * std::min(1.0, units / min_speed_units);
}

double arrow_flight_between(const std::array<float, 3>& other) {
    return std::max(arrow_flight_ms(std::hypot(double(other[0]), double(other[1]), double(other[2]))), 1.0);
}

} // namespace three_d_motion
