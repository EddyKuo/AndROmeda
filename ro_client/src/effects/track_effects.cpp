#include "effects/track_effects.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#endif

namespace track_fx {
namespace {

// EndureSim.js ENDURE.
constexpr int endure_life = 80, endure_lift = 20, endure_alpha_max = 254, endure_fade_in = 20;
constexpr float ring_half = 150, ring_speed = -5;
constexpr int ring_shrink_ticks = 45;
constexpr int streak_ticks = 50, streak_life = 40;
constexpr float streak_speed = -4, streak_accel = 0.1f;

// SoulStrikeSim.js SOUL.
constexpr int soul_every = 11, soul_lead = 5, soul_max_hits = 7;
constexpr float soul_up = 10, soul_back = 3.5f, soul_bow = -2, soul_scale = 2.75f, soul_alpha = 254;
// Degrees between the souls' bows, by hit count.
constexpr float soul_steps[8]{0, 1, 180, 90, 60, 45, 30, 25};

float rad(float degrees) { return degrees * std::numbers::pi_v<float> / 180; }

} // namespace

float prim_alpha(int k, int life) {
    const int fade_start = life - life / 3;
    const auto rise = [](float alpha) {
        return std::min(float(endure_alpha_max) / float(endure_fade_in) * alpha, float(endure_alpha_max));
    };
    if (k < fade_start) return rise(float(k));
    return std::max(rise(float(fade_start)) * float(life - k) / float(life - fade_start), 0.0f);
}

float ring_half_size(int k) {
    const int n = std::min(k, ring_shrink_ticks);
    const float accel = -ring_speed / float(ring_shrink_ticks);
    return ring_half + ring_speed * float(n) + accel * float(n) * float(n + 1) / 2;
}

std::optional<Sample> ring_at(double age) {
    const int k = int(std::floor(age));
    if (k < 0 || k >= endure_life) return std::nullopt;
    const float size = ring_half_size(k) * 2;
    return Sample{0, -float(endure_lift), size, size, prim_alpha(k, endure_life), 0};
}

std::vector<EndureStreak> plan_streaks(const std::function<double()>& random) {
    const auto r = [&](int k) { return int(std::floor(random() * k)); };
    std::vector<EndureStreak> streaks;
    for (int spawn = 0; spawn < streak_ticks; ++spawn) {
        EndureStreak streak;
        streak.spawn = spawn;
        streak.angle = r(360);
        streak.dist = 100 + r(40);
        streak.half_width = float(60 + r(100)) / 100;
        streak.half_length = 30 + r(20);
        if (spawn + streak_life <= endure_life + 1) streaks.push_back(streak);
    }
    return streaks;
}

float streak_slide(int k) {
    return -(streak_speed * float(k) + streak_accel * float(k) * float(k + 1) / 2);
}

std::optional<Sample> streak_at(const EndureStreak& streak, double age) {
    const int k = int(std::floor(age));
    if (k < 0 || k >= streak_life) return std::nullopt;
    const float dist = float(streak.dist) - streak_slide(k);
    const float a = rad(float(streak.angle));
    return Sample{std::sin(a) * dist, -std::cos(a) * dist - float(endure_lift), streak.half_width * 2,
                  float(streak.half_length * 2), prim_alpha(k, streak_life), float(streak.angle)};
}

std::vector<Soul> plan_souls(int hits) {
    if (hits < 1 || hits > soul_max_hits) return {};
    const float base = hits == 1 ? 0.0f : -90.0f;
    std::vector<Soul> out;
    for (int k = 1; k <= hits; ++k) out.push_back({soul_every * k - soul_lead, float(k) * soul_steps[hits] + base});
    return out;
}

std::array<float, 3> soul_at(const Soul& soul, std::array<float, 2> dir, float distance, int n) {
    const float life = float(soul_life), fn = float(n);
    const float speed = distance / life;
    const float back_step = 2 * soul_back / life;
    const float bow_step = -2 * soul_bow / life;
    // Along the line: the speed, less a back-off that falls each tick.
    const float along = fn * speed - (soul_back * fn - back_step * fn * (fn + 1) / 2);
    // Across it: the sum of a step that rises each tick.
    const float across = soul_bow * fn + bow_step * fn * (fn - 1) / 2;
    const float a = rad(soul.bow);
    const float side = across * std::sin(a);
    return {dir[0] * along + dir[1] * side, dir[1] * along - dir[0] * side, soul_up - across * std::cos(a)};
}

std::array<float, 2> trail_look(int i) {
    return {soul_alpha - soul_alpha / float(soul_trail) * float(i),
            soul_scale - soul_scale / float(soul_trail) * float(i) * 0.5f};
}

float soul_progress(const std::array<float, 3>& p, std::array<float, 2> dir, float distance, int n) {
    if (distance == 0) return std::min(1.0f, float(n) / float(soul_life));
    return std::min(1.0f, std::max(0.0f, (p[0] * dir[0] + p[1] * dir[1]) / distance));
}

std::vector<std::string> talk_table(std::string_view text) {
    // ('\n' + data).replace(/\n(\/\/[^\n]+)/g, ''), then split('\t').
    std::string content = "\n" + std::string(text);
    std::string kept;
    for (std::size_t i = 0; i < content.size();) {
        if (content[i] == '\n' && content.compare(i + 1, 2, "//") == 0 && i + 3 < content.size() && content[i + 3] != '\n') {
            const auto end = content.find('\n', i + 1);
            i = end == std::string::npos ? content.size() : end;
            continue;
        }
        kept += content[i++];
    }
    std::vector<std::string> pieces;
    std::size_t from = 0;
    while (true) {
        const auto tab = kept.find('\t', from);
        std::string piece = kept.substr(from, tab == std::string::npos ? std::string::npos : tab - from);
        const auto first = piece.find_first_not_of(" \t\r\n\f\v");
        const auto last = piece.find_last_not_of(" \t\r\n\f\v");
        pieces.push_back(first == std::string::npos ? std::string{} : piece.substr(first, last - first + 1));
        if (tab == std::string::npos) break;
        from = tab + 1;
    }
    // The loop hands each piece over when the next one starts: the last never is.
    pieces.pop_back();
    return pieces;
}

} // namespace track_fx

