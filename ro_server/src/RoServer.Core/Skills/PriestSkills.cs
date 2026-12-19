// Priest skills. Ported from rathena src/map/skills/acolyte/aspersio.cpp, bssacramenti.cpp, gloria.cpp,
// impositiomanus.cpp (RENEWAL), kyrieeleison.cpp, lexdivina.cpp, magnificat.cpp, magnusexorcismus.cpp, redemptio.cpp
// (RENEWAL), sanctuary.cpp, statusrecovery.cpp, suffragium.cpp (RENEWAL), turnundead.cpp and
// skill_factory_acolyte.cpp:296-325 (PR_LEXAETERNA / PR_SLOWPOISON as StatusSkillImpl); the Benedictio partner check
// of skill.cpp skill_check_pc_partner / skill_check_condition_char_sub 7905-8070 (commit 1c33058), GPL-3.0.
//
// Coverage (Priest, job 8):
//   PR_MACEMASTERY  done (WeaponAttack.AddMastery)
//   PR_IMPOSITIO    done (SC_IMPOSITIO: WATK and RENEWAL MATK +5/lv; party cast)
//   PR_SUFFRAGIUM   done (SC_SUFFRAGIUM: RENEWAL variable cast -(5+5*lv)%, UnitSkill.VfCastFix; party cast)
//   PR_ASPERSIO     done (SC_ASPERSIO: holy weapon; offensive on undead, 40 base damage)
//   PR_BENEDICTIO   done (two acolyte partners left and right, 10 SP each; SC_BENEDICTIO holy armor; hurts undead / demons)
//   PR_SANCTUARY    done (ground unit: heals 100*lv (777 from lv 7) a second, hurts undead / demons lv+3 times)
//   PR_SLOWPOISON   done (SC_SLOWPOISON stops poison damage; natural regen is not ported)
//   PR_STRECOVERY   done (ends the body states; blinds undead after 1 s)
//   PR_KYRIE        done (SC_KYRIE: absorbs weapon hits, Battle/StatusDamage.cs)
//   PR_MAGNIFICAT   done (SC_MAGNIFICAT; its SP regen x2 waits for natural regen)
//   PR_GLORIA       done (SC_GLORIA: LUK +30; party cast)
//   PR_LEXDIVINA    done (silence after 1 s through SkillTimers, or ends silence)
//   PR_TURNUNDEAD   done (undead only; Renewal chance / damage in MagicAttack)
//   PR_LEXAETERNA   done (SC_AETERNA doubles the next hit, Battle/StatusDamage.cs; not on frozen / stoned targets)
//   PR_MAGNUS       done (ground unit, RENEWAL hits every enemy; +30% on undead / demons)
//   PR_REDEMPTIO    done (RENEWAL: revives dead party members at 50%, caster to 1 HP; resurrection_exp left out)
// Left out: status_isimmune (Golden Thief Bug card), SC_NETHERWORLD / SC_NORECOVER_STATE / SC_WHITEIMPRISON ends
// (later jobs), the Mercenary Aspersio rule. Redemptio's revive (SC_HELLPOWER, pvp_point, resurrection_exp) is
// AcolyteSkills.Revive.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

public static class PriestSkills
{
    private const long MapIdAcolyte = 0x4;

    public static void Register(Action<SkillImpl> add)
    {
        add(new PartyStatus(SkillIds.PR_IMPOSITIO));
        add(new PartyStatus(SkillIds.PR_SUFFRAGIUM));
        add(new PartyStatus(SkillIds.PR_GLORIA));
        add(new PartyStatus(SkillIds.PR_MAGNIFICAT));
        add(new Aspersio());
        add(new Benedictio());
        add(new MageSkills.GroundUnit(SkillIds.PR_SANCTUARY));
        add(new StatusSkillImpl(SkillIds.PR_SLOWPOISON));
        add(new StatusRecovery());
        add(new Kyrie());
        add(new LexDivina());
        add(new TurnUndead());
        add(new StatusSkillImpl(SkillIds.PR_LEXAETERNA));
        add(new Magnus());
        add(new Redemptio());
    }

