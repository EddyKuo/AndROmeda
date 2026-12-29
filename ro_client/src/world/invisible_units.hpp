#pragma once

// Units the official client draws no body for.
//
// roBrowserLegacy 2f9a9d6c:
//  - src/DB/Jobs/ActorResourcePaths.js getBodyPath returns null for job 45
//    (warp portal: only its EF_WARPZONE2 effect shows, online_units.cpp) and
//    for the "Not visible sprite" list 111 (HIDDEN_NPC), 139
//    (HIDDEN_WARP_NPC) and 2337.
//  - src/Renderer/Entity/EntityView.js (job setter, "Invisible sprites" and
//    the getBodyPath null branch) clears the body files and returns, so
//    nothing is drawn.
//  - src/Renderer/Entity/EntityRender.js calculateBoundingRect, "No body ?
//    Default picking": x -25..+25, y 0..45 sprite pixels, so the unit stays
//    clickable (a hidden NPC can still be talked to, a warp walked into).
//  - src/Controls/EntityControl.js onMouseOver: a warp (TYPE_WARP) sets the
//    warp cursor and returns before the name display, so a warp shows no
//    name; other NPCs show theirs.
// rathena npc/ scripts use 111 and 139 for "#..." helpers and hidden warps
// (e.g. npc/re/jobs/3-2/minstrel.txt #jmprt1, #prtjm1..4).
// The yellow npc_marker pillar stays only for jobs whose sprite is unknown.

#include <algorithm>
#include <cstdint>
#include <string_view>

namespace invisible_units {

inline constexpr std::uint32_t warp_job = 45;

// getBodyPath(job) === null.
[[nodiscard]] constexpr bool no_body(std::uint32_t job) {
    return job == warp_job || job == 111 || job == 139 || job == 2337;
}

// What collect_billboards draws for a unit: nothing for a no_body job (even
// when a sprite or model is known: EntityView.js returns before loading), else
// its sprite, else its Granny model (318-gr2.md), else the marker pillar.
enum class Draw { sprite, model, marker, nothing };
[[nodiscard]] constexpr Draw draw_of(std::uint32_t job, bool has_sprite, bool has_model) {
    if (no_body(job)) return Draw::nothing;
    return has_sprite ? Draw::sprite : has_model ? Draw::model : Draw::marker;
}

// Whether a unit of this job shows its name above it (EntityControl.js
// onMouseOver: not for a warp).
[[nodiscard]] constexpr bool shows_name(std::uint32_t job) { return job != warp_job; }

// A unit without a body whose name has no Chinese in the text table and no
// letter beyond ASCII before its '#': the name a script gave to its own helper
// ("trap_n8", "LF-01"), nothing a player should read. Readable names of such
// units ("Wanted Notice") all have their row (tools/twro_text, table "name").
[[nodiscard]] constexpr bool helper_name(std::uint32_t job, std::string_view name) {
    const auto shown = name.substr(0, name.find('#'));
    return no_body(job) && std::ranges::all_of(shown, [](char c) { return static_cast<unsigned char>(c) < 0x80; });
}

// The picking box used when nothing is drawn, as origin and size in sprite
// pixels (EntityRender.js default picking -25..+25 by 0..45).
struct PickBox {
    int origin_x, origin_y;
    unsigned width, height;
};
inline constexpr PickBox default_pick{25, 45, 50, 45};

} // namespace invisible_units
