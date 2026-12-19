// Timer skills: skill_addtimerskill, skill_timerskill and skill_cleartimerskill. Ported from rathena
// src/map/skill.cpp:3668-4075 (commit 1c33058), GPL-3.0.
// The cases ported are the ones the second-job skills here use (KN_AUTOCOUNTER, PR_LEXDIVINA, PR_STRECOVERY, WZ_JUPITEL,
// WZ_WATERBALL, BS_HAMMERFALL and the default skill_attack); the per-job files add theirs as they are ported.
// skill_cleartimerskill runs on death (StatusChange.OnDead, status.cpp:1771) and on map removal
// (MapInstance.Remove, unit.cpp:3812-3815); Run also drops entries whose caster is gone.
// Left out: the RG_INTIMIDATE / NPC_FATALMENACE warp, SR_SKYNETBLOW (no skill adds that entry), the
// positional (target 0) cases (they are third-job or later skills) and SC_SPIRIT SL_WIZARD.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class SkillTimers
{
    public const int MaxTimerSkill = 50; // MAX_SKILLTIMERSKILL
    public const int Interval = 150; // TIMERSKILL_INTERVAL

    /// <summary>struct skill_timerskill.</summary>
    public sealed class Entry
    {
        public int TargetId, X, Y, SkillId, SkillLv, Type, Flag;
        public MapInstance? Map;
        public TimerHandle? Timer;
    }

    // ud->skilltimerskill[]
    private static readonly ConditionalWeakTable<Unit, List<Entry>> Lists = new();

    public static IReadOnlyList<Entry> Of(Unit src) => Lists.GetOrCreateValue(src);

    /// <summary>skill_addtimerskill: 1 when the unit has no free slot (or is not on a map).</summary>
    public static int Add(MapInstance map, Unit src, long tick, int target, int x, int y, int skillId, int lv, int type, int flag)
    {
        if (src.Map is null) return 0;
        var list = Lists.GetOrCreateValue(src);
        if (list.Count >= MaxTimerSkill) return 1;
        var e = new Entry { TargetId = target, X = x, Y = y, SkillId = skillId, SkillLv = lv, Type = type, Flag = flag, Map = map };
        list.Add(e);
        e.Timer = map.Actor.AddTimer(tick, t => Run(map, src, e, t));
        return 0;
    }

    /// <summary>
    /// skill_cleartimerskill (skill.cpp:4046-4075). On death a player keeps its Tetra Vortex hits and the Flash Combo hits
    /// (SR_DRAGONCOMBO, SR_FALLENEMPIRE, SR_TIGERCANNON), which still land (skill.cpp:4056-4066). On map removal everything
    /// is dropped: rathena keeps those entries too, but skill_timerskill then finds the caster on another map and does
    /// nothing, and here the old map's actor must not touch a unit that moved to another one.
    /// </summary>
    public static void Clear(Unit src, bool death = false)
    {
        if (!Lists.TryGetValue(src, out var list)) return;
        foreach (var e in list.ToList())
        {
            if (death && src is Player && KeptOnDeath(e.SkillId)) continue;
            e.Timer?.Cancel();
            list.Remove(e);
        }
    }

    private static bool KeptOnDeath(int skillId) => skillId is WarlockSkills.WL_TETRAVORTEX_FIRE or WarlockSkills.WL_TETRAVORTEX_WATER
        or WarlockSkills.WL_TETRAVORTEX_WIND or WarlockSkills.WL_TETRAVORTEX_GROUND
        or SuraSkills.SR_DRAGONCOMBO or SuraSkills.SR_FALLENEMPIRE or SuraSkills.SR_TIGERCANNON;

    /// <summary>Delete the unit's timer skills of one skill (the delete_timer / ers_free loops of starburst.cpp and
    /// starcannon.cpp).</summary>
    public static void Remove(Unit src, int skillId)
    {
        if (!Lists.TryGetValue(src, out var list)) return;
        foreach (var e in list.Where(e => e.SkillId == skillId).ToList())
        {
            e.Timer?.Cancel();
            list.Remove(e);
        }
    }

    /// <summary>skill_timerskill.</summary>
    private static void Run(MapInstance map, Unit src, Entry skl, long tick)
    {
        if (Lists.TryGetValue(src, out var list)) list.Remove(skl);
        if (src.Map is null) return; // source not on map
        if (skl.TargetId == 0) // positional cases (skill.cpp:3917-3990): the third-job ones
        {
            if (src.Map == map && !NpcAttackSkills.PositionalTimer(map, src, skl, tick) && !ThirdJobHooks2.PositionalTimer(map, src, skl, tick)) ThirdJobExtras.PositionalTimer(map, src, skl, tick); // Mechanic, HN_METEOR_STORM_BUSTER
            return;
        }
        if (skl.SkillId == SkillIds.RG_INTIMIDATE) // it has to warp even without a target (skill.cpp:3686-3687, 3730-3737)
        {
            if (src.IsDead) return;
            RogueSkills.IntimidateTimer(map, src, map.Find(skl.TargetId));
            return;
        }
        var target = skl.TargetId == src.Id ? src : map.Find(skl.TargetId);
        if (target is null || target.Map is null) return; // target offline / not on map
        if (src.Map != target.Map) return; // different maps
        if (WarlockSkills.TimerSkill(map, src, target, skl, tick)) return; // Chain Lightning / Tetra Vortex (skill.cpp:3704-3720, 3807-3855)
        if (SummonerSkills.TimerSkill(map, src, target, skl, tick)) return; // SU_SV_ROOTTWIST_ATK (skill.cpp:3898-3907)
        if (SuraSkills.TimerSkill(map, src, target, skl, tick)) return; // Flash Combo, Knuckle Arrow, Windmill (skill.cpp:3704-3720, 3862-3895)
        if (src.IsDead) return; // caster is dead
        if (target.IsDead) return;
        if (NpcAttackSkills.TimerSkill(map, src, target, skl, tick)) return; // NPC_DANCINGBLADE_ATK, NPC_FATALMENACE, NPC_PULSESTRIKE2
        switch (skl.SkillId)
        {
            case SkillIds.BA_FROSTJOKER:
            case SkillIds.DC_SCREAM:
                BardSkills.JokeScreamTimer(map, src, skl.SkillId, skl.SkillLv, skl.X, skl.Y, tick); // skill.cpp:3738-3742
                break;
            case HomunSkillTree.HVAN_EXPLOSION: // status_kill (skill.cpp:3911-3913)
                HomunBasicSkills.BioExplosion.Timer(map, src);
                break;
            case SkillIds.KN_AUTOCOUNTER:
                UnitSkill.NoDamage(map, src, target, skl.SkillId, skl.SkillLv);
                break;
            case ChampionSkills.CH_PALMSTRIKE: // skill.cpp:3875-3886
                ChampionSkills.PalmStrikeTimer(map, src, target, skl.SkillLv, skl.Type, skl.Flag, tick);
                break;
            case SkillIds.PR_LEXDIVINA:
            case MercenarySkills.MER_LEXDIVINA: // skill.cpp:3758-3760
                if (src is Mob) // monsters use the default duration when casting Lex Divina
                {
                    StatusChange.ScStart1(map, src, target, Sc.Silence, skl.Type, skl.SkillLv,
                        UnitSkill.Time2(map, map.Data!.StatusChanges.Get(Sc.Silence)?.Skill ?? 0, 1));
                    break;
                }
                StatusChange.ScStart1(map, src, target, Sc.Silence, skl.Type, skl.SkillLv, UnitSkill.Time2(map, skl.SkillId, skl.SkillLv));
                break;
            case SkillIds.PR_STRECOVERY:
                StatusChange.ScStart1(map, src, target, Sc.Blind, skl.Type, skl.SkillLv, UnitSkill.Time2(map, skl.SkillId, skl.SkillLv));
                break;
            case SkillIds.BS_HAMMERFALL:
                StatusChange.ScStart1(map, src, target, Sc.Stun, skl.Type, skl.SkillLv, UnitSkill.Time2(map, skl.SkillId, skl.SkillLv));
                break;
            case SkillIds.WZ_WATERBALL:
            case SkillIds.WZ_JUPITEL:
            {
                // skill.cpp:3760-3800: get the next waterball cell to consume
                (SkillUnitCell Cell, SkillUnitGroup Group)? unit = null;
                if (skl.SkillId == SkillIds.WZ_WATERBALL && map.Data!.Skills.Get(skl.SkillId) is { } sk)
                {
                    var layout = SkillUnits.Layout(sk, skl.SkillLv, src, skl.X, skl.Y);
                    for (var i = skl.Type; i >= 0 && i < layout.Count; i++)
                        if ((unit = SkillUnits.FindOnCell(map, skl.X + layout[i].Dx, skl.Y + layout[i].Dy, SkillIds.WZ_WATERBALL)) is not null)
                            break;
                }
                // official behaviour is to hit as long as there is a line of sight, regardless of distance
                if (skl.Type > 0 && !target.IsDead && Combat.PathSearchLong(map.Cells, src.X, src.Y, target.X, target.Y))
                {
                    src.CanActTick = Math.Max(tick + Combat.StatusOf(src).Amotion, src.CanActTick); // canact delay against unlimited casting
                    SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, skl.SkillId, skl.SkillLv, tick, skl.Flag);
                }
                if (unit is { } next && !target.IsDead && !src.IsDead)
                {
                    SkillUnits.DelUnit(map, next.Group, next.Cell); // consume the cell for the next waterball
                    Combat.SetWalkDelay(map, src, tick, Interval, 1);
                    Add(map, src, tick + Interval, target.Id, skl.X, skl.Y, skl.SkillId, skl.SkillLv, skl.Type + 1, skl.Flag);
                }
                break;
            }
            default:
                SkillAttack.Attack(map, (BattleFlagType)skl.Type, src, src, target, skl.SkillId, skl.SkillLv, tick, skl.Flag);
                break;
        }
    }
}
