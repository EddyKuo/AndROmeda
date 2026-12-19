// Hunter skills. Ported from rathena src/map/skills/archer/skidtrap.cpp, landmine.cpp, anklesnare.cpp,
// shockwavetrap.cpp, sandman.cpp, flasher.cpp, freezingtrap.cpp, blastmine.cpp, claymoretrap.cpp, removetrap.cpp,
// springtrap.cpp, detect.cpp, blitzbeat.cpp, phantasmicarrow.cpp and beaststrafing.cpp (commit 1c33058), GPL-3.0.
// Coverage (18 of 18 HT_ skills):
//   traps HT_SKIDTRAP, HT_LANDMINE, HT_ANKLESNARE, HT_SHOCKWAVE, HT_SANDMAN, HT_FLASHER, HT_FREEZINGTRAP, HT_BLASTMINE,
//   HT_CLAYMORETRAP (units in SkillUnits.cs); HT_REMOVETRAP, HT_SPRINGTRAP (aimed at a trap: UnitSkill.UseOnTrap);
//   HT_DETECTING, HT_BLITZBEAT, HT_PHANTASMIC, HT_POWER; passives HT_BEASTBANE (WeaponAttack.cs), HT_FALCON and
//   HT_STEELCROW (the Blitz Beat formula in MiscAttack.cs).
// HT_TALKIEBOX: CZ_USE_SKILL_TOGROUND_WITHTALKBOX2 (clif_parse_UseSkillToPosMoreInfo, clif.cpp:13041-13047, 13128-13148)
// keeps the text; the unit shows it with ZC_TALKBOX_CHATCONTENTS when stepped on (SkillUnits.cs).
// The automatic Blitz Beat is WindhawkSkills.NormalAttackTriggers; hidden traps (traps_setting) SkillUnits.Place / RevealTraps.
// Traps as targets are Skills/SkillUnitBlocks.cs. Left out: the Beast Strafing combo window after Double Strafe, the
// sc_start delay argument of the trap statuses, ZC_SKILL_UPDATE when an Ankle Snare catches something, skill units
// (and so hidden traps) shown to players who walk into sight after the unit was placed.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>A skill aimed at a skill unit (INF_TRAP_SKILL): castendNoDamageId with a BL_SKILL target.</summary>
public abstract class TrapTargetSkill(int skillId) : SkillImpl(skillId)
{
    public abstract void CastEndTrap(MapInstance map, Player sd, SkillUnitCell cell, SkillUnitGroup group, int lv, long tick);
}

