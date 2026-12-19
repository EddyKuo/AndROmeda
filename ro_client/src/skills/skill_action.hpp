#pragma once

// The action a unit plays when it hits with a skill (skill-polish,
// docs/9-archive/94-client-features/skill-polish.md §4). roBrowserLegacy:
//  - src/Engine/MapEngine/Entity.js onEntityUseSkillToAttack: unless the
//    caster is dead or sitting, SkillActionTable[SKID] when the skill is in
//    the table (false: no change), else DEFAULT_DORAM for Doram jobs
//    (DB.isDoram), DEFAULT_MONK for the monk line (DB.isMonk), else DEFAULT.
//  - src/DB/Skills/SkillAction.js: the table (skill_action_table.inc, made by
//    tools/datagen/gen_skill_action.py).
//  - src/Renderer/Entity/EntityAction.js: the action names per unit type
//    (Init) and setAction: ATTACK on a player is ATTACK1/2/3 by
//    DB.getWeaponAction (weapon_look::attack_action); ATTACK on a unit
//    without one (-2) becomes ATTACK1; a name a type does not have (-1)
//    plays IDLE.

#include "world/actor_motion.hpp"

#include <cstdint>
#include <optional>
#include <utility>
#include <vector>

namespace skill_action {

// SkillAction.js entity.ACTION.<name>; none = SkillAction[x] = false.
enum class Name : std::uint8_t { none, idle, walk, sit, pickup, readyfight, attack, attack1, attack2, attack3, skill, action };

struct Row {
    int skill = 0; // -1 DEFAULT, -2 DEFAULT_MONK, -3 DEFAULT_DORAM
    Name action = Name::none;
    int frame = 0, length = 0; // the first object's frame / length (0: none)
    int speed = 0;             // the first object's speed, ms a frame (0: the ACT's)
    bool play = true, repeat = false;
    int chain = 1;       // ATTACK steps at the head of the next chain (AS_SONICBLOW 8)
    int chain_speed = 0; // the speed of those after the first (30)
    Name then = Name::none; // the action after them (none: next false)
    int then_ms = 0;        // its next.delay: -1 tick + holdDelay, 0 none, else tick + N
    bool slice = false;     // makeSliceAttackAction: frame / length only with an attack slice
};

// Entity.js: the row for a skill and caster job (DEFAULT_* when not listed).
[[nodiscard]] const Row& row_for(std::uint16_t skill, std::uint32_t job);

// roBrowserLegacy Entity.TYPE_*: the packet's object type (rathena
// clif_bl_type: 0 PC, 1 disguised, 5 mob, 7 pet, 8 homunculus, 9 mercenary,
// 10 elemental, 13 / 14 ABR / bionic).
enum class Kind : std::uint8_t { pc = 0, disguised = 1, mob = 5, npc = 6, pet = 7, hom = 8, merc = 9, elem = 10,
                                 npc2 = 12, npc_abr = 13, npc_bionic = 14 };

// EntityAction.js Init: the action group of a name for this unit type, or
// nullopt for -1 (setAction plays IDLE then). attack is ATTACK as named
// (players: resolve with the weapon first).
[[nodiscard]] std::optional<unsigned> group_of(Name name, Kind kind, std::uint32_t job);

struct Play {
    enum class What { keep, idle, play } what = What::keep;
    unsigned action = 0; // the ACT action group (What::play)
    bool hold = false;   // play false: stays on its frame (KN_AUTOCOUNTER ...)
};
// The whole choice: the row, ATTACK by weapon for a player (player_attack =
// weapon_look::attack_action, 5 / 10 / 11), the type's group or IDLE.
// keep: the row is false (or the caster dead / sitting: Entity.js leaves the
// action then; the caller checks that).
[[nodiscard]] Play choose(std::uint16_t skill, Kind kind, std::uint32_t job, unsigned player_attack);

// roBrowserLegacy src/DB/Items/WeaponQueries.js getAttackSlice: the part of a
// player's ATTACK clip it plays, {frame, length}, by job and weapon type:
// the monk line (MONK, MONK_H, MONK_B, SURA, SURA_H, SURA_B, SURA_2ND,
// INQUISITOR, INQUISITOR_RIDING) bare-handed or with a knuckle {0, 5}; the
// Doram (DO_SUMMONER, DO_SUMMONER_B, SPIRIT_HANDLER, SPIRIT_HANDLER_RIDING1)
// bare-handed {0, 4}.
[[nodiscard]] std::optional<std::pair<int, int>> attack_slice(std::uint32_t job, std::uint32_t weapon_type);

// The caster as the action table sees it.
struct Caster {
    Kind kind = Kind::pc;
    std::uint32_t job = 0;
    unsigned player_attack = 5;      // weapon_look::attack_action (ATTACK1/2/3 by weapon)
    std::uint32_t weapon_type = 0;   // for attack_slice
};
// The whole option SkillAction.js returns for a skill, as steps
// (actor_motion.hpp): the row's first object with EntityAction.js setAction's
// ATTACK rules (the weapon's ATTACK1/2/3 and getAttackSlice for a player), the
// ATTACK chain at chain_speed, then `then` (READYFIGHT only for a type that
// has it, else IDLE) after its delay (holdDelay = max(attackMT, 400)).
// nullopt: the row is false (the action is kept). An action the type does
// not have (-1) or IDLE gives a single idle step (setAction plays IDLE).
[[nodiscard]] std::optional<std::vector<actor_motion::Step>> steps(std::uint16_t skill, const Caster& caster,
                                                                   int attack_mt);

// EntityAction.js setAction(ATTACK) for a player: its attack slice, if any,
// on a step (frame only when the step's is 0, length only when unset).
void apply_attack_slice(actor_motion::Step& step, const Caster& caster);

} // namespace skill_action
