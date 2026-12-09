#include "effects/body_effects.hpp"

#include "render/gl.hpp"
#include "world/second_body.hpp"

#include <algorithm>
#include <cmath>
#include <iostream>
#include <numbers>
#include <stdexcept>

using namespace gl;

namespace {

constexpr double tick_ms = 1000.0 / 60; // a client tick (EffectPrimSim.js PRIM_TICK_MS)
constexpr float deg = std::numbers::pi_v<float> / 180;
using Rgba = std::array<float, 4>;
constexpr Rgba white{1, 1, 1, 1};

// The cast-time rows (339_beforecast, 805) end with the cast; --effect-test
// plays them with no cast, so they end after this instead (this project's
// own number, as in func_effects.cpp).
constexpr double test_cast_ms = 2000;

const char* vertex_source = R"(#version 330 core
layout(location = 0) in vec3 a_position;
layout(location = 1) in vec2 a_uv;
uniform mat4 u_projection;
out vec2 v_uv;
void main() {
    v_uv = a_uv;
    gl_Position = u_projection * vec4(a_position, 1.0);
}
)";

const char* fragment_source = R"(#version 330 core
in vec2 v_uv;
uniform sampler2D u_texture;
uniform vec4 u_color;
out vec4 frag_color;
void main() {
    vec4 texel = texture(u_texture, v_uv) * u_color;
    if (texel.a <= 0.0) discard;
    frag_color = texel;
}
)";

GLuint compile(GLenum type, const char* source) {
    const auto shader = glCreateShader(type);
    glShaderSource(shader, 1, &source, nullptr);
    glCompileShader(shader);
    GLint ok = 0;
    glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
    if (!ok) {
        char log[2048];
        glGetShaderInfoLog(shader, sizeof log, nullptr, log);
        glDeleteShader(shader); // review client#35: do not leak the failed shader
        throw std::runtime_error(std::string("body effect shader: ") + log);
    }
    return shader;
}

// The body colour the way main.cpp apply_tint maps it (0.35 + 0.65 tint),
// for copies drawn in the body's colour.
Rgba mapped(const Rgba& tint, float alpha) {
    return {0.35f + 0.65f * tint[0], 0.35f + 0.65f * tint[1], 0.35f + 0.65f * tint[2], alpha};
}

bool is_turn(std::string_view key) {
    return key == "122" || key == "501" || key == "775" || key == "ef_moonslasher" || key == "ef_windmill";
}

} // namespace

BodyEffects::~BodyEffects() {
    if (texture_) glDeleteTextures(1, &texture_);
    if (vbo_) glDeleteBuffers(1, &vbo_);
    if (vao_) glDeleteVertexArrays(1, &vao_);
    if (program_) glDeleteProgram(program_);
}

double BodyEffects::spawn(std::string_view arg, std::uint32_t unit, std::uint32_t other, double duration_ms,
                          double now_ms) {
    std::string key(arg.substr(0, arg.find('|')));
    const bool on_other = arg.find("|other") != std::string_view::npos;
    const auto target = on_other ? other : unit;
    if (!target) return -1;
    if (is_turn(key)) {
        // EffectTable.js 122: two directions on; 501: 50 steps of 10 ms;
        // 775, ef_moonslasher, ef_windmill: 8 steps of 62.5 ms.
        turns_.push_back({target, key, now_ms, std::nullopt});
        return key == "122" ? 0 : 500;
    }
    if (key == "420" || key == "421" || key == "422" || key == "423") {
        // EffectSmallTransition / EffectBigTransition: xSize, ySize from the
        // current size to 2.5 / 7.5 over 300 ms; EffectSmall / EffectBig set
        // it at once. Entity.js xSize defaults to 5.
        const float to = key == "420" || key == "421" ? 2.5f : 7.5f;
        const bool transition = key == "420" || key == "422";
        sizes_[target] = {size(target, now_ms) * 5, to, now_ms, transition ? 300.0 : 0.0};
        return transition ? 300 : 0;
    }
    if (key == "166") {
        // EF_MAKEBLUR: _enableTrail (blur type 1) for duration, 2000 ms unset.
        auto& trail = trails_[target];
        const double length = duration_ms > 0 ? duration_ms : 2000;
        trail.until_ms = std::max(trail.until_ms, now_ms + length);
        return length;
    }
    plays_.push_back({target, on_other ? key + "|other" : key, now_ms, duration_ms, false});
    // How long each colour row runs (its last tick in EffectTable.js).
    if (key == "217") return on_other ? 400 : 900;
    if (key == "379") return 900;
    if (key == "366" || key == "885" || key == "399" || key == "ef_rush_windmill" || key == "ef_swing_dance") return 500;
    if (key == "377") return 400;
    if (key == "400") return 600;
    if (key == "380" || key == "403") return 1000;
    if (key == "402") return 800;
    if (key == "1111") return 300;
    return duration_ms > 0 ? duration_ms : test_cast_ms; // 339_beforecast, 805
}

