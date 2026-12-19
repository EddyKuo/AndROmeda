// Acolyte skills. Ported from rathena src/map/skills/acolyte/ruwach.cpp, pneuma.cpp, teleport.cpp, heal.cpp,
// incagi.cpp, decagi.cpp, holywater.cpp, crucis.cpp, angelus.cpp, blessing.cpp, cure.cpp, resurrection.cpp and
// warpportal.cpp (commit 1c33058), GPL-3.0. AL_DP / AL_DEMONBANE are passives (StatusCalcPort, WeaponAttack.AddMastery).
// The Teleport / Warp Portal menu and the memo points are in WarpMenu.cs.
// Teleport levels 1-2 stop on MF_NOTELEPORT maps and in a duel without duel_allow_teleport (teleport.cpp:9-17; a monster's
// Teleport: Units/MobSkills.cs UnitWarp). heal_exp (Highness Heal only: heal.cpp never sets dstsd) and Resurrection's GvG / PvP point / Hell Power rules
// with resurrection_exp (resurrection.cpp:23-75) are HealExp and Revive below (both exp settings are 0 in battle/exp.conf).
// Left out: SC_CURSEDCIRCLE_ATKER, SC_CHANGEUNDEAD, Holy Water's Suiton removal.
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static class AcolyteSkills
{
    private const int ItemEmptyBottle = 713, ItemHolyWater = 523;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Ruwach());
        add(new MageSkills.GroundUnit(SkillIds.AL_PNEUMA));
        add(new Teleport());
        add(new WarpPortal());
        add(new Heal());
        add(new IncreaseAgi());
        add(new DecreaseAgi());
        add(new HolyWater());
        add(new Crucis());
        add(new Angelus());
        add(new Blessing());
        add(new Cure());
        add(new Resurrection());
    }

    public sealed class Ruwach() : SkillImpl(SkillIds.AL_RUWACH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, bl, SkillId, lv,
                StatusChange.ScStart2(map, src, bl, Sc.Ruwach, 100, lv, SkillId, UnitSkill.Time(map, SkillId, lv)));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 45;
    }

    public sealed class Teleport() : SkillImpl(SkillIds.AL_TELEPORT)
    {
        // Ported from rathena src/map/skills/acolyte/teleport.cpp castendNoDamageId (commit 1c33058), GPL-3.0
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd)
            {
                if (target is Mob tmd) MobSkills.UnitWarp(map, tmd, -1, -1); // unit_warp(target, -1, -1, -1, CLR_TELEPORT)
                return;
            }
            if (lv <= 2 && map.World is { } fw && fw.MapFlags.On(target.Map?.Name ?? map.Name, MapFlags.NoTeleport))
            {
                sd.Send(new Protocol.ZcNotifyMapinfo { Type = WarpMenu.CantTp }); // clif_skill_teleportmessage (teleport.cpp:9-12)
                return;
            }
            if (lv <= 2 && map.Data!.Battle.Get("duel_allow_teleport", 0) == 0 && PvpState.Of(sd).DuelGroup != 0)
            {
                // Duel: Can't use %s in duel. (teleport.cpp:13-17)
                var text = map.Data.Msg(365).Replace("%s", map.Data.Skills.Get(SkillId)?.Name ?? "");
                sd.Send(new Protocol.ZcNotifyPlayerchat { Message = System.Text.Encoding.Latin1.GetBytes(text) });
                return;
            }
            var skip = map.Data!.Battle.Get("skip_teleport_lv1_menu", 0) != 0;
            if (((sd.SkillState.SkillItem == SkillId || skip) && lv == 1) || lv == 3)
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
            List<string> maps = ["Random"];
            if (lv != 1) maps.Add(sd.Character.SaveMap);
            WarpMenu.Send(sd, SkillId, maps, lv);
        }
    }

    /// <summary>AL_WARP: the destination menu; the portal is placed when one is chosen (WarpMenu.CastEndMap).</summary>
    // Ported from rathena src/map/skills/acolyte/warpportal.cpp castendPos2 (commit 1c33058), GPL-3.0
    public sealed class WarpPortal() : SkillImpl(SkillIds.AL_WARP)
    {
        public override bool NoConsumeRequirement => true; // the gem is taken in skill_castend_map

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (src is Player sd) WarpMenu.Send(sd, SkillId, WarpMenu.WarpMaps(sd, lv), (x << 16) | y); // menuskill_val = the portal cell
        }
    }

    public sealed class Heal() : SkillImpl(SkillIds.AL_HEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            var heal = MagicAttack.Heal(Combat.Side(src), Combat.Side(bl), map.Data!, new MapBattleRandom(map.Random), SkillId, lv, heal: true);
            var dst = HealTarget(map, src, bl, ref heal);
            StatusChange.End(map, dst, SummonerSc.BiteScar); // heal.cpp:42
            UnitSkill.NoDamage(map, src, dst, SkillId, heal);
            heal = NinjaGunHooks.HealOrDamage(bl, heal); // SC_AKAITSUKI of the first target (heal.cpp:44-45)
            // heal.cpp:17 (rathena 1c33058): dstsd starts as nullptr and only Kaite's bounce sets it (to the caster), so
            // the heal_exp test at heal.cpp:52 never passes for AL_HEAL. Live (batch 19, heal_exp 100): rathena gave no job
            // EXP for healing another player. Highness Heal sets dstsd (highnessheal.cpp:23) and keeps HealExp.
            SkillHelpers.Heal(map, dst, heal, 0);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>heal_exp (heal.cpp:52-58, highnessheal.cpp:49-55): a player healing another player gets heal_exp % of the HP
    /// healed as job EXP (at least 1). battle/exp.conf has heal_exp: 0, so this only runs when a server turns it on.</summary>
    public static void HealExp(MapInstance map, Unit src, Unit dst, int heal, int healed)
    {
        if (src is not Player sd || dst is not Player dstsd || heal <= 0 || sd == dstsd || map.Data is not { } data) return;
        var rate = data.Battle.Get("heal_exp", 0);
        if (rate <= 0) return;
        var jexp = (long)healed * rate / 100;
        if (jexp <= 0) jexp = 1;
        Experience.Gain(sd, data, 0, jexp); // pc_gainexp(sd, bl, 0, heal_get_jobexp, 0)
    }

    /// <summary>The revive part of ALL_RESURRECTION, which PR_REDEMPTIO falls through to at level 3 (resurrection.cpp:23-75,
    /// redemptio.cpp:55-90): not on GvG / battleground maps, SC_HELLPOWER shows the animation only, a player with negative
    /// PvP points on a PvP map stays dead, bRestartFullRecover revives at full, and resurrection_exp rewards the caster.</summary>
    public static void Revive(MapInstance map, Unit src, Unit target, int lv, int skillId)
    {
        var sd = src as Player;
        var tmap = target.Map?.Name ?? map.Name;
        if (map.World is { } w && (WoeBattle.FlagGvg2(w, tmap) || w.MapFlags.On(tmap, MapFlags.Battleground)))
        {
            if (sd is not null) UnitSkill.Fail(sd, skillId); // no reviving in WoE grounds
            return;
        }
        if (!target.IsDead || target is not Player dstsd) return;
        if (map.Data is not { } data) return;
        if (target.Sc.Has(data.StatusChanges.IdOf("SC_HELLPOWER")))
        {
            UnitSkill.NoDamage(map, src, target, SkillIds.ALL_RESURRECTION, lv);
            return;
        }
        if (map.World is { } pw && pw.MapFlags.On(tmap, MapFlags.Pvp) && PvpState.Of(dstsd).Point < 0) return;
        int per = lv switch { 1 => 10, 2 => 30, 3 => 50, 4 => 80, _ => 0 }, sper = 0;
        if (dstsd.Status.Bonus.RestartFullRecover) per = sper = 100;
        if (!PlayerCommands.Revive(map, dstsd, per, sper)) return;
        UnitSkill.NoDamage(map, src, target, SkillIds.ALL_RESURRECTION, lv); // both Redemptio and Res show this animation
        var rexp = data.Battle.Get("resurrection_exp", 0);
        if (sd is null || rexp <= 0) return;
        long exp = 0, jexp = 0;
        int blv = dstsd.Character.BaseLevel - sd.Character.BaseLevel, jlv = dstsd.Character.JobLevel - sd.Character.JobLevel;
        if (blv > 0 && Experience.NextBaseExp(dstsd, data) != 0)
            exp = Math.Max(1, (long)(dstsd.Character.BaseExp * blv * rexp / 1000000.0));
        if (jlv > 0 && Experience.NextJobExp(dstsd, data) != 0)
            // rathena multiplies by the base level gap here (resurrection.cpp:67), a bug; the job level gap is used
            // (刻意不同, user decision 2026-12-19, docs/4-status/42-coverage/426-rathena-diff.md §7.2)
            jexp = Math.Max(1, (long)(dstsd.Character.JobExp * jlv * rexp / 1000000.0));
        if (exp > 0 || jexp > 0) Experience.Gain(sd, data, exp, jexp);
    }

    /// <summary>
    /// The target checks shared by AL_HEAL, AB_HIGHNESSHEAL and HLIF_HEAL (heal.cpp:21-40, highnessheal.cpp:25-41,
    /// homunculus_healingtouch.cpp:21-40): status_isimmune, the Emperium and battleground monsters heal 0; SC_KAITE on the
    /// target (unless the caster has MD_STATUSIMMUNE) bounces the heal back to the caster, or voids it on yourself; SC_BERSERK
    /// and SC_SATURDAYNIGHTFEVER heal 0. Returns the unit that gets the heal.
    /// </summary>
    public static Unit HealTarget(MapInstance map, Unit src, Unit bl, ref int heal)
    {
        if (RebellionSkills.StatusIsImmune(map, bl) != 0 || bl is Mob { Data.Id: 1288 /* MOBID_EMPERIUM */ } or Mob { Data.Class: Data.MobClass.Battlefield })
            heal = 0;
        var tsc = bl.Sc;
        if (tsc.Empty) return bl;
        if (tsc.Get(MagicReflect.ScKaite) is { } kaite && !(src is Mob sm && (sm.Mode & Data.MobMode.StatusImmune) != 0)) // bounce back heal
        {
            if (--kaite.Val2 <= 0) StatusChange.End(map, bl, MagicReflect.ScKaite);
            if (src == bl) heal = 0; // healing yourself under Kaite voids the heal
            else return src;
        }
        else if (tsc.Has(ScBerserk) || tsc.Has(MinstrelSc.SaturdayNightFever)) heal = 0; // displays 0 when healing
        return bl;
    }

    public sealed class IncreaseAgi() : SkillImpl(SkillIds.AL_INCAGI)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            StatusChange.ScStart1(map, src, bl, Sc.IncreaseAgi, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    public sealed class DecreaseAgi() : SkillImpl(SkillIds.AL_DECAGI)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            var s = Combat.StatusOf(src);
            UnitSkill.NoDamage(map, src, bl, SkillId, lv,
                StatusChange.ScStart1(map, src, bl, Sc.DecreaseAgi, 50 + lv * 3 + (SkillHelpers.Level(src) + s.Int) / 5, lv,
                    UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>AL_HOLYWATER: skill_produce_mix of one Holy Water from an Empty Bottle (produce_db); cast only in water (ST_WATER).</summary>
    public sealed class HolyWater() : SkillImpl(SkillIds.AL_HOLYWATER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            // skill_produce_mix(sd, AL_HOLYWATER, ITEMID_HOLY_WATER, 0, 0, 0, 1, -1) takes the produce_db materials (the
            // Empty Bottle): rathena src/map/skills/acolyte/holywater.cpp:12-27 (commit 1c33058), GPL-3.0
            if (ProduceMix.Produce(map, sd, SkillId, ItemHolyWater, 0, 0, 0, 1))
                UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            else UnitSkill.Fail(sd, SkillId);
            _ = ItemEmptyBottle;
        }
    }

    public sealed class Crucis() : SkillImpl(SkillIds.AL_CRUCIS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, bl, Sc.SignumCrucis, 25 + lv * 4 + SkillHelpers.Level(src) - SkillHelpers.Level(bl), lv,
                    UnitSkill.Time(map, SkillId, lv));
                return;
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
        }
    }

    public sealed class Angelus() : SkillImpl(SkillIds.AL_ANGELUS)
    {
        // Ported from rathena src/map/skills/acolyte/angelus.cpp castendNoDamageId (commit 1c33058), GPL-3.0
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            var pid = (src as Player)?.Character.PartyId ?? 0;
            if (src is not Player || pid == 0 || (flag & 1) != 0)
            {
                // animations don't play when outside visible range
                if (Combat.CheckDistance(src, bl, 14)) UnitSkill.NoDamage(map, bl, bl, SkillId, lv);
                StatusChange.ScStart1(map, src, bl, Sc.Angelus, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            // party_foreachsamemap(skill_area_sub, ..., BCT_PARTY | 1): every party member on the map in the splash square
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var m in map.Units.OfType<Player>().Where(m => m.Character.PartyId == pid).ToList())
            {
                if (range != 0 && (Math.Abs(m.X - src.X) > range || Math.Abs(m.Y - src.Y) > range)) continue;
                UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1);
            }
        }
    }

    public sealed class Blessing() : SkillImpl(SkillIds.AL_BLESSING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            StatusChange.ScStart1(map, src, bl, Sc.Blessing, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    public sealed class Cure() : SkillImpl(SkillIds.AL_CURE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            StatusChange.End(map, bl, Sc.Silence);
            StatusChange.End(map, bl, Sc.Blind);
            StatusChange.End(map, bl, Sc.Confusion);
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
        }
    }

    public sealed class Resurrection() : SkillImpl(SkillIds.ALL_RESURRECTION)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var ts = Combat.StatusOf(target);
            if (!StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle)) return;
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            Revive(map, src, target, lv, SkillId);
        }
    }
}