    private static bool UndeadOrDemon(MapInstance map, Unit bl)
    {
        var ts = Combat.StatusOf(bl);
        return StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || ts.Race == RcDemon;
    }

    /// <summary>party_foreachsamemap(skill_area_sub, sd, range, ..., flag | BCT_PARTY | 1, skill_castend_nodamage_id).</summary>
    internal static int ForEachPartyMember(MapInstance map, Player sd, int range, Action<Player> func)
    {
        var pid = sd.Character.PartyId;
        var count = 0;
        foreach (var m in map.Units.OfType<Player>().Where(m => m.Character.PartyId == pid).ToList())
        {
            if (range != 0 && (Math.Abs(m.X - sd.X) > range || Math.Abs(m.Y - sd.Y) > range)) continue;
            count++;
            func(m);
        }
        return count;
    }

    /// <summary>Gloria, Impositio Manus, Magnificat and (RENEWAL) Suffragium: the status on every party member near.</summary>
    public sealed class PartyStatus(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                // animations don't play when outside visible range
                if (Combat.CheckDistance(src, target, MapInstance.AreaSize)) UnitSkill.NoDamage(map, target, target, SkillId, lv);
                var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
                if (type >= 0) StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    public sealed class Aspersio() : SkillImpl(SkillIds.PR_ASPERSIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player && target is Mob)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv, false);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, Sc.Aspersio, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    public sealed class Benedictio() : SkillImpl(SkillIds.PR_BENEDICTIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!UndeadOrDemon(map, target))
                UnitSkill.NoDamage(map, src, target, SkillId, lv,
                    StatusChange.ScStart1(map, src, target, Sc.Benedictio, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // should attack undead and demons
            if (UndeadOrDemon(map, target))
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = src.Id;
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var p in map.UnitsInRange(x, y, i, mobs: false).OfType<Player>().Where(p => p.X >= x - i && p.X <= x + i && p.Y >= y - i && p.Y <= y + i).ToList())
            {
                if (!SkillAttack.CheckTarget(src, p, flag | SkillFlag.BctAll | 1)) continue; // BL_PC, BCT_ALL
                UnitSkill.CastEndNoDamageId(map, src, p, SkillId, lv, tick, flag | SkillFlag.BctAll | 1);
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
        }

        // skill_check_condition_castbegin (skill.cpp:8545-8550): two partners needed
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (Partners(map, p, charge: false) >= 2) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        // skill_check_condition_castend (skill.cpp:9381-9383): the partners pay 10 SP
        public override bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv)
        {
            Partners(map, p, charge: true);
            return true;
        }

