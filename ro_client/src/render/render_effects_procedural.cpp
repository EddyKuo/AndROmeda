// fx-proc: the hooks of the effects drawn in code (fx_procedural.hpp) into
// the effect loop (render_effects.cpp) and the units' drawing
// (render_world.cpp draw_doll).
#include "app/client_app.hpp"

#include "render/gl.hpp"

#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <iostream>
#include <map>
#include <numbers>
#include <tuple>

namespace client {

namespace {
// Corners of a camera-facing square (rustnarok-client src/fx/prims/soul.rs
// Soul::corners, line 378: side = half x 7 px at 225, 315, 45, 135 degrees,
// y down) in eye space for MapRenderer::draw_effect: (0,0), (1,0), (0,1), (1,1).
std::array<std::array<float, 2>, 4> square_corners(float half) {
    // 7 px a unit at 35 px a cell is one world unit for each `half`.
    const float side = half * 7 * sprite_scale;
    const float h = side * std::numbers::sqrt2_v<float> / 2;
    return {{{-h, h}, {h, h}, {-h, -h}, {h, -h}}};
}
} // namespace

namespace {
// A ground skill unit standing now (ZC_SKILL_ENTRY till ZC_SKILL_DISAPPEAR).
const ro::protocol::SkillUnit* skill_unit_of(const Online& online, std::uint32_t id) {
    const auto found = online.skill_units.find(id);
    return found == online.skill_units.end() ? nullptr : &found->second;
}
} // namespace

bool ClientApp::start_procedural_effect(const EffectEvent& event, double now_ms) {
    const int id = std::atoi(event.id.c_str());
    if (!ProceduralFx::handles(id)) return false;
    // status-fx: a status's loop row from appearance_db (rustnarok's own
    // `status` rows, build_appearance.py --status-effect-extra) that
    // take_procedural_statuses already starts in code: one start, not two.
    if (event.endless && event.status) {
        const auto drawn = fx_proc::status_effects(event.status);
        if (std::ranges::find(drawn, id) != drawn.end()) return true; // drawn by take_procedural_statuses
    }
    std::uint32_t unit = event.unit;
    unsigned direction = hero.direction;
    float x = float((event.cell.x + 0.5) * cell_size), z = float((event.cell.y + 0.5) * cell_size);
    if (unit) {
        // fx-rest: offline, --effect-test and --effect-sweep play on the hero's
        // stand-in ID (offline_hero.hpp, the same as procedural_hero) since
        // fx-func; without this nothing drawn here started offline.
        const auto* body = online ? online->unit_body(unit, hero) : unit == procedural_hero ? &hero : nullptr;
        const auto* ground = online && !body ? skill_unit_of(*online, unit) : nullptr;
        if (!body && !ground) return false;
        if (body) {
            x = float(body->x);
            z = float(body->z);
            direction = body->direction;
        } else {
            // A ground unit's effect (skill_units rows, rn effects.rs line
            // 5450): on its cell for as long as the unit stands.
            x = float((ground->at.x + 0.5) * cell_size);
            z = float((ground->at.y + 0.5) * cell_size);
        }
    } else if (!online) {
        unit = procedural_hero; // --effect-test / --effect-sweep play on the hero
        x = float(hero.x);
        z = float(hero.z);
    }
    if (event.spot) {
        x = (*event.spot)[0];
        z = (*event.spot)[1];
    }
    const float y = world.map->altitude.height_at(x, z).value_or(0);
    // actor.rs rot_of: 0 south, turning west, 45 a direction.
    const float facing = float((360 - int(direction % 8) * 45) % 360);
    // EffectManager otherAID: the effect's other unit (a skill's target).
    std::optional<Vec3> target;
    if (event.other && online) {
        if (const auto* other = online->unit_body(event.other, hero)) {
            const float tx = float(other->x), tz = float(other->z);
            target = Vec3{tx, world.map->altitude.height_at(tx, tz).value_or(0), tz};
        }
    }
    // ...or the cell it is aimed at (EffectEvent::aim, a ground skill's cell).
    if (!target && event.aim) {
        const float tx = float((event.aim->x + 0.5) * cell_size), tz = float((event.aim->y + 0.5) * cell_size);
        target = Vec3{tx, world.map->altitude.height_at(tx, tz).value_or(0), tz};
    }
    // fx-rest: the status that played it (Target::Status); offline tests
    // stand for one, so that the status-only effects (744) show.
    const std::uint32_t status = online ? event.status : fx_proc::status_test;
    fx_proc::Start start{id, unit, {x, y, z}, now_ms, facing, target, status};
    // fx-rest: the sprites' frame counts, for the cards that end with them.
    start.frames = [this](const std::string& sprite, int action) {
        auto* art = effect_sprite(sprite);
        if (!art || std::size_t(action) >= art->animation.actions.size()) return 0;
        return int(art->animation.actions[std::size_t(action)].frames.size());
    };
    procedural_fx.start(start);
    if (options.trace) std::cerr << "effect " << event.id << ": drawn in code (fx-proc)\n";
    return true;
}

void ClientApp::take_procedural_statuses(std::vector<EffectEvent>& events, double now_ms) {
    // fx-rest: rustnarok-client src/game.rs (lines 2413-2470): a status
    // coming on plays its effects on the unit (effects.txt `status` rows),
    // going off ends what it kept up (effects.rs forget_status, line 6361).
    if (!online) return;
    for (const auto& change : online->status_changes) {
        if (!change.on) {
            procedural_fx.forget_status(change.unit, change.status, now_ms);
            continue;
        }
        for (const int id : fx_proc::status_effects(change.status)) {
            EffectEvent event{std::to_string(id), change.unit};
            event.status = change.status;
            events.push_back(std::move(event));
        }
    }
    online->status_changes.clear();
}

void ClientApp::draw_procedural_effects(double now_ms) {
    const auto position_of = [&](std::uint32_t unit) -> std::optional<Vec3> {
        float x = 0, z = 0;
        if (unit == procedural_hero) {
            x = float(hero.x);
            z = float(hero.z);
        } else {
            const auto* body = online ? online->unit_body(unit, hero) : nullptr;
            if (body) {
                x = float(body->x);
                z = float(body->z);
            } else if (const auto* ground = online ? skill_unit_of(*online, unit) : nullptr) {
                x = float((ground->at.x + 0.5) * cell_size);
                z = float((ground->at.y + 0.5) * cell_size);
            } else {
                return std::nullopt;
            }
        }
        return Vec3{x, world.map->altitude.height_at(x, z).value_or(0), z};
    };
    procedural_fx.advance(now_ms, position_of);
    // The camera's right on the ground: the view matrix's first row.
    std::array<float, 2> right{camera.view[0], camera.view[8]};
    const float length = std::hypot(right[0], right[1]);
    if (length > 0) right = {right[0] / length, right[1] / length};
    // rustnarok's yaw: the camera's turn about Y, from its right vector.
    const float yaw = std::atan2(right[1], right[0]) * 180 / std::numbers::pi_v<float>;
    const auto meshes = procedural_fx.meshes(now_ms, position_of);
    const auto squares = procedural_fx.squares(position_of, right, now_ms, yaw);
    // fx-rest: two passes, the depth-tested shapes first, then those
    // rustnarok draws over everything with no depth test (on_top).
    for (const bool top : {false, true}) {
        if (top) glDisable(GL_DEPTH_TEST);
        // Walls: no depth writes; added on (D3D ONE) or blended.
        for (const auto& mesh : meshes) {
            if (mesh.on_top != top || mesh.corners.empty() || mesh.color[3] <= 0) continue;
            if (mesh.colors.empty()) {
                world.renderer->draw_effect_triangles(camera.projection, camera.view, mesh.texture, mesh.corners,
                                                      mesh.color, mesh.additive ? 2 : 0);
            } else {
                world.renderer->draw_effect_triangles(camera.projection, camera.view, mesh.texture, mesh.corners,
                                                      mesh.colors, mesh.color, mesh.additive ? 2 : 0);
            }
        }
        for (const auto& square : squares) {
            if (square.on_top != top) continue;
            world.renderer->draw_effect(camera.projection, camera.view, square.at, square.texture,
                                        square.corners ? *square.corners : square_corners(square.half), square.color,
                                        5, square.additive ? 2 : 6);
        }
        draw_procedural_sprites(now_ms, right, yaw, top);
        if (top) glEnable(GL_DEPTH_TEST);
    }
}

void ClientApp::draw_procedural_sprites(double now_ms, std::array<float, 2> right, float yaw, bool on_top) {
    // Frames of effect sprites the fx_prims groups ask for (rustnarok
    // SpriteSet), drawn like the SPR effect rows (render_effects.cpp).
    const auto position_of = [&](std::uint32_t unit) -> std::optional<Vec3> {
        if (unit == procedural_hero) {
            return Vec3{float(hero.x), world.map->altitude.height_at(float(hero.x), float(hero.z)).value_or(0), float(hero.z)};
        }
        const auto* body = online ? online->unit_body(unit, hero) : nullptr;
        if (!body) {
            const auto* ground = online ? skill_unit_of(*online, unit) : nullptr;
            if (!ground) return std::nullopt;
            const float x = float((ground->at.x + 0.5) * cell_size), z = float((ground->at.y + 0.5) * cell_size);
            return Vec3{x, world.map->altitude.height_at(x, z).value_or(0), z};
        }
        return Vec3{float(body->x), world.map->altitude.height_at(float(body->x), float(body->z)).value_or(0), float(body->z)};
    };
    // fx-rest: frames composed with every ACT layer white and opaque, for
    // the draws whose colour takes the layers' place (SpriteDraw::plain).
    static std::map<std::tuple<const EffectArt*, std::size_t, std::size_t>, ro::RasterImage> plain_frames;
    for (const auto& draw : procedural_fx.sprites(position_of, now_ms, right, yaw)) {
        if (draw.on_top != on_top) continue;
        auto* art = effect_sprite(draw.sprite);
        if (!art || art->animation.actions.empty()) continue;
        const auto action = std::size_t(draw.action) % art->animation.actions.size();
        const auto& frames = art->animation.actions[action].frames;
        if (frames.empty()) continue;
        const auto frame = std::size_t(draw.frame) % frames.size();
        const ro::RasterImage* image = nullptr;
        if (draw.plain) {
            const auto key = std::tuple{static_cast<const EffectArt*>(art), action, frame};
            auto found = plain_frames.find(key);
            if (found == plain_frames.end()) {
                std::vector<ro::DrawCommand> commands;
                for (auto layer : frames[frame].layers) {
                    layer.tint = {255, 255, 255, 255};
                    commands.push_back({0, layer, layer.position.x, layer.position.y});
                }
                const auto* sprite = &art->sprite;
                found = plain_frames
                            .emplace(key, ro::rasterize(commands, [&](std::uint32_t) -> const ro::Sprite* { return sprite; }))
                            .first;
            }
            image = &found->second;
        } else {
            image = effect_frame(*art, action, frame);
        }
        if (!image) continue;
        body_glow::Copy copy{draw.additive, draw.color, draw.grow, {}, 1};
        copy.angle = draw.angle;
        copy.mirrored = draw.mirrored;
        body_glow_draw.draw(*image, draw.at, sprite_scale * draw.scale, {copy}, {1, 1, 1, 1}, camera.projection,
                            camera.view);
    }
}

void ClientApp::procedural_body_tint(std::uint32_t unit, ro::RasterImage& image, double now_ms) {
    if (!unit) return;
    const auto glow = procedural_fx.glow(unit, now_ms);
    // rustnarok-client src/draw.rs (line 1027): the part's colour times the tint.
    if (glow.tint) {
        for (auto& pixel : image.image.pixels) {
            for (int c = 0; c < 3; ++c) pixel[std::size_t(c)] = std::uint8_t(float(pixel[std::size_t(c)]) * (*glow.tint)[std::size_t(c)]);
        }
    }
    // fx-rest: src/draw.rs (lines 915-925): Camouflage's cloak multiplies the
    // parts' alpha (brawl.rs cloak_tint).
    if (glow.alpha) {
        for (auto& pixel : image.image.pixels) pixel[3] = std::uint8_t(float(pixel[3]) * *glow.alpha);
    }
}

bool ClientApp::draw_procedural_body(std::uint32_t unit, bool player, const ro::RasterImage& tinted, Vec3 feet,
                                     float scale, double now_ms) {
    if (!unit) return false;
    const auto glow = procedural_fx.glow(unit, now_ms);
    body_glow::Copy body{(glow.flags & body_glow::additive) != 0, {1, 1, 1, 1}, 0, {}, 1};
    bool changed = body.additive;
    // rustnarok-client src/draw.rs (lines 1010-1020): a player's landing falls
    // from the sky turning and fading in.
    if (player && (glow.flags & body_glow::drop)) {
        const auto f = glow.param;
        body.lift = body_glow::drop_lift(f);
        body.angle = body_glow::drop_spin(f);
        body.color[3] = body_glow::drop_alpha(f) / 255;
        changed = true;
    }
    // prims/body.rs Bodies::reshape: Down Kick's squash.
    if (glow.squash) {
        body.squash = *glow.squash;
        changed = true;
    }
    // fx-rest: src/draw.rs (line 969): GLOW_SWING turns every layer
    // (actor.rs swing_spin); a player's head and gear also run round a circle
    // (swing_offset), which the one composed image here cannot do.
    if (glow.flags & body_glow::swing) {
        body.angle = body_glow::swing_spin(glow.param);
        changed = true;
    }
    // fx-rest: src/draw.rs (lines 949-983): a shaking unit's edges each move
    // by pick(0, 2 range) - range sprite pixels a frame, 5 a player and 10 the
    // others (per part there, the whole image here).
    if (glow.shaking) {
        const int range = player ? 5 : 10;
        for (auto& edge : body.edges) edge = body_glow::shake_edge(shake_rng_(), range);
        changed = true;
    }
    // rustnarok-client src/draw.rs (line 1036): the part itself (in its
    // tint) added on when the flags say so.
    if (!changed) return false;
    body_glow_draw.draw(tinted, feet, scale, {body}, {1, 1, 1, 1}, camera.projection, camera.view);
    return true;
}

void ClientApp::draw_procedural_copies(std::uint32_t unit, bool player, const ro::RasterImage& plain, Vec3 feet,
                                       float scale, double now_ms) {
    // rustnarok-client src/draw.rs (lines 1023-1031): the copies of the
    // untinted part, after the units.
    const auto glow = procedural_fx.glow(unit, now_ms);
    if (!glow.flags) return;
    const auto look = body_glow::look(glow, body_glow::breath(now_ms), 1, player);
    body_glow_draw.draw(plain, feet, scale, look.copies, {1, 1, 1, 1}, camera.projection, camera.view);
}

} // namespace client
