// Genetic skills. Ported from rathena src/map/skills/merchant/carttornado.cpp, cartcannon.cpp, thorntrap.cpp,
// sporeexplosion.cpp, crazyweed.cpp, demonicfire.cpp, fireexpansion.cpp, hellsplant.cpp, howlingofmandragora.cpp and
// skill_factory_merchant.cpp:222-265 (GN_BLOOD_SUCKER, GN_CARTBOOST are StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   skill.cpp: skill_timerskill 3924-3932 (GN_CRAZYWEED_ATK places its unit at the random cell; the skill_cell_overlap
//   it runs first is not ported), skill_unit_onplace 6634-6643 (Smoke Powder, Tear Gas only on PvP maps),
//   skill_unit_onplace_timer 7394-7411 (UNT_THORNS_TRAP holds the first target, then hits it every interval) and
//   7422-7430 (UNT_DEMONIC_FIRE: Burning, then a hit at level + 10 * val2), skill_unitsetting 6091-6100 (Demonic Fire
//   from Fire Expansion lv 1 keeps the time left; Smoke Powder / Tear Gas last (Demonic Fire lv + 1) times longer);
//   status.cpp: SC_GN_CARTBOOST 12026-12032 and its speed 8173-8174, SC_MANDRAGORA INT 6996-6997, SC_HELLS_PLANT
//   12048-12051 / 14703-14707 (interval 333, 9595-9596), SC_TEARGAS 12303-12306 / 14880-14890 / HIT 7579-7580 /
//   FLEE 7707-7708, SC_SMOKEPOWDER FLEE 7705-7706;
//   battle.cpp: SC_GN_CARTBOOST mastery ATK 3864-3867, SC_SPORE_EXPLOSION 1851-1852, SC_SMOKEPOWDER 1862-1867,
//   SC_BLOODSUCKER 1983-1984, SC_THORNSTRAP ending on fire hits 601-602 (not ported: needs the attacker's skill).
// Coverage: GN_CART_TORNADO, GN_CARTCANNON, GN_CARTBOOST, GN_THORNS_TRAP, GN_BLOOD_SUCKER (the status), GN_SPORE_EXPLOSION,
// GN_CRAZYWEED(_ATK), GN_DEMONIC_FIRE, GN_FIRE_EXPANSION (all five levels), GN_FIRE_EXPANSION_SMOKE_POWDER / TEAR_GAS /
// ACID, GN_HELLS_PLANT(_ATK), GN_MANDRAGORA.
// Left out: GN_WALLOFTHORN (its HP, knockback and the fire turning it into a Fire Wall), GN_SLINGITEM and the thrown
// items (the produce menus are in ProduceMix.cs with their clif_msg_skill lines, skill.cpp:13386-13503, 13867, 13889),
// Cart Tornado / Cart Cannon hit bonus (modifyHitRate),
// Cart Cannon's cannonball element, SC_BLOODSUCKER's heal (battle_calc_damage on the attacker side is not hooked),
// SC_MANDRAGORA's fixed cast time (skill.cpp:10356-10357), Cart Boost's speed and mastery ATK.
// The fourth-job SC_BIONIC_WOODENWARRIOR / SC_BIONIC_WOODEN_FAIRY doubles are ported (carttornado.cpp:21-22,
// cartcannon.cpp:15-20, sporeexplosion.cpp:22-23).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

/// <summary>The Genetic sc_type values (status.hpp).</summary>
public static class GeneticSc
{
    public const int CartBoost = 421, ThornsTrap = 422, BloodSucker = 423, SmokePowder = 424, TearGas = 425, Mandragora = 426,
        TearGasSob = 593, SporeExplosion = 701, HellsPlant = 735, MelonBomb = 429, BananaBomb = 430, BananaBombSitdown = 431,
        PromoteHealthReserch = 625, EnergyDrinkReserch = 626;
}

public static class GeneticSkills
{
    public const int GN_REMODELING_CART = 2475, GN_CART_TORNADO = 2476, GN_CARTCANNON = 2477, GN_CARTBOOST = 2478, GN_THORNS_TRAP = 2479,
        GN_BLOOD_SUCKER = 2480, GN_SPORE_EXPLOSION = 2481, GN_WALLOFTHORN = 2482, GN_CRAZYWEED = 2483, GN_CRAZYWEED_ATK = 2484,
        GN_DEMONIC_FIRE = 2485, GN_FIRE_EXPANSION = 2486, GN_FIRE_EXPANSION_SMOKE_POWDER = 2487, GN_FIRE_EXPANSION_TEAR_GAS = 2488,
        GN_FIRE_EXPANSION_ACID = 2489, GN_HELLS_PLANT = 2490, GN_HELLS_PLANT_ATK = 2491, GN_MANDRAGORA = 2492,
        GN_SLINGITEM = 2493, GN_CHANGEMATERIAL = 2494, GN_MIX_COOKING = 2495, GN_MAKEBOMB = 2496, GN_S_PHARMACY = 2497,
        GN_SLINGITEM_RANGEMELEEATK = 2498;
    private const int AM_CANNIBALIZE = 232, CR_ACIDDEMONSTRATION = 490;
    private const int HellsPlantInterval = 333;

    public static void Register(Action<SkillImpl> add)
    {
        add(new CartTornado());
        add(new CartCannon());
        add(new StatusSkillImpl(GN_CARTBOOST));
        add(new StatusSkillImpl(GN_BLOOD_SUCKER));
        add(new ThornTrap());
        add(new SporeExplosion());
        add(new CrazyWeed());
        add(new CrazyWeedAttack());
        add(new DemonicFire());
        add(new FireExpansion());
        add(new FireExpansionAcid());
        add(new MageSkills.GroundUnit(GN_FIRE_EXPANSION_SMOKE_POWDER));
        add(new MageSkills.GroundUnit(GN_FIRE_EXPANSION_TEAR_GAS));
        add(new StatusSkillImpl(GN_HELLS_PLANT));
        add(new HellsPlantAttack());
        add(new Mandragora());
        add(new ProduceMenu(GN_MIX_COOKING, 27, 6, true));
        add(new ProduceMenu(GN_MAKEBOMB, 28, 5, true));
        add(new ProduceMenu(GN_S_PHARMACY, 29, 6, false));
        add(new ChangeMaterialSkill());
        add(new WallOfThorn());
        add(new SlingItem());
        add(new SlingItemAttack());
    }

