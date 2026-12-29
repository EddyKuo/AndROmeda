// Guillotine Cross skills. Ported from rathena src/map/skills/thief/crossimpact.cpp, counterslash.cpp,
// crossripperslasher.cpp, rollingcutter.cpp, darkillusion.cpp, phantommenace.cpp, hallucinationwalk.cpp,
// venompressure.cpp, antidote.cpp, createnewpoison.cpp and skill_factory_thief.cpp:161-194 (GC_VENOMIMPRESS and
// GC_WEAPONBLOCKING are StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   status.cpp status_change_start 11875-11882 (SC_VENOMIMPRESS, SC_WEAPONBLOCKING), 11898-11902 (SC_HALLUCINATIONWALK),
//   status_change_end 13824-13825 (SC_HALLUCINATIONWALK_POSTDELAY), status_change_timer 14592-14599 (SC_WEAPONBLOCKING),
//   status_calc_flee 7655-7656, status_calc_speed 8082 and status_calc_aspd 8315 (SC_HALLUCINATIONWALK_POSTDELAY);
//   battle.cpp battle_attr_fix 635-641 (SC_VENOMIMPRESS), battle_status_block_damage 1428-1434 (SC_WEAPONBLOCKING);
//   skill.cpp skill_attack 2875-2878 (SC_HALLUCINATIONWALK
//   dodges magic), skill_check_condition_castbegin 8767-8772 (GC_HALLUCINATIONWALK), 13014 / 13451 (GC_CREATENEWPOISON
//   produce effects 2 / 3, Skills/ProduceMix.cs).
// Coverage: GC_VENOMIMPRESS, GC_CROSSIMPACT, GC_DARKILLUSION, GC_CREATENEWPOISON, GC_ANTIDOTE, GC_WEAPONBLOCKING,
// GC_COUNTERSLASH (needs SC_WEAPONBLOCK_ON: skill_db Requires.Status), GC_VENOMPRESSURE, GC_PHANTOMMENACE,
// GC_HALLUCINATIONWALK (with the SC_HALLUCINATIONWALK_POSTDELAY speed and ASPD, wired in Skills/ThirdJobExtras.cs),
// GC_ROLLINGCUTTER (skill_blown ends SC_ROLLINGCUTTER, skill.cpp:2261-2262, in Skills/Knockback.cs), GC_CROSSRIPPERSLASHER.
// Also: poisoningweapon.cpp with clif_poison_list (clif.cpp:19757-19779, ZC_MAKINGARROW_LIST of the IG_POISON items),
// clif_parse_SelectArrow 13454-13485 and skill_poisoningweapon (skill.cpp:13575-13613); SC_POISONINGWEAPON on hit
// (battle.cpp:1988-1993); Venom Pressure's poison (skill.cpp:3276-3284); poisonsmoke.cpp with skill_unitsetting
// 6066-6072 and skill_unit_onplace_timer 7324-7327 (UNT_POISONSMOKE); the eight new poisons: status_change_start
// 10550-10566 (no stacking on the target, the caster's bonus goes), 11170-11213 / 11883-11887 (values and intervals,
// status_get_sc_interval 9571-9600), status_change_timer 14274-14365, 14584-14590 and the interval countdown
// 15218-15223, status_get_hpbonus 3248-3249 (SC_VENOMBLEED), status_calc_flee 7685-7686, status_calc_speed 8169-8170 /
// 8211-8212, status_calc_aspd 8317-8318 (SC_PARALYSE).
// The poisons' less common effects: SC_MAGICMUSHROOM's random magic_mushroom_db skill and ET_SMILE (status.cpp:
// 14296-14340, Data/MagicMushroomDb.cs), the caster's after-cast delay (skill.cpp:10466, UnitSkill.DelayFix), the regen
// blocks (status.cpp:5410, 5426, NaturalHeal.Rates), SC_OBLIVIONCURSE's skill restriction (status.cpp:5683,
// StatusChange.NoCastCond) and ET_QUESTION, SC_DEATHHURT's heal penalty (skill.cpp:752, MagicAttack.Heal; pc.cpp:10753,
// ItemUsePort), SC_VENOMBLEED's reflect reduction (battle.cpp:6893, StatusDamage), the caster's part without an icon
// (skill.cpp:13605). SC_PYREXIA's crit_atk_rate is ThirdJobExtras.PcBonus. Phantom Menace's Shadow Form chance is in
// PhantomMenace.CastEndDamageId.
// Also: weaponcrush.cpp (GC_WEAPONCRUSH, skill_strip_equip in Skills/EquipBreak.cs), cloakingexceed.cpp (GC_CLOAKINGEXCEED;
// status.cpp 11889-11896 values, 14601-14605 SP drain, 1604-1605 hits, 8167-8168 speed; battle.cpp 7210-7211 attacking
// ends it), darkclaw.cpp (GC_DARKCROW; status.cpp 12488-12489, battle.cpp 1797-1806 the melee damage bonus).
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Skills;

