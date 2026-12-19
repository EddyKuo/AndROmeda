// Assassin Cross skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/thief/skill_factory_thief.cpp:137-144; thief/enchantdeadlypoison.cpp, souldestroyer.cpp,
//   meteorassault.cpp, createdeadlypoison.cpp (RENEWAL branches);
//   src/map/skill.cpp: ASC_EDP in skill_check_condition_castbegin 8484-8492 (no fist with switch_remove_edp&2) and
//   skill_check_condition_castend 9480-9489 (RENEWAL: one item of IG_EDP is taken), the SC_EDP deadly poison chance on
//   normal attacks in skill_additional_effect 1397-1400, the ASC_CDP branches of skill_produce_mix 12955-12957,
//   13269-13270, 13339, 13433-13435;
//   src/map/status.cpp: SC_EDP start 10892-10904 (RENEWAL), SC_SUB_WEAPONPROPERTY from ASC_EDP 12950-12958;
//   src/map/battle.cpp: SC_EDP in battle_attack_sc_bonus 4587-4605 (RENEWAL weapon / equip ATK rate), ASC_KATAR
//   5572-5578 (RENEWAL, after the skill ratio), the ASC_BREAKER critical halving (3091-3096, Skills/ShadowCrossSkills.cs);
//   src/map/pc.cpp:12436-12440 (SC_EDP ends when the weapon comes off, switch_remove_edp&2).
// Coverage (Assassin Cross, job 4013):
//   ASC_KATAR          done (+10+2*lv % damage with a katar)
//   ASC_EDP            done (SC_EDP: weapon / equip ATK * (250 + 30*lv) %, deadly poison chance on normal attacks;
//                            SC_SUB_WEAPONPROPERTY poison 25%; takes a Poison Bottle; GC_RESEARCHNEWPOISON duration)
//   ASC_BREAKER        done (RENEWAL weapon attack: 150*lv + STR + INT with the level modifier)
//   ASC_METEORASSAULT  done (splash around the caster, 100+120*lv with the level modifier, blind / stun / bleeding)
//   ASC_CDP            done (makes a Poison Bottle: 20% + 0.4% DEX + 0.2% LUK, 25% HP lost on failure)
// produce_item_name_input 0x10 names the Poison Bottle (skill.cpp:13269-13270, ProduceMix.Produce).
// Accepted difference: the item is checked when the cast starts and taken when it ends instead of in
// skill_check_condition_castend; EDP has no cast time, so nothing can happen in between.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Assassin Cross sc_type values (status.hpp).</summary>
public static class AssassinCrossSc
{
    public const int Edp = 119;
}

public static class AssassinCrossSkills
{
    public const int ASC_KATAR = 376, ASC_EDP = 378, ASC_BREAKER = 379, ASC_METEORASSAULT = 406, ASC_CDP = 407;
    public const int PoisonBottle = 678; // ITEMID_POISON_BOTTLE

    public static void Register(Action<SkillImpl> add)
    {
        add(new EnchantDeadlyPoison());
        add(new SoulDestroyer());
        add(new MeteorAssault());
        add(new CreateDeadlyPoison());
    }

    public sealed class EnchantDeadlyPoison() : StatusSkillImpl(ASC_EDP)
    {
        private bool _noConsume;

