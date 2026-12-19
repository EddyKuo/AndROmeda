#pragma once

// skill-targets: where an STR effect's art sits about the point it plays on
// (a unit's feet or a cell), the vertical part of StrEffect.js layout.
//
// roBrowserLegacy src/Renderer/Effects/StrEffect.js layout() has two ways:
//  - an STR attachment (a hat effect: EntityAttachments.js sets
//    strEffect.ownerEntity) puts the art's (320, 320) on the feet and moves it
//    by the hat table's PosX / PosY, 7 STR pixels a unit;
//  - every other STR, which is every EffectTable row a skill plays
//    (EffectManager.js spamSTR never hands the StrEffect an ownerEntity, even
//    for attachedEntity rows, whose position only follows the unit): a row
//    from the client's EZ2 table (xOffset / yOffset) puts the art's centre
//    (320, 240) on the point moved PosX / PosY, and a classic row puts
//    (320, 320) on the point, half a cell lower (StrEffect.vs uVerticalBase).
//
// The half cell: rustnarok-client src/fx/effects.rs STR_RISE puts an STR's
// (320, 240) 80 screen pixels over its owner's feet, that is (320, 320) on the
// feet, for an effect on a unit. This client follows rustnarok there (no
// half cell for an effect on a unit) and roBrowserLegacy for a loose one; the
// two references disagree by half a cell (432-skill-sweep.md §6.1).
//
// Before 2026-12-07 an EZ2 row on a unit took the hat way: its centre came
// out 80 STR pixels (about 2.3 cells) higher than either reference puts it,
// over the head of the monster it hit.
namespace str_layout {

struct Layout {
    float pivot_y = 320;  // the art's y (STR pixels) that lands on the point
    bool half_cell_lower = false;
};

// hat: an STR attachment (entity_fx hat rows); on_unit: played on a unit
// (attachedEntity); ez2: the row has xOffset / yOffset.
[[nodiscard]] constexpr Layout layout(bool hat, bool on_unit, bool ez2) {
    if (hat) return {320, false};
    if (ez2) return {240, false};
    return {320, !on_unit};
}

} // namespace str_layout
