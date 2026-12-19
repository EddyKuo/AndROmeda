// Alchemist skills. Ported from rathena src/map/skills/merchant/acidterror.cpp, bomb.cpp (AM_DEMONSTRATION),
// preparepotion.cpp (AM_PHARMACY), aidpotion.cpp (AM_POTIONPITCHER), alchemicalweapon.cpp, synthesizedshield.cpp,
// syntheticarmor.cpp, biochemicalhelm.cpp (AM_CP_*), callhomunculus.cpp, vaporize.cpp, homunculusresurrection.cpp and
// skill_factory_merchant.cpp (commit 1c33058), GPL-3.0; the RENEWAL Acid Terror status-DEF rule (battle.cpp:4800-4803,
// Battle/WeaponAttack.cs), UNT_DEMONSTRATION (skill.cpp:7171-7173, SkillUnits.cs), buildin_itemheal / buildin_percentheal
// with potion_flag 1 (script.cpp, kept in Items/ItemUsePort.cs).
// Coverage: AM_ACIDTERROR (ratio, bleeding, armor break), AM_DEMONSTRATION (the ground unit, weapon break),
// AM_PHARMACY (the produce list, Skills/ProduceMix.cs), AM_POTIONPITCHER (the potion's script run with potion_flag 1),
// AM_CP_WEAPON / SHIELD / ARMOR / HELM (SC_CP_*: no break, no strip; Skills/EquipBreak.cs), AM_CALLHOMUN, AM_REST,
// AM_RESURRECTHOMUN (over Units/HomunculusPort.cs); passives AM_AXEMASTERY (WeaponAttack.cs mastery),
// AM_LEARNINGPOTION (potion heal and Pharmacy rates).
// AM_BERSERKPITCHER (aidberserkpotion.cpp, the AidPotion class with the target's equip level check).
// AM_CANNIBALIZE / AM_SPHEREMINE (summonflora.cpp, summonmarinesphere.cpp; masters and slave AI in Units/MobSummons.cs).
// Left out: the Marine Sphere's self destruct (monster skills are not ported), AM_TWILIGHT*, the
// embryo requirement of AM_CALLHOMUN when no homunculus exists, SC_WATER_INSIGNIA / SC_CRITICALWOUND / SC_DEATHHURT / SC_NORECOVER_STATE on the potion
// target, item group heal rates of the thrower, healing a homunculus with Aid Potion (Companion HP is not healed here).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class AlchemistSkills
{
    private const int EmperiumMobId = 1288, EtHuk = 23; // MOBID_EMPERIUM; ET_HUK (clif.hpp:287)

    public static void Register(Action<SkillImpl> add)
    {
        add(new AcidTerror());
        add(new Bomb());
        add(new PreparePotion());
        add(new AidPotion());
        add(new AidPotion(SkillIds.AM_BERSERKPITCHER));
        add(new ChemicalProtection(SkillIds.AM_CP_WEAPON, EquipBreak.EqpWeapon));
        add(new ChemicalProtection(SkillIds.AM_CP_SHIELD, EquipBreak.EqpShield));
        add(new ChemicalProtection(SkillIds.AM_CP_ARMOR, EquipBreak.EqpArmor));
        add(new ChemicalProtection(SkillIds.AM_CP_HELM, (int)Data.EquipPos.HeadTop));
        add(new CallHomunculus());
        add(new Vaporize());
        add(new HomunculusResurrection());
        add(new SummonPlant(SkillIds.AM_CANNIBALIZE));
        add(new SummonPlant(SkillIds.AM_SPHEREMINE));
    }

    /// <summary>
    /// AM_CANNIBALIZE (SkillSummonFlora) and AM_SPHEREMINE (SkillSummonMarineSphere): a monster named after the caster,
    /// with the caster as master, AI_FLORA / AI_SPHERE and the skill's duration as lifetime (Units/MobSummons.cs).
    /// The castend check counts the caster's summons (skill.cpp:9384-9399).
    /// </summary>
    // Ported from rathena src/map/skills/merchant/summonflora.cpp, summonmarinesphere.cpp, skill.cpp:9384-9399 (commit 1c33058), GPL-3.0
    public sealed class SummonPlant(int skillId) : SkillImpl(skillId)
    {
        private static readonly int[] Plants =
            [MobSummons.MobIdGMandragora, MobSummons.MobIdGHydra, MobSummons.MobIdGFlora, MobSummons.MobIdGParasite, MobSummons.MobIdGGeographer];

        private int MobClass(int lv) => SkillId == SkillIds.AM_CANNIBALIZE ? Plants[Math.Clamp(lv, 1, 5) - 1] : MobSummons.MobIdMarineSphere;

        public override bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv)
        {
            var bc = map.Data!.Battle;
            var maxcount = SkillId == SkillIds.AM_CANNIBALIZE ? 6 - lv : map.Data.Skills.Get(SkillId)?.GetMaxCount(lv) ?? 0;
            if ((bc.Get("land_skill_limit", 0xFFF /* BL_ALL */) & 0x1 /* BL_PC */) == 0 || maxcount <= 0) return true;
            var (all, of) = MobSummons.Count(map, p.Id, MobClass(lv), SkillId);
            // Fails when: exceed max limit, or other plant types are already out (alchemist_summon_setting&4)
            if (of >= maxcount || (SkillId == SkillIds.AM_CANNIBALIZE && of != all && (bc.Get("alchemist_summon_setting", 12) & 4) != 0))
            {
                UnitSkill.Fail(p, SkillId);
                return false;
            }
            return true;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var ai = SkillId == SkillIds.AM_CANNIBALIZE ? MobAiType.Flora : MobAiType.Sphere;
            MobSummons.Summon(map, src, x, y, MobClass(lv), ai, UnitSkill.Time(map, SkillId, lv), SkillId, lv);
        }
    }

    public sealed class AcidTerror() : WeaponSkillImpl(SkillIds.AM_ACIDTERROR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv; // RENEWAL
            if (src.Unit is Player sd && SkillTree.Check(sd, SkillIds.AM_LEARNINGPOTION) > 0) ratio += 100;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            StatusChange.ScStart2(map, src, target, Sc.Bleeding, lv * 3, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));
            if (EquipBreak.Break(map, src, target, EquipBreak.EqpArmor, 1000 * lv + 500 - 1000, SkillFlag.BctEnemy) != 0) // RENEWAL
                map.SendArea(target.X, target.Y, new Protocol.ZcEmotion { Gid = target.Id, Type = EtHuk });
        }
    }

    /// <summary>AM_DEMONSTRATION: a burning unit that hits with the weapon and may break it.</summary>
    public sealed class Bomb() : SkillImpl(SkillIds.AM_DEMONSTRATION)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 20 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            EquipBreak.Break(map, src, target, EquipBreak.EqpWeapon, 300 * lv, SkillFlag.BctEnemy); // RENEWAL
    }

    /// <summary>AM_PHARMACY: the list of what can be brewed (produce group 22).</summary>
    public sealed class PreparePotion() : SkillImpl(SkillIds.AM_PHARMACY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            ProduceMix.SendList(sd, map.Data!, SkillId, 22);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>AM_POTIONPITCHER: throw the level's potion; its script runs with potion_flag 1 and the values heal the target.
    /// AM_BERSERKPITCHER (aidberserkpotion.cpp) is the same throw with an equip level check on a player target.</summary>
    public sealed class AidPotion(int skillId = SkillIds.AM_POTIONPITCHER) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var data = map.Data!;
            var sd = src as Player;
            var dstsd = target as Player;
            var tstatus = Combat.StatusOf(target);
            if (target is Mob { Data.Id: EmperiumMobId }) { _noConsume = true; return; }
            int hp = 0, sp = 0;
            if (sd is not null)
            {
                var sk = data.Skills.Get(SkillId)!;
                var x = lv % 11 - 1;
                var itemId = x >= 0 && x < sk.Require.ItemId.Length ? sk.Require.ItemId[x] : 0;
                var it = itemId > 0 ? sd.Inventory.Where(i => i.NameId == itemId).OrderBy(i => i.Index).FirstOrDefault() : null;
                if (it is null || data.Items.Get(itemId) is not { } d || it.Amount < sk.Require.Amount[x])
                {
                    UnitSkill.Fail(sd, SkillId);
                    _noConsume = true;
                    return;
                }
                if (SkillId == SkillIds.AM_BERSERKPITCHER && dstsd is not null && dstsd.Character.BaseLevel < d.EquipLevelMin)
                {
                    UnitSkill.Fail(sd, SkillId); // aidberserkpotion.cpp:43-47
                    _noConsume = true;
                    return;
                }
                var (potHp, potSp, perHp, perSp) = RunPotion(sd, d);
                var bonus = 100; // the Alchemist link adds the base level (aidpotion.cpp:49-50, aidberserkpotion.cpp:54-55)
                if (SoulLinkerSkills.HasSpirit(sd, SoulLinkerSkills.SL_ALCHEMIST)) bonus += sd.Character.BaseLevel;
                var rate = 100 + SkillTree.Check(sd, SkillIds.AM_POTIONPITCHER) * 10 + SkillTree.Check(sd, SkillIds.AM_LEARNINGPOTION) * 5;
                if (perHp > 0 || perSp > 0)
                {
                    hp = Combat.MaxHp(target) * perHp / 100;
                    hp = hp * rate * bonus / 10000;
                    if (dstsd is not null)
                    {
                        sp = dstsd.Character.MaxSp * perSp / 100;
                        sp = sp * rate * bonus / 10000;
                    }
                }
                else
                {
                    if (potHp > 0)
                    {
                        hp = potHp * rate * bonus / 10000;
                        hp = hp * (100 + tstatus.Vit * 2) / 100;
                        if (dstsd is not null) hp = hp * (100 + SkillTree.Check(dstsd, SkillIds.SM_RECOVERY) * 10) / 100;
                    }
                    if (potSp > 0)
                    {
                        sp = potSp * rate * bonus / 10000;
                        sp = sp * (100 + tstatus.Int * 2) / 100;
                        if (dstsd is not null) sp = sp * (100 + SkillTree.Check(dstsd, SkillIds.MG_SRECOVERY) * 10) / 100;
                    }
                }
                var j = SkillBonus(sd.Status.Bonus.SkillHeal);
                if (j != 0) { hp += hp * j / 100; sp += sp * j / 100; }
            }
            else
            {
                hp = lv switch { 1 => 45, 2 => 105, 3 => 175, _ => 325 };
                hp = (hp + map.Random.Next(lv * 20 + 1)) * (150 + lv * 10) / 100;
                hp = hp * (100 + tstatus.Vit * 2) / 100;
                if (dstsd is not null) hp = hp * (100 + SkillTree.Check(dstsd, SkillIds.SM_RECOVERY) * 10) / 100;
            }
            if (dstsd is not null && SkillBonus(dstsd.Status.Bonus.SkillHeal2) is var j2 and not 0)
            {
                hp += hp * j2 / 100;
                sp += sp * j2 / 100;
            }
            if (sd is not null && sd.Status.Hplus > 0) // final heal increased by HPlus
            {
                hp += hp * sd.Status.Hplus / 100;
                sp += sp * sd.Status.Hplus / 100;
            }
            if (target is Homunculus) hp *= 3; // RENEWAL: heal effectiveness is 3x for Homunculus
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (hp > 0 || sp <= 0) UnitSkill.NoDamage(map, null, target, SkillIds.AL_HEAL, hp);
            if (sp > 0) UnitSkill.NoDamage(map, null, target, SkillIds.MG_SRECOVERY, sp);
            if (target.Sc.Has(MonkSc.ExtremityFist)) sp = 0; // RENEWAL
            SkillHelpers.Heal(map, target, hp, sp);
        }

        private int SkillBonus(List<ItemBonus> list) => list.FirstOrDefault(b => b.Id == SkillId)?.Val ?? 0;

        /// <summary>run_script with potion_flag 1: what itemheal / percentheal in the potion's script ask for.</summary>
        private static (int Hp, int Sp, int PerHp, int PerSp) RunPotion(Player sd, Data.ItemData d)
        {
            ItemUse.BeginPotion();
            try
            {
                if (sd.Map?.Data?.Status.Scripts is { } runner && !string.IsNullOrWhiteSpace(d.Script))
                    runner.Run(new ItemScriptCall(sd, d, ItemScriptKind.Use));
            }
            finally { ItemUse.EndPotion(); }
            return (ItemUse.PotionHp, ItemUse.PotionSp, ItemUse.PotionPerHp, ItemUse.PotionPerSp);
        }
    }

    /// <summary>AM_CP_*: protect one piece of a player's equipment (fails without it).</summary>
    public sealed class ChemicalProtection(int skillId, int where) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (src is Player sd && (target is not Player dstsd || !Wears(dstsd, where)))
            {
                UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            var sc = map.Data!.Skills.Get(SkillId)!.Sc;
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart1(map, src, target, sc, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }

        /// <summary>pc_checkequip(sd, where) &gt;= 0.</summary>
        private static bool Wears(Player p, int where) => p.Inventory.Any(i => (i.Equip & (uint)where) != 0);
    }

    private static int _fallbackUnitId = 1_900_000_000;

    public sealed class CallHomunculus() : SkillImpl(SkillIds.AM_CALLHOMUN)
    {
        /// <summary>skill_check_condition_castbegin (skill.cpp:8701-8706): fails while a homunculus is out (alive or dead).</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.Homun is not { Vaporize: HomState.Active }) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            Func<int> newId = map.World is { } w ? w.NewUnitId : () => Interlocked.Increment(ref _fallbackUnitId);
            if (!HomunculusPort.Call(map, sd, map.Data!, newId, map.Random)) UnitSkill.Fail(sd, SkillId);
        }
    }

    public sealed class Vaporize() : SkillImpl(SkillIds.AM_REST)
    {
        /// <summary>skill_check_condition_castbegin (skill.cpp:8707-8712): needs an active homunculus with at least 80 % HP.</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.Homun is { IsActive: true } hd && hd.Hp >= (long)hd.MaxHp * 80 / 100) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (HomunculusPort.Vaporize(map, sd, HomState.Rest, map.Data)) UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else UnitSkill.Fail(sd, SkillId);
        }
    }

    public sealed class HomunculusResurrection() : SkillImpl(SkillIds.AM_RESURRECTHOMUN)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (src is Player sd && !HomunculusPort.Ressurect(map, sd, 20 * lv, x, y, map.Data!)) UnitSkill.Fail(sd, SkillId);
        }
    }
}