    private static int Learned(Unit u, int skillId) => u is Player p ? SkillTree.Check(p, skillId) : 0;

    /// <summary>The cart weight (sd->cart_weight) of a player, 0 for others.</summary>
    private static int CartWeight(Unit u) => u is Player p ? Items.CartState.Of(p).Weight : 0;

    public sealed class CartTornado() : SplashSkillImpl(GN_CART_TORNADO)
    {
        /// <summary>modifyHitRate (carttornado.cpp:30-35, cartcannon.cpp:30-35): +4 hit a level of Cart Remodeling.</summary>
        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
            hitRate += Learned(src.Unit, GN_REMODELING_CART) * 4;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv;
            if (CartWeight(src.Unit) is var w and > 0)
                ratio += w / 10 / (150 - Math.Min(src.Status.Str, 120)) + Learned(src.Unit, GN_REMODELING_CART) * 50;
            if (src.Unit?.Sc.Has(BioloSc.BionicWoodenwarrior) == true) ratio *= 2; // carttornado.cpp:21-22
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);
        }
    }

    public sealed class CartCannon() : SplashSkillImpl(GN_CARTCANNON)
    {
        /// <summary>modifyDamageData (cartcannon.cpp:15-20): two hits beside a Wooden Warrior.</summary>
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit?.Sc.Has(BioloSc.BionicWoodenwarrior) == true) d.Div = 2;
        }

        /// <summary>modifyHitRate (carttornado.cpp:30-35, cartcannon.cpp:30-35): +4 hit a level of Cart Remodeling.</summary>
        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
            hitRate += Learned(src.Unit, GN_REMODELING_CART) * 4;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var rc = Learned(src.Unit, GN_REMODELING_CART);
            ratio += -100 + (250 + 20 * rc) * lv + 2 * src.Status.Int / (6 - rc);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) UnitSkill.NoDamage(map, src, target, SkillId, lv); // splashSearch
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    public sealed class ThornTrap() : SkillImpl(GN_THORNS_TRAP)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    public sealed class SporeExplosion() : SplashSkillImpl(GN_SPORE_EXPLOSION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 400 + 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc.Has(BioloSc.BionicWoodenFairy) == true) ratio *= 2; // sporeexplosion.cpp:22-23
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, GeneticSc.SporeExplosion, 100, lv, UnitSkill.Time(map, SkillId, lv));
    }

    /// <summary>GN_CRAZYWEED: 3 + lv / 2 GN_CRAZYWEED_ATK units at random cells, 150 ms apart (skill_addtimerskill).</summary>
    public sealed class CrazyWeed() : SkillImpl(GN_CRAZYWEED)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var area = map.Data!.Skills.Get(GN_CRAZYWEED_ATK)?.GetSplash(lv) ?? 2;
            for (var i = 0; i < 3 + lv / 2; i++)
            {
                var x1 = x - area + map.Random.Next(area * 2 + 1);
                var y1 = y - area + map.Random.Next(area * 2 + 1);
                // skill_timerskill (skill.cpp:3924-3932): the unit is placed when the entry runs, unless the caster left
                map.Actor.AddTimer(tick + i * 150, t =>
                {
                    if (src.Map == map && !src.IsDead) SkillUnits.Place(map, src, GN_CRAZYWEED_ATK, lv, x1, y1, t);
                });
            }
        }
    }

    public sealed class CrazyWeedAttack() : SkillImpl(GN_CRAZYWEED_ATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 700 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class DemonicFire() : SplashSkillImpl(GN_DEMONIC_FIRE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var st = src.Status;
            if (lv > 20) ratio += 10 + 20 * (lv - 20) + st.Int * 10; // Fire Expansion lv 2
            else if (lv > 10)
            {
                ratio += 10 + 20 * (lv - 10) + st.Int + (src.Unit is Player p ? p.Character.JobLevel : 50); // Fire Expansion lv 1
                RangerSkills.LvlDmod(src, ref ratio, 100);
            }
            else ratio += 10 + 20 * lv;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>GN_FIRE_EXPANSION: changes the caster's Demonic Fire within 3 cells of the spot.</summary>
    public sealed class FireExpansion() : SkillImpl(GN_FIRE_EXPANSION)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            SkillUnitCell? su = null;
            SkillUnitGroup? group = null;
            foreach (var g in SkillUnits.Groups(map))
            {
                if (g.SrcId != src.Id || g.SkillId != GN_DEMONIC_FIRE) continue;
                if (g.Units.FirstOrDefault(u => u.Alive) is { } c && Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) < 4) { su = c; group = g; break; }
            }
            if (su is null || group is null) return;
            switch (lv)
            {
                case 1:
                {
                    var left = (int)(group.Limit - (tick - group.Tick));
                    SkillUnits.DelUnit(map, group, su);
                    SkillUnits.Place(map, src, GN_DEMONIC_FIRE, 1, x, y, tick, left);
                    break;
                }
                case 2:
                    Splash(map, src, su, GN_DEMONIC_FIRE, lv + 20, tick);
                    SkillUnits.DelUnit(map, group, su);
                    break;
                case 3:
                    SkillUnits.DelUnit(map, group, su);
                    SkillUnits.Place(map, src, GN_FIRE_EXPANSION_SMOKE_POWDER, 1, x, y, tick);
                    break;
                case 4:
                    SkillUnits.DelUnit(map, group, su);
                    SkillUnits.Place(map, src, GN_FIRE_EXPANSION_TEAR_GAS, 1, x, y, tick);
                    break;
                case 5:
                    Splash(map, src, su, GN_FIRE_EXPANSION_ACID, Math.Max(5, Learned(src, CR_ACIDDEMONSTRATION)), tick);
                    SkillUnits.DelUnit(map, group, su);
                    break;
            }
        }

        private static void Splash(MapInstance map, Unit src, SkillUnitCell su, int skillId, int lv, long tick)
        {
            var f = SkillFlag.BctEnemy | SkillFlag.Level | 1;
            SkillAttack.ForEachInArea(map, su.X - 2, su.Y - 2, su.X + 2, su.Y + 2, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
        }
    }

    public sealed class FireExpansionAcid() : SplashSkillImpl(GN_FIRE_EXPANSION_ACID)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            EquipBreak.Break(map, src, target, EquipBreak.EqpWeapon | EquipBreak.EqpArmor, 100 * lv, SkillFlag.BctEnemy);
    }

    public sealed class HellsPlantAttack() : SplashSkillImpl(GN_HELLS_PLANT_ATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv + src.Status.Int * (src.Unit is Player p ? SkillTree.Check(p, AM_CANNIBALIZE) : 5);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            StatusChange.ScStart1(map, src, target, Sc.Stun, 20 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.ScStart2(map, src, target, Sc.Bleeding, 5 + 5 * lv, lv, src.Id, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>GN_MANDRAGORA: players around may get SC_MANDRAGORA and lose SP; monsters are not affected.</summary>
    public sealed class Mandragora() : SkillImpl(GN_MANDRAGORA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var ts = Combat.StatusOf(target);
                var rate = Math.Max(10, 25 + 10 * lv - (ts.Vit + ts.Luk) / 5);
                if (target is not Player tp || target.Sc.Has(GeneticSc.Mandragora)) return;
                if (map.Random.Next(100) < rate)
                {
                    StatusChange.ScStart1(map, src, target, GeneticSc.Mandragora, 100, lv, UnitSkill.Time(map, SkillId, lv));
                    SkillHelpers.Heal(map, target, 0, -(tp.Character.MaxSp * (25 + 5 * lv) / 100)); // status_zap
                }
                return;
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    // ---- skill units ----

    /// <summary>skill_unitsetting values (skill.cpp:6091-6100). flag = the time left of a Demonic Fire from Fire Expansion lv 1.</summary>
    public static void UnitValues(Unit src, int skillId, ref long limit, ref int flag)
    {
        switch (skillId)
        {
            case GN_WALLOFTHORN when (flag & 1) != 0: // turns into a Fire Wall (skill.cpp:6084-6089)
                limit = 3000;
                break;
            case GN_DEMONIC_FIRE when flag != 0:
                limit = flag + 10000;
                flag = 0;
                break;
            case GN_FIRE_EXPANSION_SMOKE_POWDER or GN_FIRE_EXPANSION_TEAR_GAS:
                limit = ((src is Player p ? SkillTree.Check(p, GN_DEMONIC_FIRE) : 1) + 1) * limit;
                break;
        }
    }

    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        var data = map.Data!;
        switch (g.SkillId)
        {
            case GN_WALLOFTHORN when g.UnitId == UntWallOfThorn: // the Fire Wall it turns into is UNT_FIREWALL's
                WallOnPlace(map, g, u, ss, bl, tick);
                return true;
            case GN_THORNS_TRAP: // skill.cpp:7394-7411
                if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!)) <= 0
                    || !SkillUnits.Hit(map, g, bl, tick)) return true;
                if (g.Val2 == 0)
                {
                    long sec = UnitSkill.Time2(map, g.SkillId, g.SkillLv);
                    if (StatusChange.ScStart1(map, ss, bl, GeneticSc.ThornsTrap, 100, g.SkillLv, sec))
                    {
                        if (bl.Sc.Get(GeneticSc.ThornsTrap) is { EndTick: var end } && end != StatusChange.Infinite) sec = end - tick;
                        Combat.FixPos(map, bl);
                        g.Val2 = bl.Id;
                    }
                    else sec = 3000; // couldn't trap it
                    g.Limit = tick - g.Tick + sec;
                }
                else if (bl.Sc.Has(GeneticSc.ThornsTrap) && bl.Id == g.Val2)
                    SkillAttack.Attack(map, SkillAttack.TypeOf(data.Skills.Get(g.SkillId)!), ss, ss, bl, g.SkillId, g.SkillLv, tick,
                        SkillFlag.Level | SkillFlag.Animation);
                return true;
            case GN_DEMONIC_FIRE: // skill.cpp:7422-7430
                if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !SkillUnits.Hit(map, g, bl, tick)) return true;
                StatusChange.ScStart4(map, ss, bl, RangerSc.Burning, 4 + 4 * g.SkillLv, g.SkillLv, 1000, ss.Id, 0, UnitSkill.Time2(map, g.SkillId, g.SkillLv));
                SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv + 10 * g.Val2, tick, 0, u.Id);
                return true;
            case GN_FIRE_EXPANSION_SMOKE_POWDER: // skill.cpp:6634-6637
                if (!bl.Sc.Has(GeneticSc.SmokePowder) && SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!)) > 0)
                    StatusChange.ScStart1(map, ss, bl, GeneticSc.SmokePowder, 100, g.SkillLv, g.Limit);
                return true;
            case GN_FIRE_EXPANSION_TEAR_GAS: // skill.cpp:6639-6643, only on PvP / GvG maps (map_flag_vs)
                if (!bl.Sc.Has(GeneticSc.TearGas) && SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!)) > 0
                    && map.World?.MapFlags is { } mf && (mf.On(map.Name, MapFlags.Pvp) || mf.On(map.Name, MapFlags.Gvg) || mf.On(map.Name, MapFlags.Battleground))
                    && StatusChange.ScStart4(map, ss, bl, GeneticSc.TearGas, 100, g.SkillLv, 0, ss.Id, 0, g.Limit))
                    StatusChange.ScStart1(map, ss, bl, GeneticSc.TearGasSob, 100, g.SkillLv, g.Limit);
                return true;
        }
        return false;
    }

    /// <summary>skill_unit_onleft: Smoke Powder and Tear Gas end off the field (skill.cpp:7739-7740).</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        foreach (var (skill, type) in new[] { (GN_FIRE_EXPANSION_SMOKE_POWDER, GeneticSc.SmokePowder), (GN_FIRE_EXPANSION_TEAR_GAS, GeneticSc.TearGas) })
            if (bl.Sc.Has(type) && !SkillUnits.Groups(map).Any(g => g.SkillId == skill && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
                StatusChange.End(map, bl, type);
    }

    // ---- status hooks ----

    public static void StartValues(Unit bl, int type, int val1, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case GeneticSc.CartBoost: // status.cpp:12026-12032
                val2 = val1 < 3 ? 50 : val1 < 5 ? 75 : 100;
                break;
            case GeneticSc.HellsPlant: // status.cpp:12048-12051
                tickTime = HellsPlantInterval;
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
                break;
            case GeneticSc.TearGas: // status.cpp:12303-12306
                val2 = Combat.MaxHp(bl) * 5 / 100;
                val4 = (int)(tick / 2000);
                tickTime = 2000;
                break;
        }
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case GeneticSc.HellsPlant: // status.cpp:14703-14707, then the interval rule (15218-15223)
                if (e.Val4 >= 0) UnitSkill.CastEndDamageId(map, bl, bl, GN_HELLS_PLANT_ATK, e.Val1, map.Now, 0);
                if (bl.Sc.Get(e.Type) != e) return 0;
                if (e.Val4 >= 100)
                {
                    var next = Math.Min(e.Val4, HellsPlantInterval);
                    e.Val4 -= HellsPlantInterval;
                    return next;
                }
                return 0;
            case GeneticSc.TearGas: // status.cpp:14880-14890
                if (--e.Val4 >= 0)
                {
                    Combat.StatusDamage(map, map.Find(e.Val3), bl, e.Val2, 0);
                    return bl.IsDead ? 0 : 2000;
                }
                return 0;
        }
        return null;
    }

    // ---- status calc ----

    /// <summary>status_calc_speed haste (status.cpp:8173-8174): SC_GN_CARTBOOST's val2.</summary>
    public static int Haste(StatusChanges sc) => sc.Get(GeneticSc.CartBoost)?.Val2 ?? 0;

    /// <summary>battle_calc_attack_masteries (battle.cpp:3864-3868): SC_GN_CARTBOOST adds 10 ATK a level.</summary>
    public static int CartBoostAtk(Unit? u) => u is null || u.Sc.Empty ? 0 : 10 * (u.Sc.Get(GeneticSc.CartBoost)?.Val1 ?? 0);

    // ---- the produce menus (mixcooking.cpp, createbomb.cpp, specialpharmacy.cpp, changematerial.cpp) ----

    /// <summary>GN_MIX_COOKING (list 6, trigger 27), GN_MAKEBOMB (list 5, trigger 28), GN_S_PHARMACY (list 6, trigger 29):
    /// level 2 of the first two makes 10 at once.</summary>
    public sealed class ProduceMenu(int skillId, int trigger, int listType, bool tenAtLv2) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            sd.SkillState.SkillIdOld = SkillId;
            sd.SkillState.SkillLvOld = lv;
            ProduceMix.CookingList(sd, map.Data!, trigger, SkillId, tenAtLv2 && lv > 1 ? 10 : 1, listType);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>MSI_SKILL_SUCCESS / MSI_SKILL_FAIL (clif.hpp:588-591).</summary>
    public const int MsiSkillSuccess = 1574, MsiSkillFail = 1575, MsiSkillRecipeNotExist = 1570, MsiSkillFailMaterialIdentity = 1581; // clif.hpp:582-594

    /// <summary>clif_msg_skill (clif.cpp:10411-10421): ZC_MSG_SKILL, a msgstringtable line about a skill.</summary>
    public static void MsgSkill(Player sd, int skillId, int msgId) =>
        sd.Send(new RoServer.Protocol.ZcMsgSkill { SkillId = (ushort)skillId, MsgId = msgId });

    /// <summary>GN_CHANGEMATERIAL: opens the item list window (clif_skill_itemlistwindow).</summary>
    public sealed class ChangeMaterialSkill() : SkillImpl(GN_CHANGEMATERIAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            ElementalSkills.OpenItemListWindow(sd, SkillId, lv);
        }
    }

    // itemdb.hpp:160-188
    private const int SeedOfHornyPlant = 6210, BloodsuckPlantSeed = 6211, BombMushroomSpore = 6212, HpIncPotS = 12422,
        HpIncPotM = 12423, HpIncPotL = 12424, SpIncPotS = 12425, SpIncPotM = 12426, SpIncPotL = 12427, ConcWhitePotZ = 12428,
        SavageFullRoast = 12429, CocktailWargBlood = 12430, MinorStew = 12431, SiromaIcedTea = 12432, DroseraHerbSalad = 12433,
        PetiteTailNoodles = 12434, BlackMass = 12435, Vitata500 = 12436, ConcCeromainSoup = 12437, CureFree = 12475,
        AppleBomb = 13260, CoconutBomb = 13261, MelonBomb = 13262, PineappleBomb = 13263, BananaBomb = 13264, BlackLump = 13265,
        BlackHardLump = 13266, VeryHardLump = 13267, MysteriousPowder = 13268;
    private const int AM_LEARNINGPOTION = 227, CR_FULLPROTECTION = 479;

    /// <summary>The quantity is fixed in advance and the whole batch succeeds (skill.cpp:13298-13301).</summary>
    public static bool FixedQuantity(int skillId) => skillId is GN_MIX_COOKING or GN_MAKEBOMB or GN_S_PHARMACY;

    /// <summary>skill_produce_mix make_per and qty for the Genetic skills (skill.cpp:13059-13170). The skill level is
    /// sd->skill_lv_old when skill_id_old is this skill (12854-12855), else 0.</summary>
    public static (int MakePer, int Qty) MakeRate(Player sd, GameData data, IRandom rnd, int skillId, int nameId, int qty)
    {
        var st = sd.Status;
        var lv = sd.SkillState.SkillIdOld == skillId ? sd.SkillState.SkillLvOld : 0;
        switch (skillId)
        {
            case GN_CHANGEMATERIAL:
                return (data.Produce.ChangeMaterial.TryGetValue(nameId, out var cm) ? cm.Rate * 10 : 0, qty);
            case GN_S_PHARMACY:
            {
                var difficulty = 620 - 20 * lv;
                int[] productionCount = [7, 8, 8, 9, 9, 10, 10, 11, 11, 12];
                difficulty += nameId switch
                {
                    HpIncPotS or SpIncPotS or ConcWhitePotZ => 10,
                    BombMushroomSpore or SpIncPotM => 15,
                    HpIncPotM or SpIncPotL or Vitata500 => 20,
                    SeedOfHornyPlant or BloodsuckPlantSeed or ConcCeromainSoup => 30,
                    HpIncPotL or CureFree => 40,
                    _ => 0,
                };
                var makePer = st.Int + st.Dex / 2 + st.Luk + sd.Character.JobLevel + (30 + rnd.Next(120) + 1)
                    + sd.Character.BaseLevel + 5 * (SkillTree.Check(sd, AM_LEARNINGPOTION) - 20)
                    + SkillTree.Check(sd, CR_FULLPROTECTION) * (6 + rnd.Next(4) + 1);
                makePer -= difficulty;
                qty = productionCount[Math.Clamp(lv, 1, 10) - 1];
                if (makePer < 1) qty -= 6;
                else if (makePer < 100) qty -= 5;
                else if (makePer < 300) qty -= 4;
                else if (makePer < 400) qty -= 3;
                return (100000, qty);
            }
            default: // GN_MAKEBOMB, GN_MIX_COOKING
            {
                var difficulty = 30 + rnd.Next(120) + 1;
                difficulty += nameId switch
                {
                    AppleBomb => 5,
                    CoconutBomb or MelonBomb => 10,
                    PineappleBomb => 15,
                    BananaBomb => 20,
                    SavageFullRoast or CocktailWargBlood or MinorStew or SiromaIcedTea or DroseraHerbSalad or PetiteTailNoodles => 15,
                    _ => 0,
                };
                var makePer = sd.Character.JobLevel / 4 + st.Luk / 2 + st.Dex / 3;
                if (lv > 1)
                {
                    makePer -= difficulty;
                    qty = makePer >= 30 ? 10 + rnd.Next(2) : makePer >= 10 ? 10 : makePer >= -10 ? 8 : makePer >= -30 ? 5 : 0;
                }
                else if (makePer < difficulty) qty = 0;
                return (100000, qty);
            }
        }
    }

    /// <summary>skill_produce_mix GN_CHANGEMATERIAL success (skill.cpp:13359-13388): each amount set rolls its per mille
    /// rate. True when at least one set was given.</summary>
    public static bool ChangeMaterialOutput(Player sd, GameData data, IRandom rnd, InventoryItem tmp, ItemData d, int qty)
    {
        if (!data.Produce.ChangeMaterial.TryGetValue(tmp.NameId, out var cm)) return false;
        var stackable = InventoryOps.IsStackable(d);
        var k = 0;
        foreach (var (setQty, setRate) in cm.Sets)
        {
            if (rnd.Next(1000) >= setRate) continue;
            var total = qty * setQty;
            var each = stackable ? total : 1;
            for (var l = 0; l < total && each > 0; l += each)
            {
                var item = new InventoryItem { NameId = tmp.NameId, Amount = each, Identify = true, Cards = tmp.Cards, CrafterCharId = tmp.CrafterCharId };
                AddProduced(sd, data, item, d, each);
            }
            k++;
        }
        return k > 0;
    }

    /// <summary>skill_produce_mix GN_MIX_COOKING failure (skill.cpp:13455-13484): a lump or powder instead.</summary>
    public static void CookingCompensation(Player sd, GameData data, IRandom rnd)
    {
        int[] compensation = [BlackLump, BlackHardLump, VeryHardLump, BlackMass, MysteriousPowder];
        var rate = rnd.Next(1000) + 1;
        var i = rate < 500 ? 0 : rate < 750 ? 1 : rate < 850 ? 2 : rate < 950 ? 3 : 4;
        var lv = sd.SkillState.SkillIdOld == GN_MIX_COOKING ? sd.SkillState.SkillLvOld : 0;
        var amount = lv == 1 ? 1 : 5 + rnd.Next(5);
        if (data.Items.Get(compensation[i]) is not { } d) return;
        var item = new InventoryItem { NameId = compensation[i], Amount = amount, Identify = true };
        AddProduced(sd, data, item, d, amount);
    }

    /// <summary>
    /// pc_additem in skill_produce_mix (skill.cpp:13370-13375, 13390-13395, 13477-13482): when it fails, clif_additem with
    /// the cause, and with skill_drop_items_full (default no) the item lands at the player's feet (map_addflooritem flag 4).
    /// </summary>
    public static void AddProduced(Player sd, GameData data, InventoryItem item, ItemData d, int amount, bool? dropItemsFull = null)
    {
        var res = InventoryOps.Add(sd, data, item, amount);
        if (res == AddItemResult.Success) return;
        sd.Send(InventoryOps.PickupAck(item, d, amount, (byte)res));
        if ((dropItemsFull ?? data.Battle.Get("skill_drop_items_full", 0) != 0) && sd.Map is { } map)
            FloorItems.Add(map, data, item, amount, sd.X, sd.Y, 0, 0, 0, 4, null, false, null, 0, new MapBattleRandom(map.Random));
    }

    /// <summary>skill_changematerial (skill.cpp:13843-13892): finds the itemlv 26 recipe the listed stacks make, in exact
    /// multiples, and produces it that many times.</summary>
    public static void ChangeMaterial(MapInstance map, Player sd, IReadOnlyList<(int Index, int Amount)> items)
    {
        var data = map.Data!;
        var n = items.Count;
        var p = 0;
        foreach (var r in data.Produce.All)
        {
            if (r.ItemLv != 26 || r.NameId <= 0) continue;
            p = 0;
            int j, c;
            do
            {
                c = 0;
                for (j = 0; j < r.Materials.Count; j++)
                {
                    var (matId, matAmount) = r.Materials[j];
                    if (matId <= 0) break; // no more items required
                    foreach (var (clientIndex, amount) in items)
                    {
                        var idx = clientIndex - 2;
                        if (idx < 0 || idx >= InventoryOps.MaxInventory) return;
                        var it = sd.Inventory.FirstOrDefault(i => i.Index == idx);
                        var nameId = it?.NameId ?? 0;
                        if (nameId > 0 && !it!.Identify) { MsgSkill(sd, GN_CHANGEMATERIAL, MsiSkillFailMaterialIdentity); return; } // skill.cpp:13867
                        if (matAmount > 0 && nameId == matId && amount - p * matAmount >= matAmount && (amount - p * matAmount) % matAmount == 0)
                            c++; // must be in exact amount
                    }
                }
                p++;
            } while (n == j && c == n);
            p--;
            if (p > 0)
            {
                ProduceMix.Produce(map, sd, GN_CHANGEMATERIAL, r.NameId, 0, 0, 0, p, r.Id);
                return;
            }
        }
        if (p == 0) MsgSkill(sd, GN_CHANGEMATERIAL, MsiSkillRecipeNotExist); // skill.cpp:13888-13889
    }

    /// <summary>battle_calc_damage on the attacker (battle.cpp:1983-1984): SC_BLOODSUCKER heals val1 % of a weapon hit,
    /// with a (2 * val1 - 1) % chance.</summary>
    public static void BloodSucker(Unit? src, long damage, int flag, IBattleRandom rnd)
    {
        if (src?.Map is not { } map || src.Sc.Empty || (flag & BfWeapon) == 0 || damage <= 0) return;
        if (src.Sc.Get(GeneticSc.BloodSucker) is not { } sce || rnd.Next(100) >= 2 * sce.Val1 - 1) return;
        SkillHelpers.Heal(map, src, (int)Math.Min(damage * sce.Val1 / 100, int.MaxValue), 0);
    }

    /// <summary>skill_castfix_sc (skill.cpp:10356-10357, RENEWAL_CAST): SC_MANDRAGORA adds 500 ms of fixed cast a level.</summary>
    public static int FixedCast(StatusChanges sc) => 500 * (sc.Get(GeneticSc.Mandragora)?.Val1 ?? 0);

    /// <summary>status_calc_int: SC_MANDRAGORA (status.cpp:6996-6997).</summary>
    public static int IntDown(StatusChanges sc) => 4 * (sc.Get(GeneticSc.Mandragora)?.Val1 ?? 0);

    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Has(GeneticSc.TearGas)) { s.Hit -= s.Hit * 50 / 100; s.Flee -= s.Flee * 50 / 100; } // status.cpp:7579-7580, 7707-7708
        if (sc.Has(GeneticSc.SmokePowder)) s.Flee += s.Flee * 20 / 100; // status.cpp:7705-7706
    }

    /// <summary>battle_calc_damage on the target (battle.cpp:1851-1867): Spore Explosion and Smoke Powder.</summary>
    public static long TargetDamage(Unit target, long damage, int flag)
    {
        var tsc = target.Sc;
        if (tsc.Empty || damage <= 0) return damage;
        if (tsc.Has(GeneticSc.SporeExplosion) && (flag & BfLong) == BfLong)
            damage += damage * (target is Mob { Data.Class: MobClass.Boss } ? 5 : 10) / 100;
        if (tsc.Has(GeneticSc.SmokePowder))
        {
            if ((flag & (BfShort | BfWeapon)) == (BfShort | BfWeapon)) damage -= damage * 15 / 100;
            else if ((flag & (BfLong | BfWeapon)) == (BfLong | BfWeapon)) damage -= damage * 50 / 100;
        }
        return damage;
    }

    // ---- GN_WALLOFTHORN (wallofthorns.cpp) ----

    public const int UntWallOfThorn = 0xe6; // skill.hpp e_skill_unit_id

    public sealed class WallOfThorn() : SkillImpl(GN_WALLOFTHORN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 10 * lv;

        /// <summary>castendPos2 (wallofthorns.cpp:13-16); skill_unitsetting keeps the spot in val3 (skill.cpp:6084-6089).</summary>
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is { } g) g.Val3 = (x << 16) | y;
        }
    }

    /// <summary>skill_init_unit_layout (skill.cpp:14274-14281): the 16-cell ring of Wall of Thorn, any direction.</summary>
    public static List<(int Dx, int Dy)>? Layout(SkillData sk)
    {
        if (sk.Id != GN_WALLOFTHORN) return null;
        int[] dx = [-1, -2, -2, -2, -2, -2, -1, 0, 1, 2, 2, 2, 2, 2, 1, 0];
        int[] dy = [2, 2, 1, 0, -1, -2, -2, -2, -2, -2, -1, 0, 1, 2, 2, 2];
        var cells = new List<(int, int)>(16);
        for (var i = 0; i < dx.Length; i++) cells.Add((dx[i], dy[i]));
        return cells;
    }

    /// <summary>skill_unitsetting's per-cell values (skill.cpp:6278-6283): a wall cell has 2000 + 2000 * lv HP (val1) and
    /// takes 20 hits (val2); the Fire Wall it turns into (flag 1) keeps the defaults.</summary>
    public static void CellValues(int skillId, int lv, int flag, SkillUnitCell unit)
    {
        if (skillId != GN_WALLOFTHORN || (flag & 1) != 0) return;
        unit.Val1 = 2000 + 2000 * lv;
        unit.Val2 = 20;
    }

    /// <summary>skill_unit_onplace_timer UNT_WALLOFTHORN (skill.cpp:7413-7420): push the unit back the way it faces and
    /// hit it 100 ms later (skill_addtimerskill with 4|SD_LEVEL); bosses are left alone.</summary>
    private static void WallOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        var sk = map.Data!.Skills.Get(g.SkillId)!;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(sk)) <= 0 || !SkillUnits.Hit(map, g, bl, tick)) return;
        if (u.Val2-- <= 0) return; // max hits reached
        if (bl is Mob m && (m.Mode & MobMode.StatusImmune) != 0) return;
        if (SkillUnitBlocks.Of(map, u) is { } su)
            Knockback.Blown(map, su, bl, sk.GetBlewCount(g.SkillLv), (int)bl.Dir, BlownFlag.IgnoreNoKnockback);
        SkillTimers.Add(map, ss, tick + 100, bl.Id, u.X, u.Y, g.SkillId, g.SkillLv, (int)SkillAttack.TypeOf(sk), 4 | SkillFlag.Level);
    }

    /// <summary>skill_unit_timer_sub while the unit is active (skill.cpp:12406-12413): a wall a fire hit turned into a
    /// Fire Wall goes as a whole; a cell out of HP or hits goes. True when the group is gone.</summary>
    public static bool WallTimer(MapInstance map, SkillUnitGroup g)
    {
        if (g.UnitId != UntWallOfThorn) return false;
        if (g.Val3 < 0)
        {
            SkillUnits.DelGroup(map, g);
            return true;
        }
        foreach (var u in g.Units.Where(u => u.Alive && (u.Val1 <= 0 || u.Val2 <= 0)).ToList()) SkillUnits.DelUnit(map, g, u);
        return !SkillUnits.Groups(map).Contains(g);
    }

    /// <summary>battle_weapon_attack (battle.cpp:7412-7415): a normal attack that hurts a wall cell uses one of its hits.</summary>
    public static void WallNormalHit(MapInstance map, Unit target, long damage)
    {
        if (damage <= 0 || target is not SkillUnitBl { Group: { SkillId: GN_WALLOFTHORN } g } su) return;
        if (--su.Cell.Val2 <= 0) SkillUnits.DelUnit(map, g, su.Cell);
    }

    /// <summary>battle_attr_fix (battle.cpp:568-587): a fire hit on a Wall of Thorn cell puts a Fire Wall (the skill's
    /// AlternateId unit, 3 s) on the wall's spot and ends the wall 300 ms later. False = the hit does no damage (the
    /// wall already burned, or its caster is gone).</summary>
    public static bool WallFireHit(Unit? target, int atkElem)
    {
        if (atkElem != EleFire || target is not SkillUnitBl { Group: { SkillId: GN_WALLOFTHORN } sg } su || su.Map is not { } map) return true;
        if (!su.Cell.Alive || sg.Val3 == -1 || map.Find(sg.SrcId) is not { IsDead: false } src2) return false;
        if (sg.UnitId != SkillUnits.UntFireWall)
        {
            SkillUnits.Place(map, src2, sg.SkillId, sg.SkillLv, sg.Val3 >> 16, sg.Val3 & 0xffff, map.Now, 1);
            sg.Val3 = -1;
            sg.Limit = map.Now - sg.Tick + 300;
        }
        return true;
    }

    // ---- GN_SLINGITEM (slingitem.cpp) ----

    // itemdb.hpp ITEMID_*_TO_THROW
    private const int HpIncPotSThrow = 13275, HpIncPotMThrow = 13276, HpIncPotLThrow = 13277, SpIncPotSThrow = 13278,
        SpIncPotMThrow = 13279, SpIncPotLThrow = 13280;

    private static bool InGroup(GameData data, string group, int nameId) =>
        data.ItemGroups.Id(group) is { } gid && data.ItemGroups.Get(gid) is { } g
        && g.SubGroups.Values.Any(sg => sg.Data.Values.Any(e => e.NameId == nameId)); // itemdb_group.item_exists

    /// <summary>GN_SLINGITEM (slingitem.cpp:14-79): throws the worn ammo. A bomb (IG_BOMB) attacks an enemy with
    /// GN_SLINGITEM_RANGEMELEEATK (the Pineapple Bomb hits every enemy on the target's cell); a throwable (IG_THROWABLE)
    /// gives its potion status or runs its script on the target player.</summary>
    public sealed class SlingItem() : SkillImpl(GN_SLINGITEM)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            if (src is Player sd)
            {
                if (Ammo.Equipped(sd) is not { NameId: var ammoId and > 0 }) return; // no ammo
                sd.SkillState.ItemId = ammoId;
                if (InGroup(data, "BOMB", ammoId))
                {
                    if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy)) // only attack if the target is an enemy
                    {
                        if (ammoId == PineappleBomb)
                        {
                            var f = flag | SkillFlag.BctEnemy | 1;
                            SkillAttack.ForEachInArea(map, target.X, target.Y, target.X, target.Y, src, f,
                                bl => UnitSkill.CastEndDamageId(map, src, bl, GN_SLINGITEM_RANGEMELEEATK, lv, tick, f));
                        }
                        else SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, GN_SLINGITEM_RANGEMELEEATK, lv, tick, flag);
                    }
                    else UnitSkill.Fail(sd, GN_SLINGITEM_RANGEMELEEATK, SkillFail.Level); // USESKILL_FAIL
                }
                else if (InGroup(data, "THROWABLE", ammoId))
                {
                    var ts = Combat.StatusOf(target);
                    switch (ammoId)
                    {
                        case HpIncPotSThrow or HpIncPotMThrow or HpIncPotLThrow: // MaxHP +(1000 * size - 500 + thrower BaseLv * 10 / 3)
                        {
                            var size = ammoId - HpIncPotSThrow + 1;
                            StatusChange.ScStart2(map, src, target, GeneticSc.PromoteHealthReserch, 100, 2, size, 500000);
                            SkillHelpers.Heal(map, target, Combat.MaxHp(target) * (size == 3 ? 5 : size) / 100, 0); // 1 / 2 / 5 %
                            break;
                        }
                        case SpIncPotSThrow or SpIncPotMThrow or SpIncPotLThrow: // MaxSP +(thrower BaseLv / 10 + 5 * size - 10) %
                        {
                            var size = ammoId - SpIncPotSThrow + 1;
                            StatusChange.ScStart2(map, src, target, GeneticSc.EnergyDrinkReserch, 100, 2, size, 500000);
                            SkillHelpers.Heal(map, target, 0, ts.MaxSp * (2 << (size - 1)) / 100); // 2 / 4 / 8 %
                            break;
                        }
                        default:
                            if (target is Player dstsd && data.Items.Get(ammoId) is { } d && !string.IsNullOrWhiteSpace(d.Script)
                                && data.Status.Scripts is { } runner)
                                runner.Run(new ItemScriptCall(dstsd, d, ItemScriptKind.Use)); // run_script(..., dstsd->id, fake_nd->id)
                            break;
                    }
                }
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv); // sent twice, as rathena does (the animation)
        }
    }

    /// <summary>GN_SLINGITEM_RANGEMELEEATK (slingitem.cpp:83-152): the ratio and effects depend on the bomb thrown (sd->itemid).</summary>
    public sealed class SlingItemAttack() : WeaponSkillImpl(GN_SLINGITEM_RANGEMELEEATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Unit is not Player sd) return;
            var st = src.Status;
            switch (sd.SkillState.ItemId)
            {
                case AppleBomb: ratio += 200 + st.Str + st.Dex; break;
                case CoconutBomb or PineappleBomb: ratio += 700 + st.Str + st.Dex; break;
                case MelonBomb: ratio += 400 + st.Str + st.Dex; break;
                case BananaBomb: ratio += 777 + st.Str + st.Dex; break;
                case BlackLump: ratio += -100 + (st.Str + st.Agi + st.Dex) / 3; break;
                case BlackHardLump: ratio += -100 + (st.Str + st.Agi + st.Dex) / 2; break;
                case VeryHardLump: ratio += -100 + st.Str + st.Agi + st.Dex; break;
            }
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (src is not Player sd) return;
            var jl = sd.Character.JobLevel;
            var blv = Combat.Side(src).Level;
            switch (sd.SkillState.ItemId)
            {
                case CoconutBomb:
                    StatusChange.ScStart1(map, src, target, Sc.Stun, 5 + jl / 2, lv, 1000 * jl / 3);
                    StatusChange.ScStart2(map, src, target, Sc.Bleeding, 3 + jl / 2, lv, src.Id, 1000 * blv / 4 + jl / 3);
                    break;
                case MelonBomb:
                    StatusChange.ScStart4(map, src, target, GeneticSc.MelonBomb, 100, lv, 20 + jl, 10 + jl / 2, 0, 1000 * blv / 4);
                    break;
                case BananaBomb:
                {
                    var conf = map.Data!.Battle.Get("banana_bomb_duration", 0);
                    var duration = (ushort)(conf != 0 ? conf : 1000 * jl / 4); // uint16
                    var ss = Combat.StatusOf(src);
                    var ts = Combat.StatusOf(target);
                    var rate = blv + jl + ss.Dex / 6 - Combat.Side(target).Level - ts.Agi / 4 - ts.Luk / 5;
                    StatusChange.ScStart1(map, src, target, GeneticSc.BananaBombSitdown, rate, lv, duration);
                    StatusChange.ScStart1(map, src, target, GeneticSc.BananaBomb, 100, lv, 30000);
                    break;
                }
            }
            sd.SkillState.ItemId = 0;
        }
    }

    /// <summary>status_change_start val3 of the potion statuses (status.cpp:12317-12338): val1 1 = drunk (the drinker's
    /// level), 2 = thrown (the thrower's); val2 = the size.</summary>
    public static void StartValues2(Unit? src, Unit bl, int type, int val1, int val2, ref int val3)
    {
        if (type is not (GeneticSc.PromoteHealthReserch or GeneticSc.EnergyDrinkReserch)) return;
        var who = val1 == 2 && src is not null ? src : bl;
        var lv = Combat.Side(who).Level;
        if (val1 is 1 or 2)
            val3 = type == GeneticSc.PromoteHealthReserch ? 1000 * val2 - 500 + lv * 10 / 3 : lv / 10 + 5 * val2 - 10;
        if (val3 <= 0) val3 = 0;
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_FIX: SC_PROMOTE_HEALTH_RESERCH (status.cpp:3172-3173).</summary>
    public static int MaxHpFix(StatusChanges sc) => sc.Get(GeneticSc.PromoteHealthReserch)?.Val3 ?? 0;

    /// <summary>status_get_spbonus_item: SC_ENERGY_DRINK_RESERCH (status.cpp:3405-3416, 3591).</summary>
    public static int MaxSpRate(StatusChanges sc) => sc.Get(GeneticSc.EnergyDrinkReserch)?.Val3 ?? 0;

    /// <summary>status_calc_speed slow (status.cpp:8120-8121): SC_MELON_BOMB.</summary>
    public static int Slow(StatusChanges sc) => sc.Get(GeneticSc.MelonBomb)?.Val2 ?? 0;

    /// <summary>status_calc_aspd (RENEWAL_ASPD) percent (status.cpp:8333-8334): SC_MELON_BOMB.</summary>
    public static int AspdBonus(StatusChanges sc) => -(sc.Get(GeneticSc.MelonBomb)?.Val3 ?? 0);

    /// <summary>status_calc_luk (status.cpp:7145-7146): SC_BANANA_BOMB.</summary>
    public static int LukDown(StatusChanges sc) => sc.Has(GeneticSc.BananaBomb) ? 75 : 0;
}