void BodyEffects::spawn_marks(std::uint32_t unit, int effect, int frames, double now_ms) {
    if (unit) marks_.push_back({unit, effect, std::max(1, frames), now_ms});
}

BodyEffects::State BodyEffects::state(Play& play, bool casting, double age_ms) {
    // One EffectTable.js function per key; `t` is its tick argument (ms
    // since the effect started). A colour row that "returns false" without
    // setting a colour leaves _flashColor as it was (white here).
    State out;
    const double t = age_ms;
    const auto& key = play.key;
    std::uniform_real_distribution<float> any(0, 1);
    if (key == "217" || key == "379") {
        // 217 (owner row) / 379 EF_TRANSBLUEBODY: wait 500 ms for the drain
        // particles, then red and green (255 - (time + 50)) / 255 for 200 ms,
        // back from 5/255 to 1 over 200 ms. 379 adds the halo.
        // 217's second row ("217|other", on otherEntity) is below.
        const double wait = 500;
        if (t < wait) return out;
        const double time = t - wait;
        out.halo = key == "379";
        if (time < 200) {
            const float v = float((255 - (time + 50)) / 255);
            out.color = Rgba{v, v, 1, 1};
        } else if (time < 400) {
            const float start = 5.0f / 255;
            const float v = start + (1 - start) * float((time - 200) / 200);
            out.color = Rgba{v, v, 1, 1};
        } else {
            out.halo = false;
            out.done = true;
        }
        return out;
    }
    if (key == "217|other") {
        if (t < 200) {
            const float v = float((255 - (t + 50)) / 255);
            out.color = Rgba{v, v, 1, 1};
        } else if (t < 400) {
            const float start = 5.0f / 255;
            const float v = start + (1 - start) * float((t - 200) / 200);
            out.color = Rgba{v, v, 1, 1};
        } else {
            out.done = true;
        }
        return out;
    }
    if (key == "399") {
        // EF_BASH3D3 (Head Crush): halo; blue (255 - (tick + 50)) / 255 for
        // 200 ms, back from 5/255 to 1 over 300 ms.
        out.halo = true;
        if (t < 200) {
            out.color = Rgba{1, 1, float((255 - (t + 50)) / 255), 1};
        } else if (t < 500) {
            const float start = 5.0f / 255;
            out.color = Rgba{1, 1, start + (1 - start) * float((t - 200) / 300), 1};
        } else {
            out.halo = false;
            out.done = true;
        }
        return out;
    }
    if (key == "366" || key == "377" || key == "885" || key == "400") {
        // EF_BASH3D (366): halo and (255, 200, 200) from 150 to 450 ms, ends
        // after 500; EF_BASH3D2 (377): (255, 100, 100) from 50 to 350, ends
        // after 400; EF_BASH3D6 (885): (0.5, 0.5, 1) from 150 to 450, ends
        // after 500; EF_BASH3D4 (400): the halo alone from 150 to 500, ends
        // after 600.
        const double from = key == "377" ? 50 : 150;
        const double to = key == "377" ? 350 : key == "400" ? 500 : 450;
        const double end = key == "377" ? 400 : key == "400" ? 600 : 500;
        const bool on = t >= from && t <= to;
        out.halo = on;
        if (key != "400" && on) {
            out.color = key == "366"   ? Rgba{1, 0.78f, 0.78f, 1}
                        : key == "377" ? Rgba{1, 0.39f, 0.39f, 1}
                                       : Rgba{0.5f, 0.5f, 1, 1};
        }
        out.done = t > end;
        return out;
    }
    if (key == "380") {
        // EF_MAGICCRASHER: random colour at alpha 0.6 every frame from 500
        // to 1000 ms.
        if (t >= 1000) out.done = true;
        else if (t > 500) out.color = Rgba{any(random_), any(random_), any(random_), 0.6f};
        return out;
    }
    if (key == "403") {
        // EF_MAGICCRASHER2 (Mind Breaker): random colour every frame for
        // 1000 ms (alpha left as it was).
        if (t >= 1000) out.done = true;
        else out.color = Rgba{any(random_), any(random_), any(random_), 1};
        return out;
    }
    if (key == "339_beforecast" || key == "805") {
        // 339_beforecast (Spiral Pierce): green and blue sin(tick / 6 pi)
        // while casting; 805 EF_TETRACASTING: random colour, alpha
        // 0.5 + random / 2, while casting. Both end when the cast does.
        if (casting) play.seen_casting = true;
        const double fallback = play.duration_ms > 0 ? play.duration_ms : test_cast_ms;
        if (!casting && (play.seen_casting || t > fallback)) {
            out.done = true;
            return out;
        }
        if (key == "805") {
            out.color = Rgba{any(random_), any(random_), any(random_), 0.5f + any(random_) / 2};
        } else {
            const float s = float(std::sin(t / (6 * std::numbers::pi)));
            out.color = Rgba{1, s, s, 1};
        }
        return out;
    }
    if (key == "402") {
        // EF_PORTAL5: (1, 1, 0) at alpha 0.1 for 200 ms, then blue and alpha
        // back to 1 over 600 ms.
        if (t < 200) {
            out.color = Rgba{1, 1, 0, 0.1f};
        } else if (t < 800) {
            const float p = float((t - 200) / 600);
            out.color = Rgba{1, 1, p, 0.1f + 0.9f * p};
        } else {
            out.done = true;
        }
        return out;
    }
    if (key == "1111") {
        // Red with alpha tick / 100 (from 0), white again after 300 ms.
        if (t > 300) out.done = true;
        else out.color = Rgba{1, 0, 0, std::min(1.0f, float(t / 100))};
        return out;
    }
    if (key == "ef_rush_windmill" || key == "ef_swing_dance") {
        // For 500 ms, on even ms ticks: ef_rush_windmill white at alpha 0.4,
        // ef_swing_dance (1, 0.1, 0.5) at 0.4; white on odd ones.
        if (t >= 500) {
            out.done = true;
        } else if (std::int64_t(t) % 2 == 0) {
            out.color = key == "ef_swing_dance" ? Rgba{1, 0.1f, 0.5f, 0.4f} : Rgba{1, 1, 1, 0.4f};
        }
        return out;
    }
    out.done = true; // not a known key
    return out;
}

