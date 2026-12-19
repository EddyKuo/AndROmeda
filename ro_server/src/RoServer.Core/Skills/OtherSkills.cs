// Skills outside the jobs that rathena's skill_factory_other handles and twRO has: the recall skills, Odin's Recall,
// the event / cash skills that only play an animation or start a status, the Eclage cure skills, GM_SANDMAN and
// ALL_BUYING_STORE. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/other/skill_factory_other.cpp (which class each id gets);
//   src/map/skills/other/returntoeldicastes.cpp, guardiansrecall.cpp, returntoeclage.cpp, niflheimrecall.cpp,
//     pronterarecall.cpp, returntoglastheim.cpp, returntothanatos.cpp (sc_start the reuse status, pc_setpos);
//   src/map/skills/other/odinsrecall.cpp (AL_TELEPORT with the save point at every level; skill.cpp:5502-5515 the menu);
//   src/map/skills/other/catcry.cpp, summernightdream.cpp, christmascarol.cpp (clif_skill_nodamage only);
//   src/map/skills/other/partyflee.cpp, rayofprotection.cpp, openbuyingstore.cpp, gmsandman.cpp;
//   src/map/skills/other/peonymamy.cpp, sadagui.cpp, sequoiadust.cpp, snowflip.cpp;
//   src/map/skill.cpp:863-892 (skill_isNotOk: the recalls need a map without MF_NOWARP, Odin's Recall one without
//     MF_NOTELEPORT); src/common/mapindex.hpp:26-56 (the destination maps);
//   src/map/status.cpp:7404-7405, 7470-7471, 7651-7652, 7786-7787, 7962-7963 (SC_ODINS_POWER, SC_PARTYFLEE).
// ALL_ODINS_POWER and ALL_REVERSEORCISH are StatusSkillImpl in rathena. Not ported: the duel_allow_teleport check
// (no duels here) and sd->state.autocast for Odin's Recall.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static class OtherSkills
{
    public const int GM_SANDMAN = 688, ALL_CATCRY = 692, ALL_PARTYFLEE = 693, ALL_DREAM_SUMMERNIGHT = 695,
        ALL_REVERSEORCISH = 697, ALL_WEWISH = 698, ALL_ODINS_RECALL = 2533, RETURN_TO_ELDICASTES = 2534,
        ALL_BUYING_STORE = 2535, ALL_GUARDIAN_RECALL = 2536, ALL_ODINS_POWER = 2537, ALL_RAY_OF_PROTECTION = 2543,
        ECL_SNOWFLIP = 3031, ECL_PEONYMAMY = 3032, ECL_SADAGUI = 3033, ECL_SEQUOIADUST = 3034, ECLAGE_RECALL = 3035,
        ALL_NIFLHEIM_RECALL = 3041, ALL_PRONTERA_RECALL = 3042, ALL_GLASTHEIM_RECALL = 3043, ALL_THANATOS_RECALL = 3044;

    public const int ScOdinsPower = 512, ScPartyFlee = 528;
    private const int ScOrcish = 137, ScHallucination = 52, ScFear = 309, ScFreezing = 311, ScCrystalize = 388, ScDeepSleep = 400;
    private const int Opt1Sleep = 4; // OPT1_SLEEP

    public static void Register(Action<SkillImpl> add)
    {
        add(new Recall(RETURN_TO_ELDICASTES, "dicastes01", 198, 187)); // MAP_DICASTES
        add(new Recall(ALL_GUARDIAN_RECALL, "mora", 44, 151)); // MAP_MORA
        add(new Recall(ECLAGE_RECALL, "ecl_in01", 47, 31)); // MAP_ECLAGE_IN
        add(new Recall(ALL_NIFLHEIM_RECALL, "niflheim", 193, 186)); // MAP_NIFLHEIM
        add(new Recall(ALL_PRONTERA_RECALL, "prontera", 115, 72, 159, 192)); // MAP_PRONTERA, lv 1 / lv 2
        add(new Recall(ALL_GLASTHEIM_RECALL, "glast_01", 200, 268)); // MAP_GLASTHEIM
        add(new Recall(ALL_THANATOS_RECALL, "hu_fild01", 139, 156)); // MAP_THANATOS
        add(new OdinsRecall());
        add(new AnimationOnly(ALL_CATCRY));
        add(new AnimationOnly(ALL_DREAM_SUMMERNIGHT));
        add(new AnimationOnly(ALL_WEWISH));
        add(new PartyFlee());
        add(new StatusSkillImpl(ALL_ODINS_POWER));
        add(new StatusSkillImpl(ALL_REVERSEORCISH));
        add(new RayOfProtection());
        add(new OpenBuyingStore());
        add(new Sandman());
        add(new Cure(ECL_PEONYMAMY, Sc.Freeze, ScFreezing, ScCrystalize));
        add(new Cure(ECL_SADAGUI, Sc.Stun, Sc.Confusion, ScHallucination, ScFear));
        add(new Cure(ECL_SEQUOIADUST, Sc.Stone, Sc.Poison, Sc.Curse, Sc.Blind, ScOrcish, Sc.DecreaseAgi));
        add(new Cure(ECL_SNOWFLIP, Sc.Sleep, Sc.Bleeding, Sc.Burning, ScDeepSleep));
    }

    /// <summary>SC_ODINS_POWER +40 + 30*lv WATK (status.cpp:7404-7405).</summary>
    public static int Watk(StatusChanges sc) => sc.Get(ScOdinsPower) is { } op ? 40 + 30 * op.Val1 : 0;

    /// <summary>SC_ODINS_POWER +40 + 30*lv MATK (status.cpp:7470-7471).</summary>
    public static int Matk(StatusChanges sc) => sc.Get(ScOdinsPower) is { } op ? 40 + 30 * op.Val1 : 0;

    /// <summary>SC_PARTYFLEE +10*lv FLEE (status.cpp:7651-7652); SC_ODINS_POWER -20*lv DEF and MDEF (7786-7787, 7962-7963).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ScPartyFlee) is { } pf) s.Flee += pf.Val1 * 10;
        if (sc.Get(ScOdinsPower) is { } op)
        {
            s.Def = Math.Clamp(s.Def - 20 * op.Val1, short.MinValue, short.MaxValue);
            s.Mdef = Math.Clamp(s.Mdef - 20 * op.Val1, short.MinValue, short.MaxValue);
        }
    }

    private static bool NoWarpHere(MapInstance map, Player p, int flag)
    {
        if (map.World is not { } w || !w.MapFlags.On(map.Name, flag)) return false;
        p.Send(new ZcNotifyMapinfo { Type = WarpMenu.CantTp }); // clif_skill_teleportmessage(NOTIFY_MAPINFO_CANT_TP)
        return true;
    }

    /// <summary>The town recall skills: the reuse status for the cooldown, then pc_setpos to a fixed cell.</summary>
    public sealed class Recall(int skillId, string mapName, int x, int y, int x2 = -1, int y2 = -1) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _noConsume;
        public override bool SkipConsume(Unit src) => _noConsume;

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => !NoWarpHere(map, p, MapFlags.NoWarp);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is not Player sd) return;
            var data = map.Data!;
            var s = data.Skills.Get(SkillId)!;
            if (s.Sc >= 0) StatusChange.ScStart1(map, src, target, s.Sc, 100, lv, s.GetCooldown(lv));
            if (!data.Maps.ContainsKey(mapName)) // given map not found
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            var (dx, dy) = x2 >= 0 && lv == 2 ? (x2, y2) : (x, y);
            if (map.World is { } w) _ = w.WarpAsync(sd, mapName, dx, dy, map.Random); // pc_setpos CLR_TELEPORT
        }
    }

    /// <summary>ALL_ODINS_RECALL: AL_TELEPORT, but the save point is offered at every level.</summary>
    public sealed class OdinsRecall() : SkillImpl(ALL_ODINS_RECALL)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => !NoWarpHere(map, p, MapFlags.NoTeleport);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd)
            {
                if (target is Mob tmd) MobSkills.UnitWarp(map, tmd, -1, -1); // unit_warp(target, -1, -1, -1, CLR_TELEPORT)
                return;
            }
            if (lv <= 2 && NoWarpHere(map, sd, MapFlags.NoTeleport)) return;
            var skip = map.Data!.Battle.Get("skip_teleport_lv1_menu", 0) != 0;
            if (((sd.SkillState.SkillItem == SkillIds.AL_TELEPORT || skip) && lv == 1) || lv == 3)
            {
                if (map.World is not { } world) return;
                if (lv == 1) ItemUse.RandomWarp(world, map, sd);
                else
                {
                    var c = sd.Character;
                    _ = world.WarpAsync(sd, c.SaveMap, c.SaveX, c.SaveY, map.Random);
                }
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            WarpMenu.Send(sd, SkillId, ["Random", sd.Character.SaveMap], lv);
        }
    }

    /// <summary>ALL_CATCRY, ALL_DREAM_SUMMERNIGHT, ALL_WEWISH: clif_skill_nodamage only.</summary>
    public sealed class AnimationOnly(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>ALL_PARTYFLEE: SC_PARTYFLEE on every party member in the splash square; fails without a party.</summary>
    public sealed class PartyFlee() : StatusSkillImpl(ALL_PARTYFLEE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && (flag & 1) == 0)
            {
                if ((sd.Character.PartyId ?? 0) == 0) { UnitSkill.Fail(sd, SkillId); return; }
                var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
                PriestSkills.ForEachPartyMember(map, sd, range,
                    m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
                return;
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>ALL_RAY_OF_PROTECTION: the animation comes from the target.</summary>
    public sealed class RayOfProtection() : SkillImpl(ALL_RAY_OF_PROTECTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0) return;
            UnitSkill.NoDamage(map, target, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>ALL_BUYING_STORE: buyingstore_setup with MAX_BUYINGSTORE_SLOTS.</summary>
    public sealed class OpenBuyingStore() : SkillImpl(ALL_BUYING_STORE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && map.World is { } w)
                UnitSkill.NoDamage(map, src, target, SkillId, lv, BuyingStore.Setup(w, sd, BuyingStore.MaxSlots) == 0);
        }
    }

    /// <summary>GM_SANDMAN: toggles OPT1_SLEEP on the target without a status change.</summary>
    public sealed class Sandman() : SkillImpl(GM_SANDMAN)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var tsc = target.Sc;
            tsc.Opt1 = tsc.Opt1 == Opt1Sleep ? 0 : Opt1Sleep;
            StatusChange.ChangeOption(map, target);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>The Eclage herb skills: end a set of statuses, then the damage and no-damage animations.</summary>
    public sealed class Cure(int skillId, params int[] statuses) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            foreach (var type in statuses) StatusChange.End(map, target, type);
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, 1, DamageType.Single);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }
}
