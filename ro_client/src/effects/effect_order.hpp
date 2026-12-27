#pragma once

// EffectTable.js row fields about when and in which order a row is drawn
// (render-gaps, docs/9-archive/94-client-features/render-gaps.md §3):
//  - zIndex, renderBeforeEntities: depth bias and the pass before the units
//    (src/Renderer/EffectManager.js render(..., renderBeforeEntities),
//    src/Renderer/SpriteRenderer.vs, src/Renderer/Effects/Cylinder.vs,
//    src/Renderer/Entity/EntityAttachments.js render: zIdx 1 or 500);
//  - castLoop (EffectManager.js spamEffect, stopEndedCastLoop, spamSkillCast);
//  - repeatDelay, delayOffset, delayLate (EffectManager.js repeatEffect and
//    spamEffect's noDelay branch);
//  - stackable (EntityAttachments.js add: an SPR attachment with the same
//    uid, the effect ID, replaces the old one unless stackable).

#include "render/map_renderer.hpp"
#include "render/math.hpp"

#include "ro/appearance.hpp"

#include <array>
#include <cstdint>
#include <optional>
#include <string>
#include <vector>

namespace effect_order {

// Per playing row (main.cpp PlayingEffect::order).
struct Tag {
    std::string effect_id;  // EF_Inst_Par effectID: the uid of an SPR attachment
    bool no_delay = false;  // a repeat (EF_Inst_Par noDelay)
    std::optional<double> first_ms; // when the first of the repeats started
    bool repeated = false;  // effect._AlreadyRepeated
    bool replaced = false;  // removed by a newer non-stackable SPR of the same uid
    double cast_end_ms = 0; // castLoop: EF_Init_Par castEndTick (0: no cast time)
    std::uint32_t owner = 0; // EF_Init_Par ownerAID (cast_cancel.hpp)
};

[[nodiscard]] bool render_before(const ro::EffectRow& row);
[[nodiscard]] bool cast_loop(const ro::EffectRow& row);
[[nodiscard]] bool stackable(const ro::EffectRow& row);
// An SPR row on its owner (attachedEntity) that is not stackable: a new one
// with the same effect ID on the same unit removes the old.
[[nodiscard]] bool replaces(const ro::EffectRow& row);

// How far (in cells) the row's depth moves towards the camera, relative to a
// unit's body. roBrowserLegacy subtracts a bias from the clip-space z:
//  - SpriteRenderer.vs (3D, 2D, SPR): (zIndex * 0.01 + depth) / max(zoom, 1),
//    zIndex from the row for 3D / 2D (ThreeDEffect.js, TwoDEffect.js) and
//    1 (renderBeforeEntities) or 500 for SPR attachments; a body uses 1
//    (EntityRender.js);
//  - Cylinder.vs: zIndex as it is;
//  - StrEffect.vs (STR rows): 0.1.
// With perspective(near 1) a clip-z bias b at eye distance d moves the depth
// by about b * d / 2 cells (near-plane approximation), and roBrowserLegacy's
// Camera.zoom is about twice the eye distance (Camera.js translateZ((altitude
// - zoom) / 2)); both are 推論 of this mapping, with d = this camera's eye
// distance in cells. 0 for the other row kinds.
[[nodiscard]] float depth_pull_cells(const ro::EffectRow& row, float eye_distance_cells);

// castLoop with a cast time: replays while the cast lasts and stops at its end
// (EffectManager.js spamEffect: repeatEnd = endTick = castEndTick;
// stopEndedCastLoop). Without a cast time the row plays once.
enum class CastLoop { none, looping, ended };
[[nodiscard]] CastLoop cast_loop_state(const ro::EffectRow& row, const Tag& tag, double now_ms);

// EffectManager.js repeatEffect for a persistent row (EF_Init_Par
// persistent, unless the row's own repeat says otherwise): once its time is
// up, the start of the next copy, else nullopt. Marks tag.repeated.
//  - duration > 0 and now > endTick + repeatDelay: restart at endTick +
//    repeatDelay (endTick = start + duration, plus delayOffset for a repeat);
//  - else once it has finished: restart now + repeatDelay;
//  - the copy starts at restart + delayOffset + delayLate (noDelay).
// repeatDelay: the row's, else EF_Init_Par's (0). duration_ms: the row's,
// else EF_Init_Par duration (0: none). repeat_end_ms: EF_Init_Par repeatEnd
// (castLoop: the cast end), 0 for none.
// A row's own `repeat` on an effect that nothing ends (a hit, an NPC's
// specialeffect; not a ground unit's, a status's, a hat's or the map's): in
// roBrowserLegacy it goes on until its unit leaves or the map changes, so every
// cast on the hero added one more for good. Here it ends after this long
// (推論: the original's time is not known).
inline constexpr double unended_repeat_ms = 20000;

struct RepeatInput {
    bool persistent = false; // EF_Init_Par persistent (a ground unit's or an endless effect)
    double start_ms = 0, now_ms = 0, duration_ms = 0, repeat_end_ms = 0;
    bool finished = false;   // the copy's render ended (needCleanUp)
};
[[nodiscard]] bool persistent(const ro::EffectRow& row, bool init_persistent);
[[nodiscard]] std::optional<double> next_repeat(const ro::EffectRow& row, Tag& tag, const RepeatInput& in);

// Draws asked for while the effects are drawn, kept for the next frame's
// pass before the units (renderBeforeEntities; one frame later, 推論 of a
// difference: roBrowserLegacy draws them in the same frame, before the units).
class Deferred {
public:
    void effect(Vec3 anchor, std::string texture, const std::array<std::array<float, 2>, 4>& corners,
                std::array<float, 4> color, std::uint32_t src_blend, std::uint32_t dst_blend, float pull);
    void cylinder(Vec3 base, std::string texture, const MapRenderer::CylinderPose& pose, float pull);
    // Draw what was kept (with this frame's camera) and forget it.
    void replay(MapRenderer& renderer, const Mat4& projection, const Mat4& view);
    [[nodiscard]] std::size_t size() const { return draws_.size(); }

private:
    struct Draw {
        bool cylinder = false;
        Vec3 at{};
        std::string texture;
        std::array<std::array<float, 2>, 4> corners{};
        std::array<float, 4> color{};
        std::uint32_t src = 0, dst = 0;
        MapRenderer::CylinderPose pose;
        float pull = 0;
    };
    std::vector<Draw> draws_;
};

} // namespace effect_order