std::optional<std::array<float, 4>> BodyEffects::color(std::uint32_t unit, bool casting, double now_ms) {
    std::optional<Rgba> out;
    bool halo = false;
    std::erase_if(plays_, [&](Play& play) {
        const double age = now_ms - play.start_ms;
        if (play.unit != unit) return age > 60000; // never drawn: drop eventually
        if (age < 0) return false;
        const auto now = state(play, casting, age);
        if (now.color) {
            if (!out) out = white;
            for (int c = 0; c < 4; ++c) (*out)[std::size_t(c)] *= (*now.color)[std::size_t(c)];
        }
        halo = halo || now.halo;
        return now.done;
    });
    if (halo) halo_.insert(unit);
    else halo_.erase(unit);
    return out;
}

unsigned BodyEffects::turn(std::uint32_t unit, unsigned direction, double now_ms) {
    unsigned offset = 0;
    std::erase_if(turns_, [&](Turn& turn) {
        if (turn.unit != unit) return now_ms - turn.start_ms > 60000 && !turn.base;
        // The JS changes entity.direction itself: a new facing from the
        // server (or a walk) replaces it.
        if (!turn.base) turn.base = direction;
        if (*turn.base != direction) return true;
        const double age = now_ms - turn.start_ms;
        if (age < 0) return false;
        unsigned steps = 0;
        if (turn.key == "122") {
            steps = 2; // (direction + 2) % 8 once the delay is over
        } else if (turn.key == "501") {
            // floor(direction + delta) for delta 12, 18, 24 and 48 x 8/360:
            // only the last nine steps (i 41-49, 410-490 ms) turn one.
            steps = unsigned(std::clamp(int(age / 10) - 40, 0, 9));
        } else {
            steps = unsigned(std::min(8, int(age / 62.5) + 1)); // a whole turn round
            if (age > 500) return true;                         // back where it started
        }
        offset += steps;
        return false;
    });
    return offset % 8;
}