namespace {

// The twRO tables are Big5 (code page 950); roBrowserLegacy decodes them with
// the user charpage (TableLoader.js useCharPage).
std::string from_big5(std::string_view bytes) {
#ifdef _WIN32
    if (bytes.empty()) return {};
    const int wide_n = MultiByteToWideChar(950, 0, bytes.data(), int(bytes.size()), nullptr, 0);
    if (wide_n <= 0) return std::string(bytes);
    std::wstring wide(std::size_t(wide_n), L'\0');
    MultiByteToWideChar(950, 0, bytes.data(), int(bytes.size()), wide.data(), wide_n);
    const int n = WideCharToMultiByte(CP_UTF8, 0, wide.data(), wide_n, nullptr, 0, nullptr, nullptr);
    if (n <= 0) return std::string(bytes); // review full R5: as the first call's failure, not ""
    std::string out(std::size_t(n), '\0');
    WideCharToMultiByte(CP_UTF8, 0, wide.data(), wide_n, out.data(), n, nullptr, nullptr);
    return out;
#else
    return std::string(bytes); // 推論: other systems would need iconv; not built here
#endif
}

std::pair<std::string, std::string> split_arg(const std::string& arg) {
    const auto bar = arg.find('|');
    if (bar == std::string::npos) return {arg, {}};
    return {arg.substr(0, bar), arg.substr(bar + 1)};
}

} // namespace

bool TrackEffects::handles(std::string_view func) {
    return func == "Endure" || func == "SoulStrike" || func == "Talk";
}

std::string TrackEffects::start(const ro::EffectRow& row, const Start& start) {
    const auto random = [this] { return std::uniform_real_distribution<double>(0, 1)(random_); };
    if (row.func == "Endure") {
        // EndureEffect.js: the ring row and, from the FUNC row, one streak a
        // tick (spamEffect at startTick + spawn ticks), all on the caster.
        Play play;
        play.kind = Play::Kind::endure;
        play.unit = row.attached ? start.unit : 0;
        play.anchor = start.at;
        play.start_ms = start.now_ms;
        const auto [ring, streak] = split_arg(row.func_arg);
        play.texture = "data/texture/" + ring;
        play.streak_texture = "data/texture/" + streak;
        play.streaks = track_fx::plan_streaks(random);
        const auto count = play.streaks.size();
        plays_.push_back(std::move(play));
        return "Endure x" + std::to_string(count);
    }
    if (row.func == "SoulStrike") {
        // SoulStrikeEffect.js: from the effect's position to otherPosition
        // (the position itself without one); a soul per hit (1-7).
        Play play;
        play.kind = Play::Kind::soul;
        play.anchor = start.at;
        play.start_ms = start.now_ms;
        const auto [sprite, wav] = split_arg(row.func_arg);
        play.sprite = "data/sprite/이팩트/" + sprite;
        play.souls = track_fx::plan_souls(start.hits);
        // soulAim: direction and distance on the map, units; rise in height.
        const Vec3 to = start.other.value_or(start.at);
        const float dx = to[0] - start.at[0], dy = to[2] - start.at[2];
        play.distance = std::hypot(dx, dy);
        play.dir = play.distance > 0 ? std::array<float, 2>{dx / play.distance, dy / play.distance}
                                     : std::array<float, 2>{0, 1};
        play.rise = to[1] - start.at[1];
        if (!wav.empty()) {
            // The wav of each soul's head row, as that row starts.
            for (const auto& soul : play.souls) {
                sounds_.push_back({wav + ".wav", start.now_ms + soul.spawn * track_fx::tick_ms, start.at[0], start.at[2]});
            }
        }
        const auto count = play.souls.size();
        const auto distance = std::lround(play.distance);
        if (count) plays_.push_back(std::move(play));
        return "SoulStrike x" + std::to_string(count) + " (" + std::to_string(distance) + " units)";
    }
    if (row.func == "Talk") {
        // EffectTable.js 295 / 296: only when ownerAID is the hero.
        if (!start.hero) return "Talk (not the hero)";
        auto found = tables_.find(row.func_arg);
        if (found == tables_.end()) {
            std::vector<std::string> lines;
            if (read_file) {
                if (const auto text = read_file(row.func_arg)) lines = track_fx::talk_table(from_big5(*text));
            }
            found = tables_.emplace(row.func_arg, std::move(lines)).first;
        }
        const auto& lines = found->second;
        if (lines.empty()) return "Talk: " + row.func_arg + " has no lines";
        // getRandomJoke: Math.round(Math.random() * (length - 1)).
        const auto index = std::size_t(std::lround(random() * double(lines.size() - 1)));
        if (lines[index].empty()) return "Talk: empty line";
        lines_.push_back(lines[index]);
        quiet_until_ms_ = start.now_ms + 2000;
        return "Talk " + std::to_string(index) + ": " + lines[index];
    }
    return {};
}