/// <summary>The Guillotine Cross sc_type values (status.hpp).</summary>
public static class GuillotineCrossSc
{
    public const int VenomImpress = 361, PoisoningWeapon = 362, WeaponBlocking = 363, CloakingExceed = 364, HallucinationWalk = 365,
        HallucinationWalkPostDelay = 366, RollingCutter = 367, WeaponBlockOn = 700;
}

public static class GuillotineCrossSkills
{
    public const int GC_VENOMIMPRESS = 2021, GC_CROSSIMPACT = 2022, GC_DARKILLUSION = 2023, GC_RESEARCHNEWPOISON = 2024,
        GC_CREATENEWPOISON = 2025, GC_ANTIDOTE = 2026, GC_POISONINGWEAPON = 2027, GC_WEAPONBLOCKING = 2028, GC_COUNTERSLASH = 2029,
        GC_WEAPONCRUSH = 2030, GC_VENOMPRESSURE = 2031, GC_POISONSMOKE = 2032, GC_CLOAKINGEXCEED = 2033, GC_PHANTOMMENACE = 2034,
        GC_HALLUCINATIONWALK = 2035, GC_ROLLINGCUTTER = 2036, GC_CROSSRIPPERSLASHER = 2037, GC_DARKCROW = 5001;
    public const int ScDarkCrow = 558;
    private const byte EtQuestion = 1, EtSmile = 18; // emotion_type (clif.hpp:265, 282)
    /// <summary>The produce group of the new poisons (clif_skill_produce_mix_list(sd, GC_CREATENEWPOISON, 25)).</summary>
    public const int PoisonTrigger = 25;
    private const int FailCondition = 41; // USESKILL_FAIL_CONDITION

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(GC_VENOMIMPRESS));
        add(new StatusSkillImpl(GC_WEAPONBLOCKING, true));
        add(new CrossImpact());
        add(new DarkIllusion());
        add(new CreateNewPoison());
        add(new Antidote());
        add(new CounterSlash());
        add(new VenomPressure());
        add(new PhantomMenace());
        add(new HallucinationWalk());
        add(new RollingCutter());
        add(new CrossRipperSlasher());
        add(new ShadowChaserSkills.Toggle(GC_CLOAKINGEXCEED));
        add(new WeaponCrush());
        add(new DarkClaw());
        add(new PoisoningWeapon());
        add(new PoisonSmoke());
    }

    /// <summary>The new poisons' sc_type values (status.hpp), SC_TOXIN .. SC_LEECHESEND.</summary>
    public const int ScToxin = 368, ScParalyse = 369, ScVenomBleed = 370, ScMagicMushroom = 371, ScDeathHurt = 372, ScPyrexia = 373,
        ScOblivionCurse = 374, ScLeechesEnd = 375;
    private const int ScBlindSc = 8;

    /// <summary>battle_attack_sc_bonus: Pyrexia on the poisoner's own weapon (val3 0) raises normal attacks (battle.cpp:4671-4674).</summary>
    public static int PyrexiaRate(Unit? src, int skillId) => skillId == 0 && src?.Sc.Get(ScPyrexia) is { Val3: 0 } p ? p.Val2 : 0;

    /// <summary>skill_poisoningweapon's item to status table (itemdb.hpp poison_item_list).</summary>
    public static int PoisonStatus(int nameId) => nameId switch
    {
        12717 => ScParalyse, 12718 => ScLeechesEnd, 12719 => ScOblivionCurse, 12720 => ScDeathHurt, 12721 => ScToxin,
        12722 => ScPyrexia, 12723 => ScMagicMushroom, 12724 => ScVenomBleed, _ => 0,
    };

    /// <summary>poisoningweapon.cpp + clif_poison_list: the poisons in the inventory (IG_POISON).</summary>
    public sealed class PoisoningWeapon() : SkillImpl(GC_POISONINGWEAPON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var data = map.Data!;
            var group = data.ItemGroups.Id("POISON") is { } gid ? data.ItemGroups.Get(gid) : null;
            var pkt = new RoServer.Protocol.ZcMakingarrowList();
            foreach (var it in sd.Inventory)
                if (group is not null && group.SubGroups.Values.Any(sg => sg.Data.Values.Any(e => e.NameId == it.NameId)))
                    pkt.Items.Add(new RoServer.Protocol.ZcMakingarrowListSub { ItemId = (uint)it.NameId });
            if (pkt.Items.Count > 0)
            {
                sd.Send(pkt);
                sd.SkillState.MenuSkillId = GC_POISONINGWEAPON;
                sd.SkillState.MenuSkillVal = lv;
            }
            else UnitSkill.Fail(sd, GC_POISONINGWEAPON, (SkillFail)43); // USESKILL_FAIL_GUILLONTINE_POISON
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>skill_poisoningweapon (skill.cpp:13575-13613): the chosen poison coats the weapon; the caster gets its bonus part.</summary>
    public static void SelectPoison(MapInstance map, Player sd, int nameId)
    {
        var data = map.Data!;
        var it = sd.Inventory.FirstOrDefault(i => i.NameId == nameId && i.Equip == 0);
        if (nameId == 0 || it is null || !Items.InventoryOps.Delete(sd, data, it.Index, 1))
        {
            UnitSkill.Fail(sd, GC_POISONINGWEAPON);
            return;
        }
        var type = PoisonStatus(nameId);
        if (type == 0)
        {
            UnitSkill.Fail(sd, GC_POISONINGWEAPON);
            return;
        }
        var lv = sd.SkillState.MenuSkillVal;
        StatusChange.End(map, sd, GuillotineCrossSc.PoisoningWeapon); // so a new poison can be applied
        var time = UnitSkill.Time(map, GC_POISONINGWEAPON, lv);
        StatusChange.ScStart4(map, sd, sd, GuillotineCrossSc.PoisoningWeapon, 100, SkillTree.Check(sd, GC_RESEARCHNEWPOISON), type, 2 + 2 * lv, 0, time);
        StatusChange.Start(map, sd, sd, type, 10000, lv, 0, 0, 0, time, ScStart.NoAvoid | ScStart.NoIcon); // the caster's bonus
    }

    /// <summary>battle_calc_damage (battle.cpp:1988-1993): +10% melee damage and the chance to poison.</summary>
    public static long PoisoningWeaponHit(Unit src, Unit target, long damage, int flag, IBattleRandom rnd)
    {
        if ((flag & BfShort) == 0 || damage <= 0 || src.Sc.Get(GuillotineCrossSc.PoisoningWeapon) is not { } pw || src.Map is not { } map) return damage;
        damage += damage * 10 / 100;
        if (rnd.Next(100) < pw.Val3)
            StatusChange.ScStart4(map, src, target, pw.Val2, 100, pw.Val1, 0, 1, 0,
                UnitSkill.Time2(map, GC_POISONINGWEAPON, pw.Val2 == ScVenomBleed ? 1 : 2));
        return damage;
    }

    /// <summary>poisonsmoke.cpp: needs a coated weapon; the unit carries the poison (skill_unitsetting 6066-6072).</summary>
    public sealed class PoisonSmoke() : SkillImpl(GC_POISONSMOKE)
    {
        [ThreadStatic] private static bool _noConsume;
        public override bool SkipConsume(Unit src) { var r = _noConsume; _noConsume = false; return r; }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (!src.Sc.Has(GuillotineCrossSc.PoisoningWeapon))
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)32); // USESKILL_FAIL_GC_POISONINGWEAPON
                _noConsume = true;
                return;
            }
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, SkillId, lv, DamageType.Single);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, flag);
        }
    }

    /// <summary>skill_unitsetting GC_POISONSMOKE (skill.cpp:6066-6072): the poison type and the research level. False = no unit.</summary>
    public static bool BeforePlace(MapInstance map, Unit src, int skillId, ref int val1, ref int val2, ref int val3)
    {
        if (skillId != GC_POISONSMOKE) return true;
        if (src.Sc.Get(GuillotineCrossSc.PoisoningWeapon) is not { } pw) return false;
        val2 = pw.Val2; // type of poison
        val3 = pw.Val1;
        StatusChange.End(map, src, GuillotineCrossSc.PoisoningWeapon);
        return true;
    }

    /// <summary>skill_unit_onplace_timer UNT_POISONSMOKE (skill.cpp:7324-7327). True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl, Func<bool> hit)
    {
        if (g.SkillId != GC_POISONSMOKE) return false;
        if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy) || !hit()) return true;
        if (!bl.Sc.Has(g.Val2) && map.Random.Next(100) < 50)
            StatusChange.ScStart4(map, ss, bl, g.Val2, 100, g.Val3, 0, 1, 0, UnitSkill.Time2(map, GC_POISONINGWEAPON, 1));
        return true;
    }

    /// <summary>skill_attack's post-damage effects (skill.cpp:3276-3284): Venom Pressure puts the coat's poison on the target.</summary>
    public static void AfterAttack(MapInstance map, Unit src, Unit bl, int skillId, int lv, long damage)
    {
        if (skillId != GC_VENOMPRESSURE || damage <= 0 || src.Sc.Get(GuillotineCrossSc.PoisoningWeapon) is not { } pw) return;
        if (map.Random.Next(100) >= 70 + 5 * lv) return;
        StatusChange.ScStart4(map, src, bl, pw.Val2, 100, pw.Val1, 0, 1, 0, UnitSkill.Time2(map, GC_POISONINGWEAPON, 1));
        StatusChange.End(map, src, GuillotineCrossSc.PoisoningWeapon);
        UnitSkill.NoDamage(map, src, bl, skillId, lv);
    }

    private static bool IsNewPoison(int type) => type is >= ScToxin and <= ScLeechesEnd;

    /// <summary>status_change_start 10550-10566: a poison does not stack or renew on a target; the caster's bonus part ends.</summary>
    public static bool? Check(MapInstance map, Unit bl, int type)
    {
        if (!IsNewPoison(type)) return null;
        for (var i = ScToxin; i <= ScLeechesEnd; i++)
        {
            if (bl.Sc.Get(i) is not { } e) continue;
            if (e.Val3 == 1) return false;
            StatusChange.End(map, bl, i);
        }
        return null;
    }

    /// <summary>The countdown of status_change_timer (status.cpp:15218-15223): the next interval, or 0 to end.</summary>
    private static int Next(StatusChangeEntry e, int interval)
    {
        if (e.Val4 < 100) return 0;
        var next = Math.Min(e.Val4, interval);
        e.Val4 -= interval;
        return next;
    }

    private static int CurSp(Unit u) => u switch { Player p => p.Character.Sp, Companion c => c.Sp, _ => 0 };

    private static int PoisonTick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        var st = Combat.StatusOf(bl);
        var tick = map.Now;
        switch (e.Type)
        {
            case ScToxin:
                if (e.Val4 >= 0)
                {
                    if (e.Val3 == 1) // target: 1 damage and 3% SP every 10 s
                    {
                        Combat.ClifDamage(map, bl, bl, tick, st.Amotion, st.Dmotion + 500, 1, 1, DamageType.Normal, 0, false);
                        Combat.StatusDamage(map, bl, bl, 1, st.Dmotion + 500);
                        StatusChange.Charge(map, bl, 0, Math.Min(CurSp(bl), st.MaxSp * 3 / 100));
                    }
                    else if (CurSp(bl) < st.MaxSp) SkillHelpers.Heal(map, bl, 0, st.MaxSp / 100); // caster
                }
                return Next(e, e.Val3 == 1 ? 10000 : 1000);
            case ScMagicMushroom:
                if (e.Val4 >= 0)
                {
                    long damage = st.MaxHp * 3 / 100;
                    var hp = Combat.Hp(bl);
                    if (hp <= damage) damage = hp - 1; // cannot kill
                    if (damage > 0) Combat.StatusDamage(map, null, bl, damage, 0); // status_zap
                    if (bl.Sc.Has(ScMagicMushroom)) // killed? should not
                    {
                        // a random magic_mushroom_db skill at level 1, not while sitting (status.cpp:14310-14336)
                        var db = map.Data!.MagicMushroom;
                        if (db.Count > 0 && bl is Player sd && !Sitting.IsSitting(sd))
                        {
                            var skillId = db.Skills[map.Random.Next(db.Count)];
                            if (map.Data.Skills.Get(skillId) is not { } sk) return Next(e, 4000);
                            Combat.StopAttack(map, bl);
                            UnitSkill.CastCancel(map, bl);
                            switch (UnitSkill.CastTypeOf(sk))
                            {
                                case CastType.Ground: UnitSkill.CastEndPos2(map, bl, bl.X, bl.Y, skillId, 1, tick, 0); break;
                                case CastType.NoDamage: UnitSkill.CastEndNoDamageId(map, bl, bl, skillId, 1, tick, 0); break;
                                case CastType.Damage: UnitSkill.CastEndDamageId(map, bl, bl, skillId, 1, tick, 0); break;
                            }
                        }
                        map.SendArea(bl.X, bl.Y, new RoServer.Protocol.ZcEmotion { Gid = bl.Id, Type = EtSmile });
                    }
                }
                return Next(e, 4000);
            case ScPyrexia:
                if (e.Val4 >= 0)
                {
                    Combat.ClifDamage(map, bl, bl, tick, st.Amotion, st.Dmotion + 500, 100, 1, DamageType.Normal, 0, false);
                    Combat.StatusDamage(map, bl, bl, 100, st.Dmotion + 500);
                    UnitSkill.CastCancel(map, bl);
                }
                return Next(e, 3000);
            case ScLeechesEnd:
                if (e.Val4 >= 0)
                {
                    long damage = (long)st.Vit * (e.Val1 - 3) + st.MaxHp / 100;
                    Combat.ClifDamage(map, bl, bl, tick, st.Amotion, st.Dmotion + 500, damage, 1, DamageType.Normal, 0, false);
                    Combat.StatusDamage(map, bl, bl, damage, st.Dmotion + 500);
                    UnitSkill.CastCancel(map, bl);
                }
                return Next(e, 1000);
            case ScDeathHurt:
                if (e.Val4 >= 0 && Combat.Hp(bl) < st.MaxHp) SkillHelpers.Heal(map, bl, st.MaxHp / 100, 0);
                return Next(e, 1000);
            case ScOblivionCurse: // ET_QUESTION every 3 s (status.cpp:14584-14590)
                if (--e.Val4 < 0) return 0;
                map.SendArea(bl.X, bl.Y, new RoServer.Protocol.ZcEmotion { Gid = bl.Id, Type = EtQuestion });
                return 3000;
        }
        return 0;
    }

    /// <summary>weaponcrush.cpp: strip the weapon of the one whose attack was blocked (also after the hit).</summary>
    public sealed class WeaponCrush() : WeaponSkillImpl(GC_WEAPONCRUSH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (EquipBreak.Strip(map, src, target, SkillId, lv)) UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            UnitSkill.CastEndNoDamageId(map, src, target, SkillId, lv, tick, SkillFlag.BctEnemy);
    }

    /// <summary>darkclaw.cpp: ATK (100 x level) %, then SC_DARKCROW even on a miss.</summary>
    public sealed class DarkClaw() : WeaponSkillImpl(GC_DARKCROW)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 100 * (lv - 1);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            StatusChange.ScStart1(map, src, target, ScDarkCrow, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>battle_calc_damage 1797-1806: SC_DARKCROW raises melee damage taken (half on bosses).</summary>
    public static long DarkCrow(Unit target, long damage, int flag)
    {
        if (target.Sc.Get(ScDarkCrow) is not { } dc || (flag & (0x10 | 0x02)) != 0x10) return damage; // BF_SHORT, not BF_MAGIC
        var bonus = dc.Val2;
        if (target is Mob { Data.Class: RoServer.Core.Data.MobClass.Boss }) bonus /= 2;
        return damage + damage * bonus / 100;
    }

    /// <summary>status_damage 1604-1605: each hit taken uses up one of Cloaking Exceed's hits.</summary>
    public static void OnDamaged(MapInstance map, Unit target)
    {
        if (target.Sc.Get(GuillotineCrossSc.CloakingExceed) is { } ce && --ce.Val2 <= 0) StatusChange.End(map, target, GuillotineCrossSc.CloakingExceed);
    }

    /// <summary>status_calc_speed 8167-8168: Cloaking Exceed's walk speed bonus.</summary>
    public static int Haste(StatusChanges sc) => sc.Get(GuillotineCrossSc.CloakingExceed)?.Val3 ?? 0;

    public sealed class CrossImpact() : WeaponSkillImpl(GC_CROSSIMPACT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1400 + 150 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = (int)Dir.NorthEast;
            if (target.X != src.X || target.Y != src.Y)
                dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y); // dir based on target as we move player based on target location
            if (Knockback.CheckUnitMovePos(map, 0, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], true, true))
            {
                Knockback.Blown(map, src);
                base.CastEndDamageId(map, src, target, lv, tick, flag);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    public sealed class DarkIllusion() : WeaponSkillImpl(GC_DARKILLUSION)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            var x = dir is > 0 and < 4 ? 2 : dir > 4 ? -2 : 0;
            var y = dir is > 2 and < 6 ? 2 : dir == 7 || dir < 2 ? -2 : 0;
            if (!Knockback.MovePos(map, src, target.X + x, target.Y + y, true, true)) return;
            Knockback.Blown(map, src);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            if (map.Random.Next(100) < 4 * lv)
                UnitSkill.CastEndDamageId(map, src, target, GC_CROSSIMPACT, lv, tick, flag);
        }
    }

    public sealed class CreateNewPoison() : SkillImpl(GC_CREATENEWPOISON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            ProduceMix.SendList(sd, map.Data!, GC_RESEARCHNEWPOISON, PoisonTrigger); // clif_skill_produce_mix_list swaps in the research skill
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class Antidote() : SkillImpl(GC_ANTIDOTE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (map.Data is not { } data) return;
            foreach (var name in new[] { "PARALYSE", "PYREXIA", "DEATHHURT", "LEECHESEND", "VENOMBLEED", "MAGICMUSHROOM", "TOXIN", "OBLIVIONCURSE" })
                if (data.StatusChanges.IdOf("SC_" + name) is var sc and >= 0) StatusChange.End(map, target, sc);
        }
    }

    public sealed class CounterSlash() : SplashSkillImpl(GC_COUNTERSLASH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            // ATK [{(Skill Level x 150) + 300} x Caster's Base Level / 120]% + ATK [(AGI x 2) + (Caster's Job Level x 4)]%
            ratio += -100 + 300 + 150 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 120);
            ratio += src.Status.Agi * 2;
            ratio += (src.Unit is Player sd ? SkillTree.ThirdJobLevel(sd) : 0) * 4; // a fourth job counts change_level_4th (counterslash.cpp:24)
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    public sealed class VenomPressure() : WeaponSkillImpl(GC_VENOMPRESSURE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 900;
        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += 10 + 4 * lv;
    }

    public sealed class PhantomMenace() : WeaponSkillImpl(GC_PHANTOMMENACE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 200;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) return; // only hits invisible targets
            // phantommenace.cpp:19-26: hidden, cloaked, chase-walking, camouflaged or in a Stealth Field
            if ((StatusChange.Option(target) & (OptionHide | OptionCloak | OptionChasewalk)) != 0 || target.Sc.Has(RangerSc.Camouflage)
                || target.Sc.Has(MechanicSc.StealthField))
            {
                StatusChange.End(map, target, GuillotineCrossSc.CloakingExceed);
                base.CastEndDamageId(map, src, target, lv, tick, flag);
            }
            // [100 - (Skill Level x 10)] % to end SC__SHADOWFORM, no damage
            if (target.Sc.Get(ShadowChaserSc.ShadowForm) is { } sf && map.Random.Next(100) < 100 - sf.Val1 * 10)
                StatusChange.End(map, target, ShadowChaserSc.ShadowForm);
        }

        // Ported from rathena src/map/skills/thief/phantommenace.cpp:29-34 (commit 1c33058), GPL-3.0
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // clif_skill_damage(DMGVAL_IGNORE) first: the client plays the skill's hit effects from this ZC_NOTIFY_SKILL
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, -30000, 1, SkillId, lv, DamageType.Single);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            // skill_area_sub does not skip the hidden, and skill_attack only checks them for SD_ANIMATION splash or ground
            // skills (skill.cpp:2721-2729): the hidden and cloaked are the targets here
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f), hidden: true);
        }
    }

    public sealed class HallucinationWalk() : StatusSkillImpl(GC_HALLUCINATIONWALK)
    {
        /// <summary>skill_check_condition_castbegin: not again while it or its after-effect runs.</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (!p.Sc.Has(GuillotineCrossSc.HallucinationWalk) && !p.Sc.Has(GuillotineCrossSc.HallucinationWalkPostDelay)) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = Combat.MaxHp(target) / 10;
            if (Combat.Hp(target) < heal || !StatusChange.Charge(map, target, heal, 0)) // if you haven't enough HP skill fails
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId, SkillFail.HpInsufficient);
                return;
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }

    public sealed class RollingCutter() : WeaponSkillImpl(GC_ROLLINGCUTTER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 50 + 80 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[2] = 0;
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Preamble | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f), preamble: (SkillId, lv, tick));
            var count = 1;
            if (target.Sc.Get(GuillotineCrossSc.RollingCutter) is { } rc)
            {
                // every time the skill is cast the status change is reset adding a counter
                count = Math.Min(count + rc.Val1, 10); // max counter
                StatusChange.End(map, target, GuillotineCrossSc.RollingCutter);
            }
            StatusChange.ScStart1(map, src, target, GuillotineCrossSc.RollingCutter, 100, count, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    public sealed class CrossRipperSlasher() : WeaponSkillImpl(GC_CROSSRIPPERSLASHER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 80 * lv + src.Status.Agi * 3;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc.Get(GuillotineCrossSc.RollingCutter) is { } rc) ratio += rc.Val1 * 200;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && !src.Sc.Has(GuillotineCrossSc.RollingCutter))
                UnitSkill.Fail(sd, SkillId, (SkillFail)FailCondition);
            else base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    // ---- status hooks (ThirdJobHooks.cs) ----

    public static void StartValues(Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case GuillotineCrossSc.VenomImpress:
                val2 = 10 * val1;
                break;
            case ScToxin: // status.cpp:11170-11176
                tickTime = val3 == 1 ? 10000 : 1000;
                val4 = (int)(tick - tickTime);
                break;
            case ScDeathHurt: // only the caster's part has a timer
                if (val3 == 1) break;
                tickTime = 1000;
                val4 = (int)(tick - tickTime);
                break;
            case ScLeechesEnd:
                if (val3 == 0) break;
                tickTime = 1000;
                val4 = (int)(tick - tickTime);
                break;
            case ScPyrexia:
                if (val3 == 1)
                {
                    // blind for the whole time, unavoidable, but a green potion cures it
                    if (bl.Map is { } pmap) StatusChange.Start(pmap, bl, bl, ScBlindSc, 10000, val1, 0, 0, 0, tick, ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
                    tickTime = 3000;
                    val4 = (int)(tick - tickTime);
                }
                else val2 = 15; // CRIT % and ATK % increase
                break;
            case ScVenomBleed:
                if (val3 == 0) val2 = 30; // reflect damage % reduction
                break;
            case ScMagicMushroom:
                if (val3 == 1)
                {
                    tickTime = 4000;
                    val4 = (int)(tick - tickTime);
                }
                else val2 = 10; // after-cast delay % reduction
                break;
            case ScOblivionCurse:
                if (val3 == 0) break;
                val4 = (int)(tick / 3000);
                tickTime = 3000;
                break;
            case GuillotineCrossSc.WeaponBlocking:
                val2 = 10 + 2 * val1; // chance
                val4 = (int)(tick / 5000);
                tickTime = 5000;
                break;
            case GuillotineCrossSc.HallucinationWalk:
                val2 = 50 * val1; // evasion rate of physical attacks (flee)
                val3 = 10 * val1; // evasion rate of magical attacks
                break;
            case GuillotineCrossSc.CloakingExceed:
            {
                val2 = (val1 + 1) / 2; // hits
                val3 = (val1 - 1) * 10; // walk speed
                var bc = bl.Map?.Data?.Battle;
                val4 |= bl is Player ? (bc?.Get("player_cloak_check_type", 1) ?? 1) & 7 : (bc?.Get("monster_cloak_check_type", 4) ?? 4) & 7;
                tickTime = 1000;
                break;
            }
            case ScDarkCrow:
                val2 = 30 * val1; // ATK bonus
                break;
        }
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == GuillotineCrossSc.HallucinationWalk)
            StatusChange.ScStart1(map, bl, bl, GuillotineCrossSc.HallucinationWalkPostDelay, 100, e.Val1,
                UnitSkill.Time2(map, GC_HALLUCINATIONWALK, e.Val1));
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == GuillotineCrossSc.CloakingExceed) return StatusChange.Charge(map, bl, 0, 10 - e.Val1) ? 1000 : 0; // status.cpp:14601-14605
        if (IsNewPoison(e.Type)) return PoisonTick(map, bl, e); // status.cpp:14274-14365, 14584-14590
        if (e.Type != GuillotineCrossSc.WeaponBlocking) return null;
        if (--e.Val4 >= 0 && StatusChange.Charge(map, bl, 0, 3)) return 5000;
        return 0;
    }

    // ---- status calc ----

    public static int Flee(StatusChanges sc) => sc.Get(GuillotineCrossSc.HallucinationWalk)?.Val2 ?? 0;

    /// <summary>status_calc_flee 7685-7686: a paralysed target loses 10% FLEE.</summary>
    public static bool Paralysed(StatusChanges sc) => sc.Get(ScParalyse) is { Val3: 1 };

    /// <summary>status_get_hpbonus 3248-3249: SC_VENOMBLEED on a target, -15% Max HP.</summary>
    public static int MaxHpRate(StatusChanges sc) => sc.Get(ScVenomBleed) is { Val3: 1 } ? -15 : 0;

    /// <summary>SC_HALLUCINATIONWALK_POSTDELAY: walk and attack at half speed (status_calc_speed 8082, status_calc_aspd 8315).</summary>
    public static bool Slowed(StatusChanges sc) => sc.Has(GuillotineCrossSc.HallucinationWalkPostDelay);

    /// <summary>status_calc_aspd(.., false): the percent taken off (SC_HALLUCINATIONWALK_POSTDELAY 50, status.cpp:8315-8316).</summary>
    public static int AspdPenalty(StatusChanges sc) => (Slowed(sc) ? 50 : 0) + (Paralysed(sc) ? 10 : 0); // SC_PARALYSE 10 (8317-8318)

    // ---- battle hooks ----

    /// <summary>battle_attr_fix: SC_VENOMIMPRESS raises the poison element ratio on the target.</summary>
    public static int AttrRatio(StatusChanges? tsc, int atkElem) =>
        atkElem == ElePoison && tsc?.Get(GuillotineCrossSc.VenomImpress) is { } vi ? vi.Val2 : 0;

    /// <summary>battle_status_block_damage SC_WEAPONBLOCKING: a melee or weapon hit may be blocked, opening Counter Slash.</summary>
    public static bool WeaponBlocking(Unit? src, Unit target, int flag)
    {
        if (src is null || target.Map is not { } map || target.Sc.Get(GuillotineCrossSc.WeaponBlocking) is not { } sce) return false;
        if ((flag & (0x10 | 0x01)) == 0 || map.Random.Next(100) >= sce.Val2) return false;
        UnitSkill.NoDamage(map, target, src, GC_WEAPONBLOCKING, sce.Val1);
        StatusChange.ScStart1(map, src, target, GuillotineCrossSc.WeaponBlockOn, 100, src.Id, UnitSkill.Time2(map, GC_WEAPONBLOCKING, sce.Val1));
        return true;
    }

    /// <summary>skill_attack: SC_HALLUCINATIONWALK makes magic miss (val3 %).</summary>
    public static bool DodgesMagic(MapInstance map, Unit target) =>
        target.Sc.Get(GuillotineCrossSc.HallucinationWalk) is { } hw && map.Random.Next(100) < hw.Val3;
}