float BodyEffects::size(std::uint32_t unit, double now_ms) const {
    const auto it = sizes_.find(unit);
    if (it == sizes_.end()) return 1;
    const auto& s = it->second;
    const double p = s.duration_ms > 0 ? std::clamp((now_ms - s.start_ms) / s.duration_ms, 0.0, 1.0) : 1.0;
    return (s.from + (s.to - s.from) * float(p)) / 5;
}

BodyEffects::MarkState BodyEffects::marks(std::uint32_t unit, double now_ms) {
    // CasterMarks.js SCHEDULES.
    MarkState out;
    std::erase_if(marks_, [&](const Marks& mark) {
        const double age_ms = now_ms - mark.start_ms;
        if (age_ms < 0) return false;
        const int age = int(age_ms / tick_ms);
        if (age >= mark.frames) return true;
        if (mark.unit != unit) return false;
        if (mark.effect == 934) {
            // Nightmare Erasion: added body and glow copy two ticks out of four, ages 10-34.
            const bool on = age >= 10 && age <= 34 && age % 4 < 2;
            out.add = out.add || on;
            out.glow = out.glow || on;
        } else if (mark.effect == 2373) {
            // Shinkirou: split images all along, added body and glow copy to age 30.
            const bool on = age <= 30;
            out.add = out.add || on;
            out.glow = out.glow || on;
            out.split = age;
        } else if (mark.effect == 502) {
            // Spiral Pierce Max: glow copy to age 140, added body on even ticks.
            const bool on = age <= 140;
            out.add = out.add || (on && age % 2 == 0);
            out.glow = out.glow || on;
        }
        return false;
    });
    return out;
}