        /// <summary>skill_check_pc_partner for Benedictio: acolyte-class players standing left and right of the priest.</summary>
        // Ported from rathena src/map/skill.cpp:7905-8070 (commit 1c33058), GPL-3.0
        private static int Partners(MapInstance map, Player sd, bool charge)
        {
            var data = map.Data!;
            if (data.Battle.Get("player_skill_partner_check", 1) == 0 || sd.HasPermission(data.Groups, PcPermission.SkillUnconditional))
                return 99; // as if there were infinite partners
            var found = new List<Player>();
            foreach (var tsd in map.UnitsInRange(sd.X, sd.Y, 1, mobs: false).OfType<Player>().Where(t => Combat.CheckDistance(sd, t, 1)).ToList())
            {
                if (found.Count >= 2) break; // two companions for Benedictio
                if (tsd == sd || tsd.IsDead || tsd.Sc.CantCast > 0) continue;
                var dir = SkillUnits.CalcDirXy(sd.X, sd.Y, tsd.X, tsd.Y, (int)sd.Dir);
                dir = ((int)sd.Dir + dir) % 8; // adjusted to the direction the priest faces
                var mapId = data.Jobs.Get(tsd.Character.Class)?.MapId ?? 0;
                if ((mapId & JobDb.FirstMask) == MapIdAcolyte && dir is 2 or 6 && sd.Character.Sp >= 10) found.Add(tsd);
            }
            if (charge)
                foreach (var tsd in found) StatusChange.Charge(map, tsd, 0, 10);
            return found.Count;
        }
    }

    public sealed class StatusRecovery() : SkillImpl(SkillIds.PR_STRECOVERY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // status_isimmune is 0 (no Golden Thief Bug card bonus yet)
            if (UndeadOrDemonUndead(map, target))
                SkillTimers.Add(map, src, tick + 1000, target.Id, 0, 0, SkillId, lv, 100, flag);
            else
            {
                // bodystate is reset to "normal" for non-undead
                foreach (var t in new[] { Sc.Stone, Sc.Freeze, Sc.Stun, Sc.Sleep, Sc.StoneWait, Sc.Burning })
                    StatusChange.End(map, target, t); // SC_WHITEIMPRISON is a later status
                // resetting bodystate to normal always also resets the monster AI to idle
                if (target is Mob md) MobAi.UnlockTarget(map, md, tick);
            }
            // SC_NETHERWORLD and SC_NORECOVER_STATE end too (later statuses, not ported)
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }

        private static bool UndeadOrDemonUndead(MapInstance map, Unit bl)
        {
            var ts = Combat.StatusOf(bl);
            return StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle);
        }
    }

    public sealed class Kyrie() : SkillImpl(SkillIds.PR_KYRIE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, target, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, Sc.Kyrie, 100, lv, UnitSkill.Time(map, SkillId, lv)));
    }

    public sealed class LexDivina() : SkillImpl(SkillIds.PR_LEXDIVINA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(Sc.Silence)) StatusChange.End(map, target, Sc.Silence);
            else SkillTimers.Add(map, src, tick + 1000, target.Id, 0, 0, SkillId, lv, 100, flag);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class TurnUndead() : SkillImpl(SkillIds.PR_TURNUNDEAD)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var ts = Combat.StatusOf(target);
            if (!StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle)) return;
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
        }

        // skill_check_target (skill.cpp:4669-4675)
        public override SkillFail? CheckTarget(Unit src, Unit target)
        {
            var ts = Combat.StatusOf(target);
            return target.Map?.Data is { } data && !StatusChange.IsUndead(ts.Race, ts.DefEle, data.Battle) ? SkillFail.Max : null;
        }
    }

    public sealed class Magnus() : SkillImpl(SkillIds.PR_MAGNUS)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var bc = target.Unit?.Map?.Data?.Battle;
            if ((bc is not null && StatusChange.IsUndead(target.Race, target.DefElement, bc)) || target.Race == RcDemon) ratio += 30;
        }
    }

    public sealed class Redemptio() : SkillImpl(SkillIds.PR_REDEMPTIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is not null && (flag & 1) == 0)
            {
                if ((sd.Character.PartyId ?? 0) == 0)
                {
                    UnitSkill.Fail(sd, SkillId);
                    return;
                }
                SkillAttack.AreaTemp[0] = 0;
                ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                    m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
                if (SkillAttack.AreaTemp[0] == 0)
                {
                    UnitSkill.Fail(sd, SkillId);
                    return;
                }
                // RENEWAL: no EXP penalty and the SP stays
                var hp = Combat.Hp(src);
                if (hp > 1) Combat.StatusDamage(map, null, src, hp - 1, 0); // status_set_hp(src, 1, 0)
                return;
            }
            if (!(target.IsDead && (flag & 1) != 0)) return; // invalid target, skip resurrection
            // revive: count it in, then the Resurrection code at level 3
            SkillAttack.AreaTemp[0]++;
            AcolyteSkills.Revive(map, src, target, 3, SkillId); // Resurrection level 3 (redemptio.cpp:52-90)
        }
    }
}
