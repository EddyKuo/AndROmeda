// Biolo (BO_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/merchant/skill_factory_merchant.cpp:154-197 (which class each BO_ skill uses; BO_RESEARCHREPORT is a
//     plain StatusSkillImpl);
//   merchant/acidifiedzonefire.cpp, acidifiedzoneground.cpp, acidifiedzonewater.cpp, acidifiedzonewind.cpp (the four zones
//     and their _ATK hits share one ratio; hitting a player puts a zone cell under it), advanceprotection.cpp,
//     bionicpharmacy.cpp, creeper.cpp, dustexplosion.cpp, explosivepowder.cpp, helltree.cpp, mayhemicthorns.cpp,
//     mysterypowder.cpp, thewholeprotection.cpp, woodenfairy.cpp, woodenwarrior.cpp;
//   src/map/skill.cpp: 7540-7554 (skill_unit_onplace_timer: UNT_ACIDIFIED_ZONE_* hit with the matching _ATK skill),
//     8116-8120 (AI_BIONIC), 9464-9477 (skill_check_condition_castend: one bionic of each kind with land_skill_limit),
//     10057-10062 (skill_get_requirement: SC_RESEARCHREPORT takes one item less for the zones), 13171-13177 and 13298
//     (skill_produce_mix: Bionic Pharmacy always succeeds and makes 10 + lv), 13413-13417 and 13500-13504 (its packets);
//   src/map/status.cpp:3012-3050 (status_calc_mob_: the bionic stats from the master and BO_BIONICS_M; Hell Tree gets more);
//   src/map/battle.cpp:2689-2692 (battle_range_type: the _ATK hits are ranged), 7846 (battle_get_exception_ai: normal
//     monsters attack AI_BIONIC summons; in Units/MobSummons.EnemyRule).
// BO_WOODEN_THROWROCK / BO_WOODEN_ATTACK are in SummonedMobSkills.cs (StatusSkillImpl without a status: nothing happens);
// BO_HELL_HOWLING, BO_HELL_DUSTY, BO_FAIRY_DUSTY have only a skill_db row in rathena.
// skill_dummy2skill_id for the _ATK hits (skill.cpp:446-453) is in SkillDummy.cs.
// The bionic limit is checked in skill_check_condition_castend like the Meister ABRs; the HP bar packets are in
// Units/MobSummons.cs.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>Biolo status change ids (enum sc_type at commit 1c33058).</summary>
public static class BioloSc
{
    public const int ProtectShadowEquip = 854, ResearchReport = 855, BoHellDusty = 856, BionicWoodenwarrior = 857, BionicWoodenFairy = 858,
        BionicCreeper = 859, BionicHelltree = 860, MysteryPowder = 971;
}