void BodyEffects::draw_before(std::uint32_t unit, const Sprite& sprite, const Mat4& projection, const Mat4& view,
                              double now_ms) {
    if (!unit) return;
    uploaded_ = nullptr; // a new picture this frame
    const auto& image = sprite.image;
    if (!image.image.width || !image.image.height) return;
    // EntityRender.js renderElement: the options its statuses add.
    const auto second = second_body::from_statuses(sprite.statuses, sprite.blur_test);
    // EntityRender.js renderSecondBody, 1) halo: white at 0.6, 1.15 times
    // larger, behind the body (zIndex - 100), no depth writes. On while an
    // effect row's _enableHalo is, or with OPT3 ASSUMPTIO.
    if (halo_.contains(unit) || second.halo) {
        draw({&image, sprite.feet, sprite.scale, 1.15f, 1.15f, 0, 0, Rgba{1, 1, 1, 0.6f}, false, -1}, projection, view);
    }
    // 2) after-images, while EF_MAKEBLUR's _enableTrail (blur type 1) or a
    // status's trail is on (second_body.cpp has each blur type's rules):
    // type 1 in the body's colour, 3, 4 and 5 white.
    auto it = trails_.find(unit);
    const bool row_trail = it != trails_.end() && now_ms < it->second.until_ms;
    if (!row_trail && !second.trail) {
        if (it != trails_.end()) trails_.erase(it);
    } else {
        auto& trail = trails_[unit];
        const int type = second.blur_type;
        const auto rule = second_body::rule(type);
        if (second_body::capture(type, sprite.walking, sprite.attacking, trail.snapshots.size(),
                                 now_ms - trail.last_ms)) {
            trail.snapshots.insert(trail.snapshots.begin(), {image, sprite.feet, sprite.scale, sprite.tint, now_ms});
            trail.last_ms = now_ms;
            if (trail.snapshots.size() > rule.max_shots) trail.snapshots.pop_back();
            if (trace) std::cerr << "after-image blur " << type << " unit " << unit << " (" << trail.snapshots.size() << ")\n";
        }
        for (std::size_t i = 0; i < trail.snapshots.size(); ++i) {
            const auto& shot = trail.snapshots[i];
            const auto alpha = second_body::alpha(type, now_ms - shot.at_ms);
            if (!alpha || *alpha <= 0) continue;
            uploaded_ = nullptr;
            draw({&shot.image, shot.feet, shot.scale, 1, 1, 0, 0,
                  rule.white ? Rgba{1, 1, 1, *alpha} : mapped(shot.tint, *alpha), false, -1.0f - float(i)},
                 projection, view);
        }
        uploaded_ = nullptr;
    }
    // status-fx: Kagemusya's grey copies (one a tick, 5 behind) and Warg
    // Dash's pale blue ones (one in 10 ticks), after rustnarok-client
    // src/actor.rs leave_ghost (line 2980) and src/draw.rs (line 1041):
    // each the frame drawn when it was left, fading out (second_body.cpp).
    const auto kinds = second_body::ghosts(sprite.statuses);
    if (kinds.empty() && !ghosts_.contains(unit)) {
        // nothing on, nothing left
    } else {
        auto& ghosts = ghosts_[unit];
        for (const auto kind : kinds) {
            const double every = double(second_body::ghost_rule(kind).every_ticks) * 16; // rustnarok TICK 16 ms
            auto [clock, fresh] = ghosts.clock.try_emplace(kind, now_ms);
            if (fresh || now_ms - clock->second >= every) {
                // actor.rs step_blur (line 2909): whole ticks from the status's start.
                if (!fresh) clock->second += std::floor((now_ms - clock->second) / every) * every;
                const auto offset = second_body::ghost_offset(kind, sprite.direction);
                ghosts.copies.push_back({image, {sprite.feet[0] + offset[0], sprite.feet[1], sprite.feet[2] + offset[1]},
                                         sprite.scale, kind, now_ms});
            }
        }
        for (auto it = ghosts.clock.begin(); it != ghosts.clock.end();) {
            if (std::ranges::find(kinds, it->first) == kinds.end()) it = ghosts.clock.erase(it);
            else ++it;
        }
        std::erase_if(ghosts.copies, [&](const auto& copy) { return !second_body::ghost_alpha(copy.kind, now_ms - copy.at_ms); });
        for (std::size_t i = ghosts.copies.size(); i-- > 0;) {
            const auto& copy = ghosts.copies[i];
            const auto alpha = second_body::ghost_alpha(copy.kind, now_ms - copy.at_ms);
            const auto tint = second_body::ghost_rule(copy.kind).tint;
            uploaded_ = nullptr;
            draw({&copy.image, copy.feet, copy.scale, 1, 1, 0, 0, Rgba{tint[0], tint[1], tint[2], *alpha}, false,
                  -1.0f - float(ghosts.copies.size() - i)},
                 projection, view);
        }
        uploaded_ = nullptr;
        if (ghosts.copies.empty() && kinds.empty()) ghosts_.erase(unit);
    }
    // CasterMarks.js / EntityRender.js renderCasterMarks.
    const auto mark = marks(unit, now_ms);
    if (mark.glow) {
        // Glow copy: in the body's colour, added, 1.5 sin(c) + 5 pixels larger
        // on every side, c counting draws (60 a second) and wrapping after 180.
        const float c = float(std::int64_t(now_ms / tick_ms) % 181);
        const float pad = 1.5f * std::sin(c * deg) + 5;
        draw({&image, sprite.feet, sprite.scale, 1 + 2 * pad / float(image.image.width),
              1 + 2 * pad / float(image.image.height), 0, 0, mapped(sprite.tint, sprite.tint[3]), true, 0},
             projection, view);
    }
    if (mark.split >= 0) {
        // Split images: four white copies shifted right, left, down and up by
        // age x 5% of the body's height, alpha (30 - age) x 5 / 255. The
        // body's height is taken as the sprite's height above its feet
        // (inference: EntityRender.js uses the body layer's height).
        const float alpha = float(std::max(0, (30 - mark.split) * 5)) / 255;
        if (alpha > 0) {
            const float height = image.origin_y > 0 ? float(image.origin_y) : 100;
            const float shift = float(mark.split) * 0.05f * height;
            const float dx[4]{shift, -shift, 0, 0}, dy[4]{0, 0, shift, -shift};
            for (int k = 0; k < 4; ++k) {
                draw({&image, sprite.feet, sprite.scale, 1, 1, dx[k], dy[k], Rgba{1, 1, 1, alpha}, false, 0},
                     projection, view);
            }
        }
    }
}