void TrackEffects::draw(double now_ms, const std::function<std::optional<Vec3>(std::uint32_t)>& feet,
                        const std::function<void(const Quad&)>& emit) {
    std::vector<Play> kept;
    for (auto& play : plays_) {
        if (play.unit) {
            const auto at = feet(play.unit);
            if (!at) continue; // the owner left
            play.anchor = *at;
        }
        const double ticks = (now_ms - play.start_ms) / track_fx::tick_ms; // ThreeDEffect.js trackAge
        bool alive = false;
        if (play.kind == Play::Kind::endure) {
            alive = ticks < 81;
            if (const auto ring = track_fx::ring_at(ticks)) {
                emit({play.anchor, play.texture, {}, ring->offset_x, ring->offset_y, ring->size_x, ring->size_y,
                      ring->angle, ring->alpha / 255});
            }
            for (const auto& streak : play.streaks) {
                if (const auto s = track_fx::streak_at(streak, ticks - streak.spawn)) {
                    emit({play.anchor, play.streak_texture, {}, s->offset_x, s->offset_y, s->size_x, s->size_y, s->angle,
                          s->alpha / 255});
                }
            }
        } else {
            for (const auto& soul : play.souls) {
                const double age = ticks - soul.spawn;
                if (age < track_fx::soul_life + 1) alive = true;
                const int k = int(std::floor(age));
                for (int i = 0; i < track_fx::soul_trail; ++i) {
                    // The client updates before it draws: k + 1 updates; the trail lags i of them.
                    const int n = k + 1 - i;
                    if (k < 0 || k >= track_fx::soul_life || n < 1) continue;
                    const auto p = track_fx::soul_at(soul, play.dir, play.distance, n);
                    const auto look = track_fx::trail_look(i);
                    const float up = p[2] + play.rise * track_fx::soul_progress(p, play.dir, play.distance, n);
                    emit({{play.anchor[0] + p[0], play.anchor[1] + up, play.anchor[2] + p[1]}, {}, play.sprite, 0, 0,
                          look[1] * 100, look[1] * 100, 0, look[0] / 255});
                }
            }
        }
        if (alive) kept.push_back(std::move(play));
    }
    plays_ = std::move(kept);
}

std::array<std::array<float, 2>, 4> TrackEffects::corners(const Quad& quad, float units_per_pixel, int w, int h,
                                                          int origin_x, int origin_y) {
    // ThreeDEffect.js / SpriteRenderer.vs: the quad (a sprite frame: its
    // pixels times size / 100 around its origin) turned by the angle, then
    // moved by the offset (pixels, y down).
    float left = -quad.size_x / 2, right = quad.size_x / 2, top = quad.size_y / 2, bottom = -quad.size_y / 2;
    if (w > 0 && h > 0) {
        const float kx = quad.size_x / 100, ky = quad.size_y / 100;
        left = -float(origin_x) * kx;
        right = float(w - origin_x) * kx;
        top = float(origin_y) * ky;
        bottom = -float(h - origin_y) * ky;
    }
    const float turn = -quad.angle * std::numbers::pi_v<float> / 180;
    const float c = std::cos(turn), s = std::sin(turn);
    const std::array<std::array<float, 2>, 4> box{{{left, top}, {right, top}, {left, bottom}, {right, bottom}}};
    std::array<std::array<float, 2>, 4> out{};
    for (std::size_t i = 0; i < 4; ++i) {
        out[i] = {(box[i][0] * c - box[i][1] * s + quad.offset_x) * units_per_pixel,
                  (box[i][0] * s + box[i][1] * c - quad.offset_y) * units_per_pixel};
    }
    return out;
}