public static class BioloSkills
{
    public const int BO_ACIDIFIED_ZONE_WATER_ATK = 5307, BO_ACIDIFIED_ZONE_GROUND_ATK = 5308, BO_ACIDIFIED_ZONE_WIND_ATK = 5309,
        BO_ACIDIFIED_ZONE_FIRE_ATK = 5310, BO_BIONIC_PHARMACY = 5336, BO_BIONICS_M = 5337, BO_THE_WHOLE_PROTECTION = 5338,
        BO_ADVANCE_PROTECTION = 5339, BO_ACIDIFIED_ZONE_WATER = 5340, BO_ACIDIFIED_ZONE_GROUND = 5341, BO_ACIDIFIED_ZONE_WIND = 5342,
        BO_ACIDIFIED_ZONE_FIRE = 5343, BO_WOODENWARRIOR = 5344, BO_WOODEN_FAIRY = 5345, BO_CREEPER = 5346, BO_RESEARCHREPORT = 5347,
        BO_HELLTREE = 5348, BO_EXPLOSIVE_POWDER = 6005, BO_MAYHEMIC_THORNS = 6006, BO_MYSTERY_POWDER = 6509, BO_DUST_EXPLOSION = 6510;
    /// <summary>mob.hpp MOBID_BIONIC_*.</summary>
    public const int MobIdWoodenWarrior = 20848, MobIdWoodenFairy = 20849, MobIdCreeper = 20850, MobIdHellTree = 20851;
    /// <summary>EQP_SHADOW_GEAR: the six shadow slots.</summary>
    private const uint EqpShadowGear = 0x3F0000;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(BO_RESEARCHREPORT));
        foreach (var id in new[] { BO_ACIDIFIED_ZONE_WATER, BO_ACIDIFIED_ZONE_GROUND, BO_ACIDIFIED_ZONE_WIND, BO_ACIDIFIED_ZONE_FIRE })
            add(new AcidifiedZone(id));
        foreach (var id in new[] { BO_ACIDIFIED_ZONE_WATER_ATK, BO_ACIDIFIED_ZONE_GROUND_ATK, BO_ACIDIFIED_ZONE_WIND_ATK, BO_ACIDIFIED_ZONE_FIRE_ATK })
            add(new AcidifiedZoneAttack(id));
        add(new AdvanceProtection());
        add(new BionicPharmacy());
        add(new Bionic(BO_WOODENWARRIOR, MobIdWoodenWarrior));
        add(new Bionic(BO_WOODEN_FAIRY, MobIdWoodenFairy));
        add(new Bionic(BO_CREEPER, MobIdCreeper));
        add(new Bionic(BO_HELLTREE, MobIdHellTree));
        add(new DustExplosion());
        add(new ExplosivePowder());
        add(new MayhemicThorns());
        add(new MysteryPowder());
        add(new TheWholeProtection());
    }

    private static bool Report(BattleUnit src) => src.Unit?.Sc.Has(BioloSc.ResearchReport) == true;

    /// <summary>The ratio of all BO_ACIDIFIED_ZONE_* and their _ATK hits: 400 * lv + 5 * POW, +50% with SC_RESEARCHREPORT and
    /// +50% again on formless and plant targets.</summary>
    internal static void ZoneRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio)
    {
        ratio += -100 + 400 * lv + 5 * src.Status.Pow;
        if (Report(src))
        {
            ratio += ratio * 50 / 100;
            if (target.Race is RcFormless or RcPlant) ratio += ratio * 50 / 100;
        }
        RangerSkills.LvlDmod(src, ref ratio, 100);
    }

    /// <summary>BO_ACIDIFIED_ZONE_*: a splash on the target; a player hit gets a zone cell under it (castendPos2).</summary>
    public sealed class AcidifiedZone(int skillId) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ZoneRatio(src, target, lv, ref ratio);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (target is Player) UnitSkill.CastEndPos2(map, src, target.X, target.Y, SkillId, lv, tick, 0);
        }
    }

    /// <summary>BO_ACIDIFIED_ZONE_*_ATK: the zone cell's hit (a WeaponSkillImpl with the zone ratio).</summary>
    public sealed class AcidifiedZoneAttack(int skillId) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ZoneRatio(src, target, lv, ref ratio);
    }

    /// <summary>The _ATK skill a zone unit hits with.</summary>
    public static int ZoneAttack(int skillId) => skillId switch
    {
        BO_ACIDIFIED_ZONE_WATER => BO_ACIDIFIED_ZONE_WATER_ATK,
        BO_ACIDIFIED_ZONE_GROUND => BO_ACIDIFIED_ZONE_GROUND_ATK,
        BO_ACIDIFIED_ZONE_WIND => BO_ACIDIFIED_ZONE_WIND_ATK,
        BO_ACIDIFIED_ZONE_FIRE => BO_ACIDIFIED_ZONE_FIRE_ATK,
        _ => 0,
    };

    /// <summary>skill_unit_onplace_timer UNT_ACIDIFIED_ZONE_* (skill.cpp:7540-7554).</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (ZoneAttack(g.SkillId) is not (var atk and > 0)) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(atk)!), ss, ss, bl, atk, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>battle_range_type (battle.cpp:2689-2692): the zone hits are long range.</summary>
    public static bool LongRange(int skillId) => skillId is >= BO_ACIDIFIED_ZONE_WATER_ATK and <= BO_ACIDIFIED_ZONE_FIRE_ATK;

    /// <summary>skill_get_requirement (skill.cpp:10057-10062): SC_RESEARCHREPORT takes one of the first item less.</summary>
    public static void AdjustItems(Player p, int skillId, List<(int Item, int Amount)> items)
    {
        if (skillId is < BO_ACIDIFIED_ZONE_WATER or > BO_ACIDIFIED_ZONE_FIRE || !p.Sc.Has(BioloSc.ResearchReport) || items.Count == 0) return;
        if (items[0].Amount > 0) items[0] = (items[0].Item, items[0].Amount - 1);
    }

    /// <summary>BO_ADVANCE_PROTECTION: SC_PROTECTSHADOWEQUIP on a player who wears shadow gear; nothing is used up otherwise.</summary>
    public sealed class AdvanceProtection() : StatusSkillImpl(BO_ADVANCE_PROTECTION)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (target is not Player dstsd || !Wears(dstsd, EqpShadowGear))
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>pc_checkequip(sd, where) &gt;= 0.</summary>
    private static bool Wears(Player p, uint where) => p.Inventory.Any(i => (i.Equip & where) != 0);

    /// <summary>BO_BIONIC_PHARMACY: the list (clif_cooking_list trigger 32, list type 8).</summary>
    public sealed class BionicPharmacy() : SkillImpl(BO_BIONIC_PHARMACY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            sd.SkillState.SkillIdOld = SkillId;
            sd.SkillState.SkillLvOld = lv;
            ProduceMix.CookingList(sd, map.Data!, 32, SkillId, 1, 8);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>skill_produce_mix for BO_BIONIC_PHARMACY (skill.cpp:13171-13177): 100% and 10 + lv; null for other skills.</summary>
    public static (int MakePer, int Qty)? MakeRate(Player sd, int skillId) =>
        skillId == BO_BIONIC_PHARMACY ? (100000, 10 + (sd.SkillState.SkillIdOld == skillId ? sd.SkillState.SkillLvOld : 0)) : null;

    /// <summary>BO_WOODENWARRIOR / WOODEN_FAIRY / CREEPER / HELLTREE: the status, then an AI_BIONIC summon for the duration.</summary>
    public sealed class Bionic(int skillId, int mobId) : SkillImpl(skillId)
    {
        /// <summary>skill_check_condition_castend (skill.cpp:9464-9477): one summon of this kind per maxcount with land_skill_limit &amp; BL_PC.</summary>
        public override bool CheckCastEnd(MapInstance map, Player p, int lv)
        {
            var maxcount = map.Data!.Skills.Get(SkillId)?.GetMaxCount(lv) ?? 0;
            if ((map.Data.Battle.Get("land_skill_limit", 0xFFF) & 0x1) == 0 || maxcount <= 0) return true;
            var c = map.Units.OfType<Mob>().Count(md => md.MasterId == p.Id && md.SpecialAi == MobAiType.Bionic && md.Data.Id == mobId);
            if (c < maxcount) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, time);
            MobSummons.Summon(map, src, src.X, src.Y, mobId, MobAiType.Bionic, time, SkillId, lv);
        }
    }

    /// <summary>The skills that summon a bionic (MobSummons uses BionicStatus for them).</summary>
    public static bool IsBionic(int skillId) => skillId is BO_WOODENWARRIOR or BO_WOODEN_FAIRY or BO_CREEPER or BO_HELLTREE;

    /// <summary>status_calc_mob_ (status.cpp:3012-3050): a bionic's stats from its master and BO_BIONICS_M.</summary>
    public static bool BionicStatus(Mob md, Unit master, int skillId)
    {
        if (!IsBionic(skillId)) return false;
        if (master is not Player msd) return true;
        var st = md.Status;
        var ms = msd.Status;
        var m = SkillTree.Check(msd, BO_BIONICS_M);
        st.MaxHp = (5000 + 40000 * m) * ms.Vit / 100;
        st.Rhw.Atk = (2 * ms.Batk + 600 * m) * 70 / 100;
        st.Rhw.Atk2 = 2 * ms.Batk + 600 * m;
        st.Def = ms.Def + 20 * m;
        st.Mdef = ms.Mdef + 4 * m;
        st.Hit = ms.Hit + 5 * m / 2;
        st.Flee = ms.Flee + 10 * m;
        st.Speed = ms.Speed;
        md.Speed = st.Speed;
        if (skillId == BO_HELLTREE)
        {
            st.MaxHp += 20000;
            st.Rhw.Atk += 1400; // 70% of 2000
            st.Rhw.Atk2 += 2000;
        }
        return true;
    }

    /// <summary>BO_DUST_EXPLOSION: 500 + 620 * lv + 5 * POW, + 50 + 210 * lv with SC_RESEARCHREPORT.</summary>
    public sealed class DustExplosion() : SplashSkillImpl(BO_DUST_EXPLOSION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 620 * lv;
            ratio += 5 * src.Status.Pow;
            if (Report(src)) ratio += 50 + 210 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>BO_EXPLOSIVE_POWDER: a self splash; 5 hits and + 100 * lv with SC_RESEARCHREPORT.</summary>
    public sealed class ExplosivePowder() : SplashSkillImpl(BO_EXPLOSIVE_POWDER)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (Report(src)) d.Div = 5;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 650 * lv;
            ratio += 5 * src.Status.Pow;
            if (Report(src)) ratio += 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>BO_MAYHEMIC_THORNS: 200 + 340 * lv + 5 * POW; 4 hits and + 200 with SC_RESEARCHREPORT.</summary>
    public sealed class MayhemicThorns() : SplashSkillImpl(BO_MAYHEMIC_THORNS)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (Report(src)) d.Div = 4;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 + 340 * lv;
            ratio += 5 * src.Status.Pow;
            if (Report(src)) ratio += 200;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>BO_MYSTERY_POWDER: 1500 + 4000 * lv + 5 * POW; the caster gets SC_MYSTERY_POWDER.</summary>
    public sealed class MysteryPowder() : SplashSkillImpl(BO_MYSTERY_POWDER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1500 + 4000 * lv;
            ratio += 5 * src.Status.Pow;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            StatusChange.ScStart1(map, src, src, BioloSc.MysteryPowder, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>BO_THE_WHOLE_PROTECTION: SC_CP_WEAPON / SHIELD / ARMOR / HELM for each worn piece on the party members in range
    /// (only the caster when not in a party).</summary>
    public sealed class TheWholeProtection() : SkillImpl(BO_THE_WHOLE_PROTECTION)
    {
        private static readonly (int Eqp, int Sc)[] Pieces =
        [
            (EquipBreak.EqpWeapon, StripSc.CpWeapon), (EquipBreak.EqpShield, StripSc.CpShield), (EquipBreak.EqpArmor, StripSc.CpArmor),
            ((int)Data.EquipPos.HeadTop, StripSc.CpHelm),
        ];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                if (target is not Player dstsd) return;
                foreach (var (eqp, sc) in Pieces)
                    if (Wears(dstsd, (uint)eqp)) StatusChange.ScStart1(map, src, target, sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }
}