bool BodyEffects::draw_added(std::uint32_t unit, const Sprite& sprite, const Mat4& projection, const Mat4& view,
                             double now_ms) {
    if (!unit || !marks(unit, now_ms).add) return false;
    uploaded_ = nullptr; // the tinted picture, not the one draw_before sent
    draw({&sprite.image, sprite.feet, sprite.scale, 1, 1, 0, 0, sprite.tint, true, 0}, projection, view);
    return true;
}

std::vector<std::pair<std::uint32_t, std::string>> BodyEffects::track(const std::vector<Unit>& units, int aura) {
    std::vector<std::pair<std::uint32_t, std::string>> start;
    std::set<std::uint32_t> seen;
    for (const auto& unit : units) {
        seen.insert(unit.id);
        // EntityAura.js load: clevel >= 99 (defaultLv), /aura preference > 0,
        // visible; Entity.js removes it from a non-player that dies.
        const bool aura_on = aura > 0 && unit.level >= 99 && unit.visible && !unit.dead;
        if (aura_on && !auras_.contains(unit.id)) {
            auras_[unit.id] = aura;
            if (aura >= 2) {
                start.emplace_back(unit.id, "200");
                start.emplace_back(unit.id, "201");
            }
            start.emplace_back(unit.id, "202");
        } else if (!aura_on) {
            auras_.erase(unit.id);
        } else if (auras_[unit.id] != aura) {
            // review client#39: EntityAura.js load (lastAuraState): /aura
            // changed between 1 and 2 -> remove the aura now (the effect
            // loop drops it this frame) and load it again on the next call.
            auras_.erase(unit.id);
        }
        // Entity.js updateWarlockSpheres: temporary_warlock_sphere while any
        // of EFST_SUMMON1..5 is on the unit.
        if (unit.spheres > 0) {
            if (!spheres_.contains(unit.id)) start.emplace_back(unit.id, "temporary_warlock_sphere");
            spheres_[unit.id] = unit.spheres;
        } else {
            spheres_.erase(unit.id);
        }
    }
    std::erase_if(auras_, [&](const auto& entry) { return !seen.contains(entry.first); });
    std::erase_if(spheres_, [&](const auto& entry) { return !seen.contains(entry.first); });
    return start;
}

bool BodyEffects::tracked(std::uint32_t unit, std::uint32_t status) const {
    if (status == aura_status) return auras_.contains(unit);
    if (status == sphere_status) return spheres_.contains(unit);
    return false;
}

int BodyEffects::spheres(std::uint32_t unit) const {
    const auto it = spheres_.find(unit);
    return it == spheres_.end() ? 0 : it->second;
}