        public override bool SkipConsume(Unit src) { var r = _noConsume; _noConsume = false; return r; }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.Status.WeaponType1 == WFist && (map.Data!.Battle.Get("switch_remove_edp", 2) & 2) != 0)
            {
                UnitSkill.Fail(p, SkillId, SkillFail.ThisWeapon);
                return false;
            }
            if (EdpItem(map, p) is null)
            {
                UnitSkill.Fail(p, SkillId, SkillFail.NeedItem, 1, PoisonBottle);
                return false;
            }
            return true;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is Player sd && !UnitSkill.SkillUnconditional(map, sd))
            {
                if (EdpItem(map, sd) is not { } it)
                {
                    UnitSkill.Fail(sd, SkillId, SkillFail.NeedItem, 1, PoisonBottle);
                    _noConsume = true;
                    return;
                }
                InventoryOps.Delete(sd, map.Data!, it.Index, 1);
            }
            // EDP also gives +25% WATK poison pseudo element to the user
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            StatusChange.ScStart4(map, src, src, Sc.SubWeaponProperty, 100, ElePoison, 25, SkillId, 0, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>itemdb_group.item_exists_pc(sd, IG_EDP): the first Poison Bottle (or Poison_Bottle_B) carried.</summary>
    private static InventoryItem? EdpItem(MapInstance map, Player p)
    {
        var data = map.Data!;
        var ids = new HashSet<int> { PoisonBottle };
        if (data.ItemGroups.Id("EDP") is { } gid && data.ItemGroups.Get(gid) is { } group)
            foreach (var sub in group.SubGroups.Values)
                foreach (var e in sub.Data.Values) ids.Add(e.NameId);
        return p.Inventory.FirstOrDefault(i => ids.Contains(i.NameId) && i.Amount > 0);
    }

    public sealed class SoulDestroyer() : WeaponSkillImpl(ASC_BREAKER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 150 * lv + src.Status.Str + src.Status.Int; // !TODO: Confirm stat modifier
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class MeteorAssault() : SplashSkillImpl(ASC_METEORASSAULT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100 + 120 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            // any enemy hit gets Stun, Darkness or bleeding with a 5%+5*lv% chance
            var rate = 5 + lv * 5;
            switch (map.Random.Next(3))
            {
                case 0: StatusChange.ScStart1(map, src, target, Sc.Blind, rate, lv, UnitSkill.Time2(map, SkillId, 1)); break;
                case 1: StatusChange.ScStart1(map, src, target, Sc.Stun, rate, lv, UnitSkill.Time2(map, SkillId, 2)); break;
                default: StatusChange.ScStart2(map, src, target, Sc.Bleeding, rate, lv, src.Id, UnitSkill.Time2(map, SkillId, 3)); break;
            }
        }
    }

    public sealed class CreateDeadlyPoison() : SkillImpl(ASC_CDP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (ProduceMix.Produce(map, sd, SkillId, PoisonBottle, 0, 0, 0, 1)) // produce a Poison Bottle
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else UnitSkill.Fail(sd, SkillId, SkillFail.StuffInsufficient);
        }
    }

    /// <summary>skill_produce_mix's ASC_CDP success rate (skill.cpp:12955-12957).</summary>
    public static int CdpRate(StatusData status) => 2000 + 40 * status.Dex + 20 * status.Luk;

    /// <summary>status_change_start's val setup for SC_EDP and SC_SUB_WEAPONPROPERTY from ASC_EDP. True when handled.</summary>
    public static bool StartValues(Unit bl, int type, int val1, ref int val2, int val3, ref long tick)
    {
        if (type == AssassinCrossSc.Edp) val2 = (val1 + 1) / 2 + 2; // chance to poison enemies
        else if (type != Sc.SubWeaponProperty || val3 != ASC_EDP) return false;
        if (bl is Player sd && SkillTree.Check(sd, GuillotineCrossSkills.GC_RESEARCHNEWPOISON) is var poisonLv and > 0)
        {
            tick += 30000; // base of 30 seconds
            tick += poisonLv * 15 * 1000; // additional 15 seconds per level
        }
        return true;
    }

    /// <summary>battle_attack_sc_bonus: the RENEWAL EDP rate on weapon and equip ATK, 0 when it does not apply.</summary>
    public static int EdpRate(Unit? src, int skillId)
    {
        if (src?.Sc.Get(AssassinCrossSc.Edp) is not { } edp) return 0;
        // Venom Splasher, Meteor Assault, Grimtooth and Venom Knife ignore EDP
        if (skillId is ThiefQuestSkills.TF_SPRINKLESAND or SkillIds.AS_SPLASHER or ASC_METEORASSAULT or SkillIds.AS_GRIMTOOTH or SkillIds.AS_VENOMKNIFE)
            return 0;
        return 250 + edp.Val1 * 30;
    }

    /// <summary>Advance Katar Mastery: the ATK_ADDRATE after the skill ratio (battle.cpp:5572-5578).</summary>
    public static int KatarRate(BattleUnit src) =>
        src.Player is { } sd && sd.Status.Weapon == WKatar && SkillTree.Check(sd, ASC_KATAR) is var lv and > 0 ? 10 + 2 * lv : 0;

    /// <summary>skill_additional_effect on a normal attack: SC_EDP's deadly poison chance (skill.cpp:1397-1400).</summary>
    public static void EdpPoison(MapInstance map, Unit src, Unit bl)
    {
        if (src.Sc.Get(AssassinCrossSc.Edp) is { } edp)
            StatusChange.ScStart4(map, src, bl, Sc.DPoison, edp.Val2, edp.Val1, src.Id, 0, 0, UnitSkill.Time2(map, ASC_EDP, edp.Val1));
    }

    /// <summary>pc_unequipitem: SC_EDP ends when the weapon comes off (switch_remove_edp&amp;2, pc.cpp:12436-12440).</summary>
    public static void Unequipped(Player p, GameData data, uint pos)
    {
        if ((pos & (uint)Data.EquipPos.HandR) == 0 || (data.Battle.Get("switch_remove_edp", 2) & 2) == 0) return;
        if (p.Map is { } map && p.Sc.Has(AssassinCrossSc.Edp)) StatusChange.End(map, p, AssassinCrossSc.Edp);
    }
}
