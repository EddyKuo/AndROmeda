#include "effects/prim_effects.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <numbers>

namespace prim_effects {
namespace {

constexpr float pi = std::numbers::pi_v<float>;

double number(const ro::EffectRow& row, const std::string& key, double fallback) {
    const auto found = row.numbers.find(key);
    return found == row.numbers.end() ? fallback : found->second;
}

// ---------------------------------------------------------------- PRIM ----
// EffectPrimSim.js: the official 60 ticks a second clock, 5 units a cell.
constexpr double prim_tick_ms = 1000.0 / 60;
constexpr float units_per_cell = 5;

struct PrimState {
    int frame = 0, frames = 100;
    double radius = 0, radius_speed = 0, radius_accel = 0, yaw = 0, spin = 0;
    double alpha = 254, alpha_speed = 0, alpha_max = 254;
    int fade_out_frame = -1;
    double size = 0, size_speed = 0, size_accel = 0;
    int size_change_frame = -1;
    double size_change_speed = 0, size_change_accel = 0;
};

// createPrimState
PrimState prim_state(const ro::EffectRow& row) {
    PrimState s;
    s.frames = int(number(row, "frames", 100));
    s.radius = number(row, "radius", 0);
    s.radius_speed = number(row, "radiusSpeed", 0);
    s.radius_accel = number(row, "radiusAccel", 0);
    s.yaw = number(row, "yaw", 0);
    s.spin = number(row, "spin", 0);
    s.alpha = number(row, "alpha", 254);
    s.alpha_speed = number(row, "alphaSpeed", 0);
    s.alpha_max = number(row, "alphaMax", 254);
    s.fade_out_frame = int(number(row, "fadeOutFrame", -1));
    s.size = number(row, "size", 0);
    s.size_speed = number(row, "sizeSpeed", 0);
    s.size_accel = number(row, "sizeAccel", 0);
    s.size_change_frame = int(number(row, "sizeChangeFrame", -1));
    s.size_change_speed = number(row, "sizeChangeSpeed", 0);
    s.size_change_accel = number(row, "sizeChangeAccel", 0);
    return s;
}

// stepPrim
void step(PrimState& s) {
    // From the fade-out tick on, alpha falls in a straight line to 0 on the last tick.
    if (s.frame == s.fade_out_frame && s.frames > s.frame) s.alpha_speed = -s.alpha / (s.frames - s.frame);
    s.alpha = std::min(s.alpha_max, std::max(0.0, s.alpha + s.alpha_speed));
    s.radius_speed += s.radius_accel;
    s.radius += s.radius_speed;
    s.yaw += s.spin;
    if (s.frame == s.size_change_frame) {
        s.size_speed = s.size_change_speed;
        s.size_accel = s.size_change_accel;
    }
    s.size_speed += s.size_accel;
    s.size += s.size_speed;
    ++s.frame;
}

// vertex(): x, y on the map and up, in official units, around the anchor.
std::array<float, 5> prim_vertex(Vec3 anchor, float cell, double x, double y, double up, double u, double v) {
    const float k = cell / units_per_cell;
    return {anchor[0] + float(x) * k, anchor[1] + float(up) * k, anchor[2] + float(y) * k, float(u), float(v)};
}

// buildRing: a band between radius and radius - width on the ground; U runs
// uStep a segment and starts again at 0 once it reaches 1, V 0 outside, 1 inside.
void build_ring(const ro::EffectRow& row, const PrimState& s, Vec3 anchor, float cell,
                std::vector<std::array<float, 5>>& out) {
    const int segments = int(number(row, "segments", 10));
    const double step = 2 * std::numbers::pi / segments, u_step = number(row, "uStep", 0.25);
    const double outer = s.radius, inner = outer - std::min(number(row, "width", 0), outer);
    const double yaw = s.yaw / 180 * std::numbers::pi;
    double u = 0;
    for (int i = 0; i < segments; ++i) {
        const double a0 = yaw + i * step, a1 = a0 + step;
        const double c0 = std::cos(a0), s0 = std::sin(a0), c1 = std::cos(a1), s1 = std::sin(a1);
        const double u0 = u, u1 = u + u_step;
        out.push_back(prim_vertex(anchor, cell, c0 * outer, s0 * outer, 0, u0, 0));
        out.push_back(prim_vertex(anchor, cell, c1 * outer, s1 * outer, 0, u1, 0));
        out.push_back(prim_vertex(anchor, cell, c0 * inner, s0 * inner, 0, u0, 1));
        out.push_back(prim_vertex(anchor, cell, c1 * outer, s1 * outer, 0, u1, 0));
        out.push_back(prim_vertex(anchor, cell, c1 * inner, s1 * inner, 0, u1, 1));
        out.push_back(prim_vertex(anchor, cell, c0 * inner, s0 * inner, 0, u0, 1));
        u = u1 >= 1 ? 0 : u1;
    }
}

// buildSphere: centred on the position (its lower half under the ground);
// U = longitude / 360, V = (latitude + 90) / 180.
void build_sphere(const ro::EffectRow& row, const PrimState& s, Vec3 anchor, float cell,
                  std::vector<std::array<float, 5>>& out) {
    const int segments = int(number(row, "segments", 10)), bands = int(number(row, "bands", 5));
    const double r = s.radius, yaw = s.yaw / 180 * std::numbers::pi;
    const auto point = [&](int lon, int lat) {
        const double a = yaw + double(lon) / segments * std::numbers::pi * 2;
        const double b = (double(lat) / bands - 0.5) * std::numbers::pi;
        const double flat = std::cos(b) * r;
        return prim_vertex(anchor, cell, std::cos(a) * flat, std::sin(a) * flat, std::sin(b) * r,
                           double(lon) / segments, double(lat) / bands);
    };
    for (int j = 0; j < bands; ++j) {
        for (int i = 0; i < segments; ++i) {
            out.push_back(point(i, j));
            out.push_back(point(i + 1, j));
            out.push_back(point(i, j + 1));
            out.push_back(point(i + 1, j));
            out.push_back(point(i + 1, j + 1));
            out.push_back(point(i, j + 1));
        }
    }
}

// buildQuad: a level square -size..+size, height units above the ground.
void build_quad(const ro::EffectRow& row, const PrimState& s, Vec3 anchor, float cell,
                std::vector<std::array<float, 5>>& out) {
    const double z = s.size, up = number(row, "height", 0);
    out.push_back(prim_vertex(anchor, cell, z, z, up, 0, 0));
    out.push_back(prim_vertex(anchor, cell, z, -z, up, 1, 0));
    out.push_back(prim_vertex(anchor, cell, -z, z, up, 0, 1));
    out.push_back(prim_vertex(anchor, cell, z, -z, up, 1, 0));
    out.push_back(prim_vertex(anchor, cell, -z, -z, up, 1, 1));
    out.push_back(prim_vertex(anchor, cell, -z, z, up, 0, 1));
}

// ----------------------------------------------------------- WATERFALL ----
// WaterfallEffect.js: client units are 1/5 cell.
constexpr float unit = 1.0f / 5;
constexpr int layer_count = 4, segment_count = 5, texture_count = 3;
constexpr float segment_height = 40 * unit;
constexpr double effect_tick_ms = 24;
constexpr float opacity = 80.0f / 255;
constexpr double particle_cycle_ms = (38 / 0.05) * effect_tick_ms;
const float particle_size = 6 * std::numbers::sqrt2_v<float> / 2 * unit;

struct WaterfallStyle {
    float width;
    int particle_count;
    float particle_spread;
    int texture_set;
};

// getStyle
WaterfallStyle waterfall_style(const std::string& variant) {
    const bool small = variant.find("small") != std::string::npos;
    const bool dark = variant.find("dark") != std::string::npos;
    return {(small ? 18 : 36) * unit, small ? 320 : 640, (small ? 12 : 22) * unit, dark ? 3 : 1};
}

float smoothstep(float edge0, float edge1, float x) {
    const float t = std::clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
    return t * t * (3 - 2 * t);
}

} // namespace

std::shared_ptr<State> start(const ro::EffectRow& row, std::mt19937& random, int skill_level, int unit_range) {
    std::uniform_real_distribution<float> uniform(0, 1);
    if (row.waterfall) {
        // buildParticleSeeds
        const auto style = waterfall_style(row.shape);
        auto state = std::make_shared<State>();
        for (int i = 0; i < style.particle_count; ++i) {
            const float x = (uniform(random) * 2 - 1) * style.particle_spread;
            const float z = (uniform(random) * 2 - 1) * 5 * unit;
            const float phase = uniform(random);
            const float drift = uniform(random) * pi * 2;
            state->seeds.push_back({x, z, phase, drift});
        }
        return state;
    }
    if (row.area_spawn) {
        auto state = std::make_shared<State>();
        if (row.numbers.contains("scaleRange[0]") && row.numbers.contains("scaleRange[1]")) {
            state->scale_range = std::array<float, 2>{float(number(row, "scaleRange[0]", 1)),
                                                      float(number(row, "scaleRange[1]", 1))};
        }
        // spawnAreaWidth: by skill level, else the unit range (2 * range + 1),
        // else area, else the level 1 size.
        int by_level = 0;
        while (row.numbers.contains("areaByLevel[" + std::to_string(by_level) + "]")) ++by_level;
        if (by_level > 0 && skill_level > 0) {
            state->area_width =
                float(number(row, "areaByLevel[" + std::to_string(std::min(skill_level, by_level) - 1) + "]", 1));
        } else if (unit_range > 0) {
            state->area_width = float(unit_range * 2 + 1);
        } else {
            const double area = number(row, "area", 0);
            state->area_width = float(area > 0 ? area : by_level > 0 ? number(row, "areaByLevel[0]", 1) : 1);
        }
        // spawnInterval: by skill level, else interval, else 1000.
        int intervals = 0;
        while (row.numbers.contains("intervalByLevel[" + std::to_string(intervals) + "]")) ++intervals;
        if (intervals > 0 && skill_level > 0) {
            state->area_interval =
                number(row, "intervalByLevel[" + std::to_string(std::min(skill_level, intervals) - 1) + "]", 1000);
        } else {
            const double interval = number(row, "interval", 0);
            state->area_interval = interval > 0 ? interval : 1000;
        }
        const double count = number(row, "count", 0);
        state->area_count = count > 0 ? int(count) : 1;
        return state;
    }
    return nullptr;
}

double length_ms(const ro::EffectRow& row) { return prim_state(row).frames * prim_tick_ms; }

bool prim(const ro::EffectRow& row, double age_ms, Vec3 anchor, float cell, std::vector<Batch>& out) {
    auto state = prim_state(row);
    // EffectPrim.render: ends after frames ticks.
    if (age_ms > state.frames * prim_tick_ms) return false;
    const int frame = std::min(int(std::floor(age_ms / prim_tick_ms)), state.frames);
    while (state.frame < frame) step(state);
    const float alpha = float(state.alpha / 255);
    if (alpha <= 0) return true;
    Batch batch;
    // init: data/texture/effect/{texture}.tga; color [r, g, b] out of 255.
    batch.texture = "data/texture/effect/" + row.file + ".tga";
    batch.color = {float(number(row, "color[0]", 255) / 255), float(number(row, "color[1]", 255) / 255),
                   float(number(row, "color[2]", 255) / 255), alpha};
    // Normal alpha blending, depth tested, no depth writes.
    batch.blend = 8;
    if (row.shape == "sphere") build_sphere(row, state, anchor, cell, batch.corners);
    else if (row.shape == "quad") build_quad(row, state, anchor, cell, batch.corners);
    else build_ring(row, state, anchor, cell, batch.corners);
    out.push_back(std::move(batch));
    return true;
}

void waterfall(const ro::EffectRow& row, const State& state, double age_ms, Vec3 anchor, float cell,
               const Mat4& view, std::vector<Batch>& out) {
    const auto style = waterfall_style(row.shape);
    const bool vertical = number(row, "vertical", 0) != 0;
    // render: translate to [x + 0.5, 1 - z, y + 0.5] (GL, y down), rotateY
    // 90 degrees when vertical. In GL y-down cells; this project's y is up.
    const auto to_world = [&](float gx, float gy, float gz) -> Vec3 {
        if (vertical) {
            const float x = gx;
            gx = gz;
            gz = -x;
        }
        return {anchor[0] + gx * cell, anchor[1] + (-1 - gy) * cell, anchor[2] + gz * cell};
    };
    const long long process = (long long)(std::floor(std::max(0.0, age_ms) / effect_tick_ms));
    std::array<Batch, texture_count> sheets;
    for (int t = 0; t < texture_count; ++t) {
        sheets[t].texture = "data/texture/effect/waterfall" + std::to_string(style.texture_set) + std::to_string(t + 1) +
                            ".tga";
        sheets[t].color = {1, 1, 1, opacity};
        sheets[t].blend = 8;
    }
    for (int layer = 0; layer < layer_count; ++layer) {
        const int speed = 80 - layer * 13;
        const float scroll = float(process % speed) * segment_height / float(speed);
        const float crop = scroll / segment_height;
        const int phase = int((process % (texture_count * speed)) / speed);
        const float half_width = (style.width + float(layer) * unit) / 2;
        const float depth = float(layer - 1) * unit;
        for (int segment = 0; segment < segment_count; ++segment) {
            const float top = scroll - float(segment) * segment_height;
            const float bottom = top - segment_height;
            float visible_top = top, visible_bottom = bottom, v_top = 0, v_bottom = 1;
            if (segment == 0) {
                visible_top = top + (bottom - top) * crop;
                v_top = crop;
            } else if (segment == segment_count - 1) {
                visible_bottom = top + (bottom - top) * crop;
                v_bottom = crop;
            }
            // setVertex y = -visible*, and the vertex shader negates y again.
            const auto corner = [&](float x, float y, float u, float v) {
                const auto at = to_world(x, y, depth);
                return std::array<float, 5>{at[0], at[1], at[2], u, v};
            };
            const auto v0 = corner(-half_width, visible_bottom, 0, v_bottom);
            const auto v1 = corner(half_width, visible_bottom, 1, v_bottom);
            const auto v2 = corner(-half_width, visible_top, 0, v_top);
            const auto v3 = corner(half_width, visible_top, 1, v_top);
            auto& corners = sheets[(segment + phase) % texture_count].corners;
            corners.insert(corners.end(), {v0, v1, v2, v2, v1, v3});
        }
    }
    for (auto& sheet : sheets) {
        if (!sheet.corners.empty()) out.push_back(std::move(sheet));
    }
    // renderParticles (WaterfallParticle.vs): additive puffs facing the
    // camera, rising 8 units from the pool after waiting 30 of a 38 cycle.
    // The alpha varies per puff; here it is grouped in 16 steps of its 0.08 top.
    constexpr int alpha_steps = 16;
    constexpr float top_alpha = 0.08f;
    std::array<Batch, alpha_steps> puffs;
    const Vec3 right{view[0], view[4], view[8]}, up{view[1], view[5], view[9]};
    const float size = particle_size * cell;
    const double time = age_ms / particle_cycle_ms;
    for (const auto& seed : state.seeds) {
        const double life = seed[2] + time - std::floor(seed[2] + time);
        const float t = float(life * 38 - 30);
        if (t <= 0) continue;
        const float progress = t / 8;
        const float drift = std::sin(seed[3] + progress * 3) * 0.3f;
        const float alpha = top_alpha * std::min(1.0f, progress * 8) * (1 - smoothstep(0.5f, 1, progress));
        const int bucket = std::clamp(int(std::lround(alpha / top_alpha * alpha_steps)), 0, alpha_steps) - 1;
        if (bucket < 0) continue;
        const auto center = to_world(seed[0] + drift, -t * 0.2f, seed[1]);
        const auto corner = [&](float cx, float cy) {
            return std::array<float, 5>{center[0] + (right[0] * cx + up[0] * cy) * size,
                                        center[1] + (right[1] * cx + up[1] * cy) * size,
                                        center[2] + (right[2] * cx + up[2] * cy) * size, cx * 0.5f + 0.5f,
                                        cy * 0.5f + 0.5f};
        };
        const auto a = corner(-1, -1), b = corner(1, -1), c = corner(-1, 1), d = corner(1, 1);
        puffs[bucket].corners.insert(puffs[bucket].corners.end(), {a, b, c, c, b, d});
    }
    for (int i = 0; i < alpha_steps; ++i) {
        if (puffs[i].corners.empty()) continue;
        puffs[i].texture = "data/texture/effect/freeze_a_small.bmp";
        puffs[i].color = {0.65f, 1.0f, 0.75f, top_alpha * float(i + 1) / alpha_steps};
        puffs[i].blend = 2; // blendFunc(SRC_ALPHA, ONE)
        out.push_back(std::move(puffs[i]));
    }
}

std::vector<Spawn> plan_trail(const ro::EffectRow& row, std::array<float, 2> owner,
                              std::optional<std::array<float, 2>> other_position, float cell, std::mt19937& random) {
    // Trail.js constructor, in cells from here on.
    const std::array<float, 2> other = other_position.value_or(owner);
    const bool by_angles = row.numbers.contains("angles[0]");
    const bool source_is_owner = number(row, "sourceIsOwner", 0) != 0;
    const auto source = by_angles || source_is_owner ? owner : other;
    const auto target = source_is_owner ? other : owner;
    std::vector<std::array<float, 2>> directions;
    double target_distance = std::numeric_limits<double>::infinity();
    if (by_angles) {
        for (int i = 0; row.numbers.contains("angles[" + std::to_string(i) + "]"); ++i) {
            const double rad = number(row, "angles[" + std::to_string(i) + "]", 0) * std::numbers::pi / 180;
            directions.push_back({float(std::cos(rad)), float(std::sin(rad))});
        }
    } else {
        const double dx = (target[0] - source[0]) / cell, dy = (target[1] - source[1]) / cell;
        target_distance = std::hypot(dx, dy);
        directions.push_back(target_distance > 0
                                 ? std::array<float, 2>{float(dx / target_distance), float(dy / target_distance)}
                                 : std::array<float, 2>{0, -1});
    }
    const auto or_default = [&](const char* key, double fallback) {
        const double value = number(row, key, 0);
        return value != 0 ? value : fallback; // JS "effect.x || fallback"
    };
    const double speed = or_default("speed", 24), interval = or_default("interval", 17);
    const double start_offset = or_default("startOffset", 0), overshoot = or_default("overshoot", 0);
    const bool stop_at_target = number(row, "stopAtTarget", 0) != 0;
    // spread: a number (0..spread) or [min, max].
    const bool spread_range = row.numbers.contains("spread[0]");
    const double spread_low = spread_range ? number(row, "spread[0]", 0) : 0;
    const double spread_high = spread_range ? number(row, "spread[1]", 0) : number(row, "spread", 0);
    // endTick: startTick + duration when it has one, else 2500 ms.
    const double duration = row.duration > 0 ? row.duration : 2500;
    const double max_distance =
        stop_at_target ? target_distance + overshoot : std::numeric_limits<double>::infinity();
    std::uniform_real_distribution<double> uniform(0, 1);
    std::vector<Spawn> spawns;
    // render: a spawn every interval ms while it is before the end and not
    // past maxDistance.
    for (double at = 0; at < duration; at += interval) {
        const double distance = start_offset + at * speed / 1000;
        if (distance > max_distance) break;
        for (const auto& direction : directions) {
            const double angle = uniform(random) * std::numbers::pi * 2;
            const double radius = spread_low + uniform(random) * (spread_high - spread_low);
            const double x = direction[0] * distance + std::cos(angle) * radius;
            const double y = direction[1] * distance + std::sin(angle) * radius;
            spawns.push_back({at, source[0] + float(x) * cell, source[1] + float(y) * cell});
        }
    }
    return spawns;
}

std::vector<Spawn> area_spawns(State& state, double age_ms, std::array<float, 2> center, float cell,
                               std::mt19937& random) {
    std::vector<Spawn> spawns;
    if (age_ms < 0) return spawns;
    // spawnsDue; after a long pause only the latest one is dropped.
    const int due = int(std::floor(age_ms / state.area_interval)) + 1;
    if (due - state.spawned > 1) state.spawned = due - 1;
    std::uniform_real_distribution<double> uniform(0, 1);
    // spawnOffset: 50 steps a cell, uniform over [-width / 2, width / 2].
    const auto offset = [&] {
        const int steps = int(std::lround(state.area_width * 50));
        const int pick = std::min(int(std::floor(uniform(random) * (steps + 1))), steps);
        return float(pick - steps / 2.0) / 50;
    };
    // spawnScale: a whole number of hundredths, uniform over [min, max].
    const auto scale = [&]() -> float {
        if (!state.scale_range) return 1;
        const auto [low, high] = *state.scale_range;
        const int steps = int(std::lround((high - low) * 100));
        const int pick = std::min(int(std::floor(uniform(random) * (steps + 1))), steps);
        return float(std::lround(low * 100 + pick)) / 100;
    };
    while (state.spawned < due) {
        for (int i = 0; i < state.area_count; ++i) {
            const float x = offset(), y = offset();
            spawns.push_back({state.spawned * state.area_interval, center[0] + x * cell, center[1] + y * cell, scale()});
        }
        ++state.spawned;
    }
    return spawns;
}

} // namespace prim_effects