void BodyEffects::ensure_program() {
    if (program_) return;
    // review client#35: build into a local; on failure free the shaders and the
    // program and leave program_ at 0 instead of caching a broken program.
    const auto vs = compile(GL_VERTEX_SHADER, vertex_source);
    GLuint fs = 0;
    try {
        fs = compile(GL_FRAGMENT_SHADER, fragment_source);
    } catch (...) {
        glDeleteShader(vs);
        throw;
    }
    const auto program = glCreateProgram();
    glAttachShader(program, vs);
    glAttachShader(program, fs);
    glLinkProgram(program);
    glDeleteShader(vs);
    glDeleteShader(fs);
    GLint ok = 0;
    glGetProgramiv(program, GL_LINK_STATUS, &ok);
    if (!ok) {
        char log[2048];
        glGetProgramInfoLog(program, sizeof log, nullptr, log);
        glDeleteProgram(program);
        throw std::runtime_error(std::string("body effect shader link failed: ") + log);
    }
    program_ = program;
    u_projection_ = glGetUniformLocation(program_, "u_projection");
    u_color_ = glGetUniformLocation(program_, "u_color");
    u_texture_ = glGetUniformLocation(program_, "u_texture");
    glGenVertexArrays(1, &vao_);
    glBindVertexArray(vao_);
    glGenBuffers(1, &vbo_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glVertexAttribPointer(0, 3, GL_FLOAT, GL_FALSE, 5 * sizeof(float), nullptr);
    glEnableVertexAttribArray(0);
    glVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 5 * sizeof(float), reinterpret_cast<const void*>(3 * sizeof(float)));
    glEnableVertexAttribArray(1);
    glGenTextures(1, &texture_);
}

void BodyEffects::draw(const Quad& quad, const Mat4& projection, const Mat4& view) {
    const auto& image = *quad.image;
    if (!image.image.width || !image.image.height || quad.color[3] <= 0) return;
    ensure_program();
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_);
    if (uploaded_ != quad.image) {
        glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, GLsizei(image.image.width), GLsizei(image.image.height), 0, GL_RGBA,
                     GL_UNSIGNED_BYTE, image.image.pixels.data());
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
        uploaded_ = quad.image;
    }
    // MapRenderer::billboard's quad in eye space (5 units toward the camera),
    // grown about the sprite's middle and shifted in sprite pixels.
    const auto eye = transform(view, {quad.feet[0], quad.feet[1], quad.feet[2], 1});
    const float s = quad.scale;
    float left = eye[0] - float(image.origin_x) * s, right = eye[0] + float(image.image.width - image.origin_x) * s;
    float top = eye[1] + float(image.origin_y) * s, bottom = eye[1] - float(image.image.height - image.origin_y) * s;
    const float cx = (left + right) / 2, cy = (top + bottom) / 2;
    const float hx = (right - left) / 2 * quad.grow_x, hy = (top - bottom) / 2 * quad.grow_y;
    left = cx - hx + quad.shift_x * s;
    right = cx + hx + quad.shift_x * s;
    top = cy + hy - quad.shift_y * s;
    bottom = cy - hy - quad.shift_y * s;
    const float z = eye[2] + 5.0f + quad.depth;
    const float vertices[]{left, top,    z, 0, 0, right, top,    z, 1, 0, left,  bottom, z, 0, 1,
                           right, top,   z, 1, 0, right, bottom, z, 1, 1, left,  bottom, z, 0, 1};
    glUseProgram(program_);
    glBindVertexArray(vao_);
    glBindBuffer(GL_ARRAY_BUFFER, vbo_);
    glBufferData(GL_ARRAY_BUFFER, sizeof vertices, vertices, GL_DYNAMIC_DRAW);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniform4f(u_color_, quad.color[0], quad.color[1], quad.color[2], quad.color[3]);
    glUniform1i(u_texture_, 0);
    glEnable(GL_BLEND);
    gl::glBlendFuncSeparate(GL_SRC_ALPHA, quad.additive ? GL_ONE : GL_ONE_MINUS_SRC_ALPHA, GL_ZERO, GL_ONE);
    glDepthMask(GL_FALSE);
    glDrawArrays(GL_TRIANGLES, 0, 6);
    glDepthMask(GL_TRUE);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
}
