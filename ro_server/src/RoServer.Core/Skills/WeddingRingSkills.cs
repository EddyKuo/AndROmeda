// The wedding ring and family skills besides the call skills (WeddingSkills.cs): WE_MALE, WE_FEMALE, WE_ONEFOREVER,
// WE_CALLALLFAMILY (the rings' item scripts) and WE_BABY, WE_CHEERUP (an adopted baby). Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/skills/other/iwillprotectyou.cpp, ilookuptoyou.cpp, oneforever.cpp, callallfamily.cpp, baby.cpp, cheerup.cpp;
//   src/map/unit.cpp:2158-2168 (WE_MALE / WE_FEMALE always target the online partner);
//   src/map/skill.cpp:887-892 (WE_CALLALLFAMILY not on MF_NOTELEPORT maps), 4404 (WE_ONEFOREVER may target the dead);
//   src/map/status.cpp:6805-7153 (SC_CHEERUP +3 to every stat), db/re/status.yml Protectexp (NoDeathPenalty).
// Differences: WE_BABY looks for the parents on the baby's map only (rathena's check_distance_bl compares cells and
// sc_starts a parent wherever it is); WE_ONEFOREVER leaves out the PvP-point and restart_full_recover cases.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class WeddingRingSkills
{
    public const int WE_MALE = 334, WE_FEMALE = 335, WE_BABY = 408, WE_CALLALLFAMILY = 5063, WE_ONEFOREVER = 5064, WE_CHEERUP = 5065;
    public const int ScProtectExp = 107, ScCheerUp = 685; // SC_PROTECTEXP, SC_CHEERUP (status.hpp)

    public static void Register(Action<SkillImpl> add)
    {
        add(new GiveShare(WE_MALE, hp: true));
        add(new GiveShare(WE_FEMALE, hp: false));
        add(new OneForever());
        add(new CallAllFamily());
        add(new Baby());
        add(new CheerUp());
    }

    /// <summary>unit_skilluse_id2 (unit.cpp:2158-2168): WE_MALE and WE_FEMALE always aim at the partner. Null = leave the
    /// target alone; 0 = no partner (the request is dropped); -1 = the partner is offline (clif_skill_fail, dropped).</summary>
    public static int? Target(MapInstance map, Player sd, int skillId)
    {
        if (skillId is not (WE_MALE or WE_FEMALE)) return null;
        if (sd.Character.PartnerId is not (> 0 and var partner)) return 0;
        return map.World?.OnlineByChar(partner)?.Id ?? -1;
    }

    /// <summary>SC_CHEERUP: +3 STR, AGI, VIT, INT, DEX and LUK (status_calc_str .. status_calc_luk).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (!sc.Has(ScCheerUp)) return;
        s.Str += 3; s.Agi += 3; s.Vit += 3; s.Int += 3; s.Dex += 3; s.Luk += 3;
    }

    /// <summary>SC_PROTECTEXP's NoDeathPenalty state (sc.cant.deathpenalty).</summary>
    public static bool NoDeathPenalty(Unit u) => u.Sc.Has(ScProtectExp);

    private static Player? Online(MapInstance map, int? charId) =>
        charId is > 0 and var id && map.World?.OnlineByChar(id) is { } p ? p : null;

    /// <summary>SkillIWillProtectYou / SkillILookUpToYou: the partner gets the same share of their Max HP (SP) that the
    /// skill cost the caster.</summary>
    public sealed class GiveShare(int skillId, bool hp) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (map.Data?.Skills.Get(SkillId) is not { } s) return;
            var i = Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1;
            var rate = Math.Abs(hp ? s.Require.HpRate[i] : s.Require.SpRate[i]);
            var cur = hp ? Combat.Hp(src) : (src as Player)?.Character.Sp ?? 0;
            var max = hp ? Combat.MaxHp(src) : (src as Player)?.Character.MaxSp ?? 0;
            if (rate == 0 || cur <= max / rate || target is not Player tp) return;
            var gain = (int)((long)(hp ? tp.Character.MaxHp : tp.Character.MaxSp) * rate / 100);
            UnitSkill.NoDamage(map, src, target, SkillId, PlayerCommands.Heal(map, tp, hp ? gain : 0, hp ? 0 : gain));
        }
    }

    /// <summary>SkillOneForever: revive the partner or the child at 30% HP. Not on GvG or battleground maps.</summary>
    public sealed class OneForever() : SkillImpl(WE_ONEFOREVER)
    {
        [ThreadStatic] private static bool _noConsume;
        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is not Player sd) return;
            var partner = Online(map, sd.Character.PartnerId);
            var child = Online(map, sd.Character.Child);
            var dstsd = target as Player;
            if (partner is null && child is null && dstsd is null)
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true; // SKILL_NOCONSUME_REQ
                return;
            }
            if (map.World is { } w && (WoeBattle.FlagGvg2(w, map.Name) || w.MapFlags.On(map.Name, MapFlags.Battleground)))
            {
                UnitSkill.Fail(sd, SkillId); // No reviving in WoE grounds!
                return;
            }
            if (dstsd is null || !dstsd.IsDead) return;
            var ts = Combat.StatusOf(dstsd);
            if (StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle)) return;
            if (dstsd.Sc.Has(NpcSc.HellPower)) return;
            if ((dstsd == partner || dstsd == child) && PlayerCommands.Revive(map, dstsd, 30, 0)) // only family members
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SkillCallAllFamily: the partner and the child on the caster's map and in the caster's party come to the
    /// caster's cell.</summary>
    public sealed class CallAllFamily() : SkillImpl(WE_CALLALLFAMILY)
    {
        [ThreadStatic] private static bool _noConsume;
        public override bool SkipConsume(Unit src) => _noConsume;

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (map.World is { } w && w.MapFlags.On(map.Name, MapFlags.NoTeleport))
            {
                p.Send(new ZcNotifyMapinfo { Type = WarpMenu.CantTp }); // clif_skill_teleportmessage(NOTIFY_MAPINFO_CANT_TP)
                return false;
            }
            return true;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is not Player sd || map.World is not { } w) return;
            var partner = Online(map, sd.Character.PartnerId);
            var child = Online(map, sd.Character.Child);
            if (partner is null && child is null)
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            foreach (var fam in new[] { partner, child })
                if (fam is not null && !fam.IsDead && fam.Map == map && fam.Character.PartyId == sd.Character.PartyId)
                    _ = w.WarpAsync(fam, map.Name, sd.X, sd.Y, map.Random); // pc_setpos CLR_TELEPORT
        }
    }

    /// <summary>SkillBaby: the baby stuns itself and its parents in sight (and in its party, when it has one) get
    /// SC_PROTECTEXP.</summary>
    public sealed class Baby() : SkillImpl(WE_BABY)
    {
        [ThreadStatic] private static bool _noConsume;
        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is not Player sd) return;
            var father = Online(map, sd.Character.Father);
            var mother = Online(map, sd.Character.Mother);
            var party = sd.Character.PartyId ?? 0;
            bool Near(Player? p) => p is not null && p.Map == map && Combat.CheckDistance(sd, p, MapInstance.AreaSize);
            if ((father is null && mother is null)
                || (party != 0 && (father is null || father.Character.PartyId != party) && (mother is null || mother.Character.PartyId != party))
                || (!Near(father) && !Near(mother)))
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            StatusChange.Start(map, src, target, Sc.Stun, 10000, lv, UnitSkill.Time2(map, SkillId, lv), ScStart.NoRateDef);
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? ScProtectExp;
            foreach (var parent in new[] { father, mother })
                if (parent is not null && parent.Map == map)
                    StatusChange.ScStart1(map, src, parent, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>SkillCheerUp: SC_CHEERUP on the baby's parents within the 7x7 area around it.</summary>
    public sealed class CheerUp() : StatusSkillImpl(WE_CHEERUP)
    {
        [ThreadStatic] private static bool _noConsume;
        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) _noConsume = false;
            if (src is not Player sd) return;
            var father = Online(map, sd.Character.Father);
            var mother = Online(map, sd.Character.Mother);
            var dstsd = target as Player;
            if (father is null && mother is null && dstsd is null)
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            if ((flag & 1) != 0)
            {
                if (dstsd is not null && (dstsd == father || dstsd == mother)) base.CastEndNoDamageId(map, src, target, lv, tick, flag);
                return;
            }
            var splash = map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 3;
            var f = flag | SkillFlag.BctAll | 1;
            SkillAttack.ForEachInRange(map, target, splash, src, f, bl =>
            {
                if (bl is Player) UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f);
            });
        }
    }
}