public static class HunterSkills
{
    private const int ItemIdTrap = 1065;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Trap(SkillIds.HT_SKIDTRAP));
        add(new LandMine());
        add(new Trap(SkillIds.HT_ANKLESNARE));
        add(new ShockwaveTrap());
        add(new Sandman());
        add(new Flasher());
        add(new FreezingTrap());
        add(new Trap(SkillIds.HT_BLASTMINE));
        add(new Trap(SkillIds.HT_CLAYMORETRAP));
        add(new Trap(SkillIds.HT_TALKIEBOX));
        add(new RemoveTrap());
        add(new SpringTrap());
        add(new Detect());
        add(new SplashSkillImpl(SkillIds.HT_BLITZBEAT)); // SkillImplRecursiveDamageSplash
        add(new PhantasmicArrow());
        add(new BeastStrafing());
    }

    /// <summary>The trap skills: castendPos2 places the trap.</summary>
    // Ported from rathena src/map/clif.cpp:13041-13047 and 13128-13148 (commit 1c33058), GPL-3.0
    /// <summary>clif_parse_UseSkillToPosMoreInfo: keep the Talkie Box text, then the ground skill request.</summary>
    public static bool RequestWithText(MapInstance map, Player p, int skillId, int lv, int x, int y, byte[] contents)
    {
        if (Sitting.IsSitting(p)) return false; // clif_parse_UseSkillToPosMoreInfo: pc_issit
        var n = Array.IndexOf(contents, (byte)0);
        p.SkillState.Message = (n < 0 ? contents : contents[..n]).Take(79).ToArray(); // safestrncpy MESSAGE_SIZE
        return UnitSkill.RequestPos(map, p, skillId, lv, x, y);
    }

    public class Trap(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    public sealed class LandMine() : Trap(SkillIds.HT_LANDMINE)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 10, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class ShockwaveTrap() : Trap(SkillIds.HT_SHOCKWAVE)
    {
        // status_percent_damage(src, target, 0, -(15 * lv + 5), false): that much of the maximum SP
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is not Player p) return;
            var rate = 15 * lv + 5;
            var sp = rate > 99 ? p.Status.MaxSp : Math.Max(1, p.Status.MaxSp * rate / 100);
            sp = Math.Min(sp, p.Character.Sp);
            if (sp <= 0) return;
            p.Character.Sp -= sp;
            EnterSequence.Par(p, Sp.Sp_, p.Character.Sp);
        }
    }

    public sealed class Sandman() : Trap(SkillIds.HT_SANDMAN)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Sleep, 10 * lv + 40, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class Flasher() : Trap(SkillIds.HT_FLASHER)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Blind, 100, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class FreezingTrap() : Trap(SkillIds.HT_FREEZINGTRAP)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Freeze, 100, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class RemoveTrap() : TrapTargetSkill(SkillIds.HT_REMOVETRAP)
    {
        public override void CastEndTrap(MapInstance map, Player sd, SkillUnitCell cell, SkillUnitGroup group, int lv, long tick)
        {
            var data = map.Data!;
            // players can only remove their own traps or traps on Vs maps
            var vs = map.World is { } w && WoeBattle.FlagVs(w, map.Name);
            if ((group.SrcId == sd.Id || vs) && data.Skills.Get(group.SkillId) is { } sk && sk.Inf2.Contains("IsTrap"))
            {
                UnitSkill.NoDamageOnCell(map, sd, cell, SkillId, lv);
                if (!(group.UnitId == SkillUnits.UntUsedTraps || (group.UnitId == SkillUnits.UntAnkleSnare && group.Val2 != 0)))
                {
                    // prevent picking up expired traps
                    if (data.Battle.Get("skill_removetrap_type", 0) != 0)
                    {
                        // get back all items used to deploy the trap
                        for (var i = 0; i < sk.Require.ItemId.Length; i++)
                            if (sk.Require.ItemId[i] > 0)
                                GiveBack(map, sd, sk.Require.ItemId[i], sk.Require.Amount[i]);
                    }
                    else GiveBack(map, sd, group.ItemId != 0 ? group.ItemId : ItemIdTrap, 1); // get back 1 trap
                }
                SkillUnits.DelUnit(map, group, cell);
            }
            else UnitSkill.Fail(sd, SkillId);
        }

        private static void GiveBack(MapInstance map, Player sd, int itemId, int amount)
        {
            var data = map.Data!;
            var item = new Items.InventoryItem { NameId = itemId, Amount = amount, Identify = true };
            if (Items.InventoryOps.Add(sd, data, item, amount) is var flag && flag != Items.AddItemResult.Success)
            {
                // clif_additem(sd, 0, 0, flag)
                sd.Send(new ZcItemPickupAck
                {
                    Index = 0, Count = 0, Result = (byte)flag,
                    Slot = new Equipslotinfo(), OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray(),
                });
                if (data.Battle.Get("skill_drop_items_full", 0) != 0)
                    Items.FloorItems.Add(map, data, item, amount, sd.X, sd.Y, 0, 0, 0, 4, null, false, null, BlType.Pc);
            }
        }
    }

    public sealed class SpringTrap() : TrapTargetSkill(SkillIds.HT_SPRINGTRAP)
    {
        public override void CastEndTrap(MapInstance map, Player sd, SkillUnitCell cell, SkillUnitGroup group, int lv, long tick)
        {
            UnitSkill.NoDamageOnCell(map, sd, cell, SkillId, lv);
            switch (group.UnitId)
            {
                case SkillUnits.UntAnkleSnare when group.Val2 != 0:
                    // if it is already trapping something don't spring it, remove trap should be used instead
                    break;
                case SkillUnits.UntAnkleSnare or SkillUnits.UntBlastMine or SkillUnits.UntSkidTrap or SkillUnits.UntLandMine
                    or SkillUnits.UntShockwave or SkillUnits.UntSandman or SkillUnits.UntFlasher or SkillUnits.UntFreezingTrap
                    or SkillUnits.UntClaymoreTrap or SkillUnits.UntTalkieBox:
                    SkillUnits.Spring(map, group, cell, tick);
                    break;
            }
        }
    }

    public sealed class Detect() : SkillImpl(SkillIds.HT_DETECTING)
    {
        // map_foreachinallarea(status_change_timer_sub, ..., SC_SIGHT): hidden units in the area are revealed
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var u in map.UnitsInRange(x, y, i).Where(u => u != src && Math.Abs(u.X - x) <= i && Math.Abs(u.Y - y) <= i && StatusChange.IsHiding(u)).ToList())
            {
                StatusChange.End(map, u, Sc.Hiding);
                StatusChange.End(map, u, Sc.Cloaking);
            }
            SkillUnits.RevealTraps(map, i, x, y); // detect.cpp:16
        }
    }

    public sealed class PhantasmicArrow() : WeaponSkillImpl(SkillIds.HT_PHANTASMIC)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 400; // RENEWAL
    }

    public sealed class BeastStrafing() : SkillImpl(SkillIds.HT_POWER)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var race = Combat.StatusOf(target).Race;
            if (race is RcBrute or RcPlayerDoram or RcInsect)
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -50 + 8 * src.Status.Str;
    }
}
