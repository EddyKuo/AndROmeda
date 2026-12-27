#include "effects/effect_order.hpp"

#include <algorithm>

namespace effect_order {
namespace {

double number(const ro::EffectRow& row, const char* key, double fallback = 0) {
    const auto found = row.numbers.find(key);
    return found == row.numbers.end() ? fallback : found->second;
}

bool flag(const ro::EffectRow& row, const char* key) { return number(row, key) != 0; }

// Clip-z bias b -> cells of depth at eye distance d, with perspective(near 1):
// ndc = (f + n) / (f - n) - 2 f n / ((f - n) d) ~ 1 - 2 / d, so d(ndc) = b / d
// moves the depth by b / d * d^2 / 2 = b * d / 2.
float cells_of_bias(double bias, float eye_distance_cells) { return float(bias * eye_distance_cells / 2); }

} // namespace

bool render_before(const ro::EffectRow& row) { return flag(row, "renderBeforeEntities"); }
bool cast_loop(const ro::EffectRow& row) { return flag(row, "castLoop"); }
bool stackable(const ro::EffectRow& row) { return flag(row, "stackable"); }
bool replaces(const ro::EffectRow& row) { return row.sprite && row.attached && !stackable(row); }

float depth_pull_cells(const ro::EffectRow& row, float eye_distance_cells) {
    const float d = std::max(eye_distance_cells, 1.0f);
    const double zoom = std::max(2.0 * d, 1.0); // Camera.zoom (推論, see header)
    const double body = 1 * 0.01 / zoom;         // EntityRender.js: SpriteRenderer.zIndex = 1
    double bias = 0;
    if (row.sprite) {
        // EntityAttachments.js render: zIdx = renderBefore ? 1 : 500.
        bias = (render_before(row) ? 1 : 500) * 0.01 / zoom;
    } else if (row.three_d) {
        // ThreeDEffect.js / TwoDEffect.js: SpriteRenderer.zIndex = zIndex (0 by default).
        bias = number(row, "zIndex") * 0.01 / zoom;
    } else if (row.cylinder) {
        // Cylinder.vs: gl_Position.z -= uZindex.
        bias = number(row, "zIndex");
    } else if (!row.quad_horn && !row.prim && !row.waterfall && !row.trail && !row.area_spawn && !row.rsm &&
               row.func.empty() && row.sound.empty()) {
        // An STR row: StrEffect.vs gl_Position.z -= 0.1.
        bias = 0.1;
    } else {
        return 0;
    }
    return cells_of_bias(bias - body, d);
}

CastLoop cast_loop_state(const ro::EffectRow& row, const Tag& tag, double now_ms) {
    if (!cast_loop(row) || tag.cast_end_ms <= 0) return CastLoop::none;
    return now_ms >= tag.cast_end_ms ? CastLoop::ended : CastLoop::looping;
}

bool persistent(const ro::EffectRow& row, bool init_persistent) {
    // spamEffect: Inst.persistent = Init.persistent, unless the row sets repeat.
    if (const auto found = row.numbers.find("repeat"); found != row.numbers.end()) return found->second != 0;
    return init_persistent;
}

std::optional<double> next_repeat(const ro::EffectRow& row, Tag& tag, const RepeatInput& in) {
    if (tag.repeated) return std::nullopt;
    const bool repeating = persistent(row, in.persistent) || in.repeat_end_ms > 0;
    if (!repeating) return std::nullopt;
    if (!tag.first_ms) tag.first_ms = in.start_ms;
    const double offset = number(row, "delayOffset"), late = number(row, "delayLate");
    // Inst.repeatDelay = effect.repeatDelay ? effect.repeatDelay : Init.repeatDelay (0).
    const double repeat_delay = number(row, "repeatDelay");
    const double end = in.duration_ms > 0 ? in.start_ms + (tag.no_delay ? offset : 0) + in.duration_ms : -1;
    std::optional<double> restart;
    if (in.duration_ms > 0 && in.now_ms > end + repeat_delay) {
        if (in.repeat_end_ms <= 0 || in.repeat_end_ms > end + repeat_delay) restart = end + repeat_delay;
    } else if (in.finished) {
        if (in.repeat_end_ms <= 0 || in.repeat_end_ms > in.now_ms + repeat_delay) restart = in.now_ms + repeat_delay;
    }
    if (!restart) return std::nullopt;
    if (!in.persistent && in.repeat_end_ms <= 0 && *restart >= *tag.first_ms + unended_repeat_ms) return std::nullopt;
    tag.repeated = true;
    // noDelay: startTick + delayOffset + delayLate (delayStart is not used again).
    return *restart + offset + late;
}

} // namespace effect_order
