// homun_ai.hpp: the client-side homunculus AI.
#include "skills/homun_ai.hpp"

#include <cmath>
#include <limits>

namespace {

// AI/Util.lua GetDistance: floor(sqrt(dx^2 + dy^2)).
int distance(ro::GridPoint a, ro::GridPoint b) {
    const double dx = double(a.x) - double(b.x), dy = double(a.y) - double(b.y);
    return int(std::floor(std::sqrt(dx * dx + dy * dy)));
}

} // namespace

void HomunAi::on_hit(std::uint32_t source, std::uint32_t target, double now_ms) {
    if (!source || !target || source == target) return;
    hits_[{source, target}] = now_ms;
}

HomunAi::Decision HomunAi::update(double now_ms, Mode mode, const View& view) {
    Decision out;
    // review U3: old hits go on every call, also while off or without a
    // companion (on_hit keeps recording), so the map does not grow.
    std::erase_if(hits_, [&](const auto& hit) { return now_ms - hit.second > remember_ms; });
    if (mode == Mode::off || !view.homun || !view.homun_cell) {
        retreating_ = false;
        return out;
    }
    if (now_ms < next_think_) return out;
    next_think_ = now_ms + think_ms;

    // Low HP: back to the owner (this project's choice, see the header).
    if (view.max_hp > 0) {
        const auto percent = std::uint64_t(view.hp) * 100;
        if (!retreating_ && percent < std::uint64_t(view.max_hp) * retreat_percent) retreating_ = true;
        else if (retreating_ && percent >= std::uint64_t(view.max_hp) * resume_percent) retreating_ = false;
    }
    if (retreating_) {
        // One request a second while more than 3 cells from the owner (AI.lua
        // OnIDLE_ST / OnFOLLOW_ST use 3; openkore ai_homunculus_standby waits
        // 2 s, 1 s here as in companion_data.cpp).
        if ((view.attacking || distance(*view.homun_cell, view.owner_cell) > 3) && now_ms >= next_retreat_) {
            next_retreat_ = now_ms + 1000;
            out.what = Decision::What::retreat;
            out.why = "hp " + std::to_string(view.hp) + "/" + std::to_string(view.max_hp);
        }
        return out;
    }

    // CHASE_ST / ATTACK_ST: keep a target that is alive and in sight.
    if (view.attacking) {
        for (const auto& m : view.monsters) {
            if (m.id == view.attacking && !m.dead && distance(m.cell, *view.homun_cell) <= sight_cells) return out;
        }
    }

    // OnIDLE_ST: the nearest of each list, in this order.
    const auto recent = [&](std::uint32_t source, std::uint32_t target) { return hits_.contains({source, target}); };
    const auto pick = [&](auto&& wants) -> const Monster* {
        const Monster* best = nullptr;
        int best_distance = std::numeric_limits<int>::max();
        for (const auto& m : view.monsters) {
            if (m.dead || !wants(m)) continue;
            const int d = distance(m.cell, *view.homun_cell);
            if (d > sight_cells || d >= best_distance) continue;
            best = &m;
            best_distance = d;
        }
        return best;
    };
    const auto attack = [&](const Monster* m, const char* why) {
        if (!m) return false;
        out.what = Decision::What::attack;
        out.target = m->id;
        out.why = why;
        return true;
    };
    // GetOwnerEnemy, then the owner's own targets (openkore attackAuto_party),
    // then GetMyEnemyA.
    if (attack(pick([&](const Monster& m) { return recent(m.id, view.owner); }), "attacks the owner")) return out;
    if (attack(pick([&](const Monster& m) { return recent(view.owner, m.id); }), "attacked by the owner")) return out;
    if (attack(pick([&](const Monster& m) { return recent(m.id, view.homun); }), "attacks the homunculus")) return out;
    if (mode == Mode::aggressive) {
        // roBrowserLegacy src/Core/AIDriver.js GetActors (HOM_AGGRESSIVE /
        // MER_AGGRESSIVE): the closest live monster to the companion itself,
        // sqrt(dx^2 + dy^2) < 32, with no limit from the owner (user decision
        // 2026-12-06; this replaced openkore's 10 cells around the owner).
        const Monster* best = nullptr;
        double best_distance = aggressive_reach;
        for (const auto& m : view.monsters) {
            if (m.dead) continue;
            const double dx = double(m.cell.x) - double(view.homun_cell->x), dy = double(m.cell.y) - double(view.homun_cell->y);
            const double d = std::sqrt(dx * dx + dy * dy);
            if (d < best_distance) best = &m, best_distance = d;
        }
        attack(best, "nearby");
    }
    return out;
}
