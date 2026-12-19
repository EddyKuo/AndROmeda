// CR_DEVOTION (Sacrifice). Ported from rathena src/map/skills/swordman/sacrifice.cpp (commit 1c33058), GPL-3.0, with:
// src/map/battle.cpp:414-452 (battle_delay_damage: a devoted target takes no damage while the Crusader is in range),
// 7431-7471 (battle_weapon_attack: the Crusader takes the hit), src/map/skill.cpp:3158-3230 (skill_attack: the same for
// skills), src/map/status.cpp:11460-11480 (SC_DEVOTION start: the target gets the Crusader's guard statuses), 10855-10870,
// 10955-10966, 11298-11309, 11320-11329 (SC_ENDURE / SC_REFLECTSHIELD / SC_AUTOGUARD / SC_DEFENDER passed on to the
// devoted), 13566-13600 (their end, and the SC_DEVOTION end that frees the slot), src/map/pc.cpp:9795-9802 (pc_dead
// ends every link), src/map/clif.cpp:8482-8513 (clif_devotion, ZC_DEVOTIONLIST) and 5016-5025 (the links shown to a
// player coming into view).
// Absorb also covers SC_WATER_SCREEN_OPTION (battle.cpp:429-434, the spirit side is in ElementalSkills.cs).
// Mercenary ML_DEVOTION (devotion_flag): the mercenary takes its master's hits (battle.cpp:414-452, 7438-7443, skill.cpp:3197-3201),
// clif.cpp:8490-8496 (its link), status.cpp:10855-10866 / 10955-10966 / 11298-11309 (SC_ENDURE / SC_REFLECTSHIELD /
// SC_AUTOGUARD passed to the master), 13578-13582 and 13584-13594 (their end, the devotion_flag reset); the cast is in
// MercenarySkills.Sacrifice.
// Left out: SC_REBOUND_S (third job), devotion_rdamage (reflected magic sent
// to the Crusader; default 0), the guard effect shown on the Crusader for Auto
// Guard (battle.cpp:1536-1547).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class Devotion
{
    public const int Sc = 134; // SC_DEVOTION
    public const int Max = 5; // MAX_DEVOTION

    public sealed class Sacrifice() : SkillImpl(SkillIds.CR_DEVOTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var data = map.Data!;
            if (target is not Player dstsd) { UnitSkill.Fail(sd, SkillId); return; } // Only players can be devoted
            var diff = Math.Abs(SkillHelpers.Level(src) - dstsd.Character.BaseLevel);
            if (diff > data.Battle.Get("devotion_level_difference", 10) // Level difference requeriments
                || (dstsd.Sc.Get(Sc) is { } other && other.Val1 != src.Id) // Cannot Devote a player devoted from another source
                || data.Jobs.IsJob(data.Jobs.Get(dstsd.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "CRUSADER")) // Crusader Cannot be devoted
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            var links = Links(sd);
            var count = Math.Min(lv, Max);
            var i = Array.IndexOf(links, target.Id, 0, count);
            if (i < 0)
            {
                i = Array.IndexOf(links, 0, 0, count);
                if (i < 0) { UnitSkill.Fail(sd, SkillId); return; } // No free slots, skill Fail
            }
            links[i] = target.Id;
            var range = SkillTree.Range2(src, data.Skills.Get(SkillId)!, lv, data);
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart4(map, src, target, Sc, 10000, src.Id, i, range, 0, UnitSkill.Time2(map, SkillId, lv)));
            Send(map, sd, null);
        }
    }

    /// <summary>sd->devotion[]: the ids of the devoted players.</summary>
    public static int[] Links(Player sd) => sd.SkillState.Devotion;

    /// <summary>clif_devotion for a mercenary (BL_MER): the master when devotion_flag is set, the ML_DEVOTION range.</summary>
    public static void Send(MapInstance map, Mercenary md, Player? to)
    {
        var data = map.Data!;
        var packet = new ZcDevotionlist
        {
            SrcId = (uint)md.Id, Target0 = md.DevotionFlag ? (uint)md.Owner.Id : 0,
            Range = (ushort)(data.Skills.Get(MercenarySkills.ML_DEVOTION) is { } s
                ? SkillTree.Range2(md, s, MercenarySkills.CheckSkill(md, MercenarySkills.ML_DEVOTION), data) : 0),
        };
        if (to is not null) to.Send(packet);
        else map.SendArea(md.X, md.Y, packet);
    }

    /// <summary>clif_devotion: ZC_DEVOTIONLIST to the area, or to one player.</summary>
    public static void Send(MapInstance map, Player sd, Player? to)
    {
        var l = Links(sd);
        var data = map.Data!;
        var packet = new ZcDevotionlist
        {
            SrcId = (uint)sd.Id, Target0 = (uint)l[0], Target1 = (uint)l[1], Target2 = (uint)l[2], Target3 = (uint)l[3], Target4 = (uint)l[4],
            Range = (ushort)SkillTree.Range2(sd, data.Skills.Get(SkillIds.CR_DEVOTION)!, SkillTree.Check(sd, SkillIds.CR_DEVOTION), data),
        };
        if (to is not null) to.Send(packet);
        else map.SendArea(sd.X, sd.Y, packet);
    }

    /// <summary>clif_getareachar_pc: the links of a player coming into view (clif.cpp:5016-5025).</summary>
    public static void Seen(MapInstance map, Player viewer, Unit other)
    {
        if (other is not Player dst) return;
        if (Array.IndexOf(Links(viewer), dst.Id) >= 0) Send(map, viewer, viewer); // display link (sd - dstsd) to sd
        if (Links(dst).Any(id => id > 0)) Send(map, dst, viewer); // display links (dstsd - devotees) to sd
        if (dst.Sc.Get(Sc) is { } sce && map.Find(sce.Val1) is Player d) Send(map, d, viewer); // display link (dstsd - crusader) to sd
        else if (dst.Sc.Get(Sc) is { } msce && map.Find(msce.Val1) is Mercenary md) Send(map, md, viewer);
    }

    /// <summary>The Crusader (or the master's mercenary) that takes the hits for target, or null (the link and the range are checked).</summary>
    public static Unit? Protector(MapInstance map, Unit target)
    {
        if (target.Sc.Get(Sc) is not { } sce) return null;
        var d = map.Find(sce.Val1);
        var linked = d switch
        {
            Mercenary md => md.Owner.Id == target.Id,
            Player pd => sce.Val2 is >= 0 and < Max && Links(pd)[sce.Val2] == target.Id,
            _ => false,
        };
        return linked && Combat.CheckDistance(target, d!, sce.Val3) ? d : null;
    }

    /// <summary>
    /// battle_delay_damage: a devoted target with its Crusader in range takes no damage (Reflect Shield's own hit
    /// excepted); a Def hit becomes Block so casting is not cancelled.
    /// </summary>
    public static void Absorb(MapInstance map, Unit target, int skillId, ref long damage, ref DamageLevel dmgLv)
    {
        if (damage <= 0 || skillId == SkillIds.CR_REFLECTSHIELD) return;
        var devoted = target.Sc.Get(Sc) is { Val1: not 0 } sce && map.Find(sce.Val1) is { } d && Combat.CheckDistance(target, d, sce.Val3);
        if (!devoted && ElementalSkills.WaterScreenHolder(map, target) is null) return; // e_tbl: SC_WATER_SCREEN_OPTION (battle.cpp:429-434)
        if (target is Player tsd && Sitting.IsSitting(tsd) && map.Data!.Battle.Get("devotion_standup_fix", 1) != 0)
        {
            Sitting.SetStand(map, tsd, true);
            Sitting.SkillSit(map, tsd, false);
        }
        damage = 0;
        if (dmgLv == DamageLevel.Def) dmgLv = DamageLevel.Block;
    }

    /// <summary>
    /// battle_weapon_attack / skill_attack after the hit: the Crusader takes the damage (shown on the Crusader), or the
    /// link breaks. Returns false when the link broke (skill_attack then hits the target directly).
    /// </summary>
    public static bool Redirect(MapInstance map, Unit src, Unit target, long damage, int amotion, int dmotion, bool weapon)
    {
        if (!target.Sc.Has(Sc)) return true;
        if (Protector(map, target) is not { } d)
        {
            StatusChange.End(map, target, Sc);
            return false;
        }
        if (damage <= 0 && weapon) return true; // Only trigger if the devoted player was hit
        if (weapon && d is Player dsd && Sitting.IsSitting(dsd)) // The devoting player needs to stand up
        {
            Sitting.SetStand(map, dsd, true);
            Sitting.SkillSit(map, dsd, false);
        }
        damage = ImperialGuardSkills.ReboundShield(d, damage); // SC_REBOUND_S (battle.cpp:7462-7463, skill.cpp:3209-3210)
        Combat.ClifDamage(map, d, d, map.Now, weapon ? amotion : 0, weapon ? dmotion : 0, damage, weapon ? 1 : 0, DamageType.Normal, 0, false);
        Combat.StatusDamage(map, src, d, damage, 0); // battle_fix_damage
        return true;
    }

    /// <summary>SC_DEVOTION start: the target gets the Crusader's guard statuses (status.cpp:11460-11480).</summary>
    public static void Started(MapInstance map, Unit bl, int crusaderId)
    {
        if (map.Find(crusaderId) is not { } d || d.Sc.Empty) return;
        int[] types = [Status.Sc.AutoGuard, Status.Sc.Defender, Status.Sc.ReflectShield, Status.Sc.Endure];
        var i = map.World is { } w && (WoeBattle.FlagGvg2(w, map.Name) || w.MapFlags.On(map.Name, MapFlags.Battleground)) ? 2 : 3;
        for (; i >= 0; i--)
        {
            var type2 = types[i];
            if (d.Sc.Get(type2) is not { } e) continue;
            var skill = map.Data!.StatusChanges.Get(type2)?.Skill ?? 0;
            StatusChange.Start(map, d, bl, type2, 10000, e.Val1, 0, 0, type2 == Status.Sc.ReflectShield ? 1 : 0,
                UnitSkill.Time(map, skill, e.Val1), type2 == Status.Sc.Defender ? ScStart.NoAvoid : ScStart.NoAvoid | ScStart.NoIcon);
        }
    }

    /// <summary>The Crusader's guard status passed on to the devoted (SC_ENDURE / REFLECTSHIELD / AUTOGUARD / DEFENDER).</summary>
    public static void Share(MapInstance map, Unit? src, Unit bl, int type, int val1, int val2, int val3, int val4, long tick, ScStart flag)
    {
        if ((flag & ScStart.NoAvoid) != 0) return;
        if (type == Status.Sc.Endure && (val4 != 0 || (map.World is { } w
                && (WoeBattle.FlagGvg2(w, map.Name) || w.MapFlags.On(map.Name, MapFlags.Battleground)))))
            return;
        if (bl is Mercenary { DevotionFlag: true } md && md.Owner.Map == map) // the mercenary devoting its master (Defender is not passed)
        {
            var master = md.Owner;
            switch (type)
            {
                case Status.Sc.Endure: StatusChange.Start(map, src, master, type, 10000, val1, val2, val3, val4, tick, ScStart.NoAvoid | ScStart.NoIcon); break;
                case Status.Sc.ReflectShield: StatusChange.Start(map, src, master, type, 10000, val1, val2, 0, 1, tick, ScStart.NoAvoid | ScStart.NoIcon); break;
                case Status.Sc.AutoGuard: StatusChange.Start(map, src, master, type, 10000, val1, val2, 0, 0, tick, ScStart.NoAvoid | ScStart.NoIcon); break;
            }
            return;
        }
        if (bl is not Player sd) return;
        foreach (var id in Links(sd))
        {
            if (id == 0 || map.Find(id) is not Player tsd) continue;
            switch (type)
            {
                case Status.Sc.Endure: StatusChange.Start(map, src, tsd, type, 10000, val1, val2, val3, val4, tick, ScStart.NoAvoid | ScStart.NoIcon); break;
                case Status.Sc.ReflectShield: StatusChange.Start(map, src, tsd, type, 10000, val1, val2, 0, 1, tick, ScStart.NoAvoid | ScStart.NoIcon); break;
                case Status.Sc.AutoGuard: StatusChange.Start(map, src, tsd, type, 10000, val1, val2, 0, 0, tick, ScStart.NoAvoid | ScStart.NoIcon); break;
                case Status.Sc.Defender: StatusChange.Start(map, src, tsd, type, 10000, val1, val2, val3, val4, tick, ScStart.NoAvoid); break;
            }
        }
    }

    /// <summary>status_change_end: the Crusader's guard ends on the devoted too; SC_DEVOTION frees its slot.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case Status.Sc.Defender or Status.Sc.ReflectShield or Status.Sc.AutoGuard when bl is Player sd: // Clear Status from others
                foreach (var id in Links(sd))
                    if (id != 0 && map.Find(id) is Player tsd && tsd.Sc.Has(e.Type)) StatusChange.End(map, tsd, e.Type);
                break;
            case Status.Sc.Defender or Status.Sc.ReflectShield or Status.Sc.AutoGuard or Status.Sc.Endure
                when bl is Mercenary { DevotionFlag: true } md: // Clear Status from Master
                if (md.Owner.Map == map && md.Owner.Sc.Has(e.Type)) StatusChange.End(map, md.Owner, e.Type);
                break;
            case Sc:
                if (map.Find(e.Val1) is Player d)
                {
                    if (e.Val2 is >= 0 and < Max) Links(d)[e.Val2] = 0;
                    Send(map, d, null);
                }
                else if (map.Find(e.Val1) is Mercenary md2)
                {
                    md2.DevotionFlag = false;
                    Send(map, md2, null);
                }
                break;
        }
    }

    /// <summary>pc_dead: every link of a dying Crusader ends.</summary>
    public static void Died(MapInstance map, Player sd)
    {
        var l = Links(sd);
        for (var k = 0; k < Max; k++)
        {
            if (l[k] == 0) continue;
            if (map.Find(l[k]) is Player devsd) StatusChange.End(map, devsd, Sc);
            l[k] = 0;
        }
    }
}
