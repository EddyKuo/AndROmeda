#include "world/second_body.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace second_body {

Options from_statuses(const std::set<std::uint32_t>* statuses, std::optional<int> blur_test) {
    Options out;
    const auto has = [&](std::uint32_t efst) { return statuses && statuses->contains(efst); };
    // EntityState.js _stateToVirtue: the EFST behind each OPT3 bit.
    out.halo = has(efst_assumptio) || has(efst_assumptio2);
    const bool quicken = has(2) || has(68) || has(105) || has(161); // TWOHANDQUICKEN, SPEARQUICKEN, LKCONCENTRATION, ONEHANDQUICKEN
    const bool overthrust = has(25) || has(188) || has(154);        // OVERTHRUST, OVERTHRUSTMAX, SWOO
    const bool bunsin = has(efst_bunsinjyutsu), hallucination = has(efst_hallucination_walk);
    out.trail = has(31) /* ENERGYCOAT */ || bunsin || hallucination || quicken || overthrust ||
                has(86) /* EXPLOSIONSPIRITS */ || has(107) /* BERSERK */;
    out.blur_type = bunsin ? 5 : hallucination ? 3 : 1;
    if (blur_test) {
        out.trail = true;
        out.blur_type = *blur_test;
    }
    return out;
}

Rule rule(int blur_type) {
    Rule out;
    out.interval_ms = blur_type == 3 || blur_type == 5 ? 560 : 80;
    out.max_shots = blur_type == 4 ? 1 : 5;
    out.duration_ms = blur_type == 4 || blur_type == 3 ? 800 : 400;
    out.white = blur_type != 1;
    out.expires = blur_type != 4;
    return out;
}

bool capture(int blur_type, bool walking, bool attacking, std::size_t shots, double since_last_ms) {
    const auto r = rule(blur_type);
    if (blur_type == 1 || blur_type == 3) return walking && since_last_ms > r.interval_ms;
    if (blur_type == 4) return shots == 0;
    if (blur_type == 5) return attacking && since_last_ms > r.interval_ms;
    return false;
}

std::optional<float> alpha(int blur_type, double age_ms) {
    const auto r = rule(blur_type);
    if (age_ms > r.duration_ms && r.expires) return std::nullopt;
    float a = float(std::max(0.0, 0.4 * (1.0 - age_ms / r.duration_ms)));
    if (a <= 0.05f && r.expires) return std::nullopt;
    if (blur_type == 3) a *= 2;
    return a;
}

GhostRule ghost_rule(Ghost kind) {
    if (kind == Ghost::shadow) return {1, {192.0f / 255, 192.0f / 255, 192.0f / 255}, 5};
    return {10, {225.0f / 255, 225.0f / 255, 1}, 0};
}

std::vector<Ghost> ghosts(const std::set<std::uint32_t>* statuses) {
    std::vector<Ghost> out;
    if (!statuses) return out;
    if (statuses->contains(efst_kagemusya)) out.push_back(Ghost::shadow);
    if (statuses->contains(efst_wugdash)) out.push_back(Ghost::dash);
    return out;
}

int ghost_effect(std::uint32_t efst) {
    if (efst == efst_kagemusya) return 1004;
    if (efst == efst_wugdash) return 166;
    return 0;
}

std::optional<float> ghost_alpha(Ghost kind, double age_ms) {
    if (age_ms < 0) age_ms = 0;
    const float ticks = float(std::floor(age_ms / 16));
    const float a = kind == Ghost::shadow ? 100 - 16 * (ticks + 1) : 180 - 8 * (ticks + 1);
    if (a <= 0) return std::nullopt;
    return a / 255;
}

std::array<float, 2> ghost_offset(Ghost kind, unsigned direction) {
    // actor.rs leave_ghost (line 3000): facing = (360 - 45 dir) % 360, the copy at
    // [x - behind sin, z + behind cos].
    const float behind = ghost_rule(kind).behind;
    const float facing = float((360 - 45 * (direction % 8)) % 360) * std::numbers::pi_v<float> / 180;
    return {-behind * std::sin(facing), behind * std::cos(facing)};
}

} // namespace second_body
