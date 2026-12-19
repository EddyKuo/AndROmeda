// Monster ground units. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/npc/evilland.cpp, venomfog.cpp, icemine.cpp, flamecross.cpp, hellburning.cpp, caneofevileye.cpp
//   (castendPos2: skill_unitsetting; Evil Land's blind, the Venom Fog / Hell Burning ratios);
//   src/map/skill.cpp skill_init_unit_layout 14151-14164 (NPC_EVILLAND uses Sanctuary's 21 cells) and 14282-14289
//   (NPC_FLAMECROSS's cross), skill_unit_onplace_timer 6786-6822 (UNT_VENOMFOG, UNT_ICEMINE, UNT_FLAMECROSS,
//   UNT_HELLBURNING, UNT_CANE_OF_EVIL_EYE: skill_attack with the unit as the damage source) and 6945-6962
//   (UNT_EVILLAND: hurts players and enemies that are neither undead nor demons, heals undead and demon monsters);
//   skill_calc_heal 542-544 / 607 / 701 (NPC_EVILLAND: 100 per level up to 666, not halved, no MATK part);
//   src/map/battle.cpp:5964-5967 (NPC_ICEMINE / NPC_FLAMECROSS magic damage: weapon ATK * 20 * level).
// NPC_EVILLAND's misc damage and NPC_CANE_OF_EVIL_EYE's 15000 are in MiscAttack.cs.
// Left out: skill_unitsetting's val1 = lv + 3 for NPC_EVILLAND (rathena never reads it for this unit), status_isimmune
// (Golden Thief Bug card) on the Evil Land heal, Hell Burning's RangedSingleUnit flag (the client draws one unit),
// the target's SC_INCHEALRATE / SC_WATER_INSIGNIA exclusions (ro_server's heal does not apply those yet).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

public static class MonsterUnitSkills
{
    public const int NPC_EVILLAND = 670, NPC_VENOMFOG = 706, NPC_ICEMINE = 709, NPC_FLAMECROSS = 711, NPC_HELLBURNING = 719,
        NPC_CANE_OF_EVIL_EYE = 780;
    /// <summary>skill.hpp e_skill_unit_id.</summary>
    public const int UntEvilLand = 0xc7, UntVenomFog = 0xfd, UntIceMine = 0xfe, UntFlameCross = 0xff, UntHellBurning = 0x100,
        UntCaneOfEvilEye = 0x11d;

    public static void Register(Action<SkillImpl> add)
    {
        add(new EvilLand());
        add(new UnitSkill2(NPC_VENOMFOG, 600, 100));
        add(new UnitSkill2(NPC_ICEMINE, 0, 0));
        add(new UnitSkill2(NPC_FLAMECROSS, 0, 0));
        add(new UnitSkill2(NPC_HELLBURNING, 900, 0));
        add(new UnitSkill2(NPC_CANE_OF_EVIL_EYE, 0, 0));
    }

    /// <summary>castendPos2 of these skills: skill_unitsetting(..., 0) (their flag |= 1 only keeps the ammo; the effect is shown by
    /// UnitSkill.CastEndPos2).</summary>
    public class UnitSkill2(int skillId, int ratio, int ratioPerLevel) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio2, int mflag) =>
            ratio2 += ratio + ratioPerLevel * lv;
    }

    public sealed class EvilLand() : UnitSkill2(NPC_EVILLAND, 0, 0)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Blind, 5 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>skill_init_unit_layout's cells for these skills, or null.</summary>
    public static List<(int Dx, int Dy)>? Layout(SkillData sk)
    {
        int[] dxs, dys;
        switch (sk.Id)
        {
            case NPC_EVILLAND: // skill.cpp:14151-14164, the same 21 cells as PR_SANCTUARY
                dxs = [-1, 0, 1, -2, -1, 0, 1, 2, -2, -1, 0, 1, 2, -2, -1, 0, 1, 2, -1, 0, 1];
                dys = [-2, -2, -2, -1, -1, -1, -1, -1, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2];
                break;
            case NPC_FLAMECROSS: // skill.cpp:14282-14289
                dxs = [-2, -1, 1, 2, 0, 0, 0, 0];
                dys = [0, 0, 0, 0, -2, -1, 1, 2];
                break;
            default:
                return null;
        }
        var cells = new List<(int, int)>(dxs.Length);
        for (var i = 0; i < dxs.Length; i++) cells.Add((dxs[i], dys[i]));
        return cells;
    }

    /// <summary>skill_calc_heal's base for NPC_EVILLAND (skill.cpp:542-544), or null.</summary>
    public static int? HealBase(int skillId, int lv) => skillId == NPC_EVILLAND ? (lv > 6 ? 666 : lv * 100) : null;

    /// <summary>battle_calc_magic_attack's NPC_ICEMINE / NPC_FLAMECROSS base damage (battle.cpp:5964-5967), or null.</summary>
    public static long? MagicBase(BattleUnit src, int skillId, int lv) =>
        skillId is NPC_ICEMINE or NPC_FLAMECROSS ? (long)src.Status.Rhw.Atk * 20 * lv : null;

    /// <summary>skill_unit_onplace_timer for these units; false when the unit is not one of them.</summary>
    internal static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, SkillData sk, long tick)
    {
        if (NpcAttackSkills.UnitOnPlace(map, g, u, ss, bl, sk, tick)) return true; // Earthquake, Psychic Wave, Cloud Kill, the walks, Magma Eruption (Skills/NpcAttackSkills2.cs)
        switch (g.UnitId)
        {
            case UntVenomFog or UntIceMine or UntFlameCross or UntHellBurning or UntCaneOfEvilEye:
                // skill_unit_timer_sub_onplace checks the group's target flag, then the tickset (skill.cpp:6770-6776)
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                return true;
            case UntEvilLand:
            {
                if (!SkillUnits.Hit(map, g, bl, tick)) return true;
                var ts = Combat.StatusOf(bl);
                if (bl is Player || (!StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) && ts.Race != RcDemon))
                {
                    if (SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy))
                        SkillAttack.Attack(map, BattleFlagType.Misc, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                }
                else
                {
                    if (Combat.Hp(bl) >= Combat.MaxHp(bl)) return true;
                    var heal = MagicAttack.Heal(Combat.Side(ss), Combat.Side(bl), map.Data!, new MapBattleRandom(map.Random), g.SkillId, g.SkillLv, true);
                    Units.Disguise.SendAreaWos(map, bl, bl.X, bl.Y, new ZcUseSkill
                    {
                        SkillId = (ushort)SkillIds.AL_HEAL, Level = Math.Min(heal, short.MaxValue), TargetAid = (uint)bl.Id, SrcAid = (uint)u.Id, Result = 1,
                    }, c => c.TargetAid = Units.Disguise.SelfId(bl)); // clif_skill_nodamage(unit, bl, AL_HEAL, heal): a disguised target gets its copy
                    SkillHelpers.Heal(map, bl, heal, 0);
                }
                return true;
            }
            default:
                return HomunSkills.UnitOnPlace(map, g, u, ss, bl, sk, tick); // homunculus S units (Skills/HomunSkills.cs)
        }
    }
}
