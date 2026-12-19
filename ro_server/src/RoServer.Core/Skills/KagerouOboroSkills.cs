// Kagerou / Oboro (KO_, KG_, OB_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/ninja/skill_factory_ninja.cpp:78-171 (KO_MEIKYOUSISUI is a plain StatusSkillImpl);
//   ninja/shadowhiding.cpp, kocrossslash.cpp, soulcutter.cpp, kunaiexplosion.cpp, kunaisplash.cpp, rapidthrow.cpp,
//     swirlingpetal.cpp, makibishi.cpp, illusionshadow.cpp, illusionshock.cpp, illusiondeath.cpp, firecharm.cpp, icecharm.cpp,
//     windcharm.cpp, earthcharm.cpp, releaseninjaspell.cpp, castninjaspell.cpp, illusionbewitch.cpp, 16thnight.cpp,
//     shadowtrampling.cpp, emptyshadow.cpp, shadowwarrior.cpp, distortedcrescent.cpp, moonlightfantasy.cpp,
//     ominousmoonlight.cpp;
//   src/map/skill.cpp:8910-8933 (castbegin: Jyumonjikiri needs a weapon, the charms fail at ten of the same element, Kaihou
//     and Zenkai need charms), 9438-9445 (Zanzou's ActiveInstance), 6100-6108 (Zenkai takes the charms into the unit),
//     7461-7517 (UNT_ZENKAI_*);
//   src/map/battle.cpp:4112-4128 (KO_HAPPOKUNAI base damage), 6490-6507 (KO_MUCHANAGE misc damage), 4314-4319
//     (SC_KAGEMUSYA doubles normal attacks like TF_DOUBLE);
//   src/map/status.cpp:6797-7142 (SC_KYOUGAKU lowers every stat), 7303-7330 (SC_ZANGETSU BATK), 7464 and 7472 (SC_ZANGETSU /
//     SC_IZAYOI MATK), 11938-11946 (SC_MEIKYOUSISUI values), 12339-12360 (SC_KYOUGAKU, SC_KAGEMUSYA, SC_ZANGETSU values),
//     13950-13964 (SC_MEIKYOUSISUI and SC_KAGEMUSYA timers).
// Also (C4, 2026-12-12): SC_KYOMU's 25% failure at the end of a cast (status_check_skilluse flag 1, status.cpp:2097-2105) and
//   no reflection from its bearer (battle.cpp:5353, 6810; skill.cpp:2289, 2887); SC_KAGEHUMI blocks the IgnoreKagehumi
//   skills (status.cpp:2185, skill_block_check skill.cpp:14604-14607); SC_AKAITSUKI turns heals into damage (heal.cpp:48-49,
//   highnessheal.cpp:45-46, coluceoheal.cpp:31-32, skill.cpp:6939-6940 Sanctuary, 7346-7347 Epiclesis, status.cpp:14610-14611
//   Renovatio; Warmer is in SorcererSkills); SC_GENSOU sends half of a magic hit to an enemy around (skill.cpp:2896-2903);
//   SC_ZENKAI +200 equip ATK with a weapon of its element (RENEWAL, battle.cpp:4618-4623); AI_ZANZOU can be hit by all
//   but its master's side (battle.cpp:7932, Units/MobSummons.cs).
// Also (2026-12-15): unit_changetarget for KO_ZANZOU and KO_GENWAKU (HomunSkills.ChangeTargetAround), SC_KYOUGAKU's
// EFST_ACTIVE_MONSTER_TRANSFORM look (status.cpp:12339-12342, 13896-13899). Akaitsuki on NPC_CHEAL is in
// NpcStatusSkills; Apple of Idun (skill.cpp:7163) has no ground unit in Renewal.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Status change ids of the Kagerou / Oboro skills (enum sc_type at commit 1c33058).</summary>
public static class KagerouOboroSc
{
    public const int Meikyousisui = 529, Jyumonjikiri = 530, Kyougaku = 531, Izayoi = 532, Zenkai = 533, Kagehumi = 534, Kyomu = 535,
        Kagemusya = 536, Zangetsu = 537, Gensou = 538, Akaitsuki = 539;
    public const int Spirit = 184, SoulShadow = 725, SoulFairy = 726, SoulFalcon = 727, SoulGolem = 728;
}

public static class KagerouOboroSkills
{
    public const int KO_YAMIKUMO = 3001, KO_RIGHT = 3002, KO_LEFT = 3003, KO_JYUMONJIKIRI = 3004, KO_SETSUDAN = 3005, KO_BAKURETSU = 3006,
        KO_HAPPOKUNAI = 3007, KO_MUCHANAGE = 3008, KO_HUUMARANKA = 3009, KO_MAKIBISHI = 3010, KO_MEIKYOUSISUI = 3011, KO_ZANZOU = 3012,
        KO_KYOUGAKU = 3013, KO_JYUSATSU = 3014, KO_KAHU_ENTEN = 3015, KO_HYOUHU_HUBUKI = 3016, KO_KAZEHU_SEIRAN = 3017,
        KO_DOHU_KOUKAI = 3018, KO_KAIHOU = 3019, KO_ZENKAI = 3020, KO_GENWAKU = 3021, KO_IZAYOI = 3022, KG_KAGEHUMI = 3023,
        KG_KYOMU = 3024, KG_KAGEMUSYA = 3025, OB_ZANGETSU = 3026, OB_OBOROGENSOU = 3027, OB_OBOROGENSOU_TRANSITION_ATK = 3028,
        OB_AKAITSUKI = 3029;
    public const int MobIdZanzou = 2308; // mob.hpp MOBID_ZANZOU
    private const int ScHiding = 24, ScCloaking = 25, ScCloakingExceed = 364, ScCamouflage = 348, ScShadowForm = 448,
        ScMarionette = 126, ScHarmonize = 398, ScNewMoon = 713, ScComa = 185, ScFreezing = 311, ScDeepSleep = 400;
    private const uint MdStatusImmune = 0x4000000;
    private const int EfstKyougaku = 651, EfstActiveMonsterTransform = 665; // efst_type (status.hpp)
    private const SkillFail FailSummon = (SkillFail)19, FailSummonNone = (SkillFail)20; // USESKILL_FAIL_SUMMON(_NONE)

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(KO_MEIKYOUSISUI));
        add(new Yamikumo());
        add(new Jyumonjikiri());
        add(new Setsudan());
        add(new Bakuretsu());
        add(new Happokunai());
        add(new Muchanage());
        add(new Huumaranka());
        add(new Makibishi());
        add(new Zanzou());
        add(new Kyougaku());
        add(new Jyusatsu());
        add(new Charm(KO_KAHU_ENTEN));
        add(new Charm(KO_HYOUHU_HUBUKI));
        add(new Charm(KO_KAZEHU_SEIRAN));
        add(new Charm(KO_DOHU_KOUKAI));
        add(new Kaihou());
        add(new Zenkai());
        add(new Genwaku());
        add(new StatusWithDamage(KO_IZAYOI));
        add(new Kagehumi());
        add(new StatusWithDamage(KG_KYOMU));
        add(new StatusWithDamage(KG_KAGEMUSYA));
        add(new StatusWithDamage(OB_ZANGETSU));
        add(new StatusWithDamage(OB_OBOROGENSOU, (sd, t) => t is Mob || (Combat.Side(t).Mode & MdStatusImmune) != 0));
        add(new StatusWithDamage(OB_AKAITSUKI, (sd, t) => (Combat.Side(t).Mode & MdStatusImmune) != 0));
    }

    /// <summary>The SC_KAGEMUSYA bonus on the Kagerou / Oboro ratios: ratio * val2%.</summary>
    private static void Kagemusya(BattleUnit src, ref int ratio)
    {
        if (src.Unit?.Sc.Get(KagerouOboroSc.Kagemusya) is { } k) ratio += ratio * k.Val2 / 100;
    }

    /// <summary>A StatusSkillImpl that also shows the caster's swing (16thnight.cpp, emptyshadow.cpp, shadowwarrior.cpp,
    /// distortedcrescent.cpp, moonlightfantasy.cpp, ominousmoonlight.cpp); fails is the per-skill target refusal.</summary>
    public sealed class StatusWithDamage(int skillId, Func<Player, Unit, bool>? fails = null) : StatusSkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && fails is not null && fails(sd, target))
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, SkillId, lv, DamageType.Single);
        }
    }

    /// <summary>KO_YAMIKUMO (shadowhiding.cpp): toggles hiding; ending it costs nothing.</summary>
    public sealed class Yamikumo() : SkillImpl(KO_YAMIKUMO)
    {
        [ThreadStatic] private static bool _ended;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? ScHiding;
            if (target.Sc.Has(type))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, -1, StatusChange.End(map, target, type));
                _ended = true; // SKILL_NOCONSUME_REQ
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, -1, StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }

        public override bool SkipConsume(Unit src)
        {
            var e = _ended;
            _ended = false;
            return e;
        }
    }

    /// <summary>KO_JYUMONJIKIRI (kocrossslash.cpp): jump behind the target, then hit; more on a marked target.</summary>
    public sealed class Jyumonjikiri() : WeaponSkillImpl(KO_JYUMONJIKIRI)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) // skill.cpp:8910-8916
        {
            if (p.Status.WeaponType1 != WFist && (p.Status.WeaponType2 != WFist || !p.Status.HasShield)) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (target.Unit?.Sc.Has(KagerouOboroSc.Jyumonjikiri) == true) d.Div *= -1;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 120);
            if (target.Unit?.Sc.Has(KagerouOboroSc.Jyumonjikiri) == true) ratio += lv * src.Level;
            Kagemusya(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, KagerouOboroSc.Jyumonjikiri, 100, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            int x = dir is > 0 and < 4 ? 2 : dir > 4 ? -2 : 0;
            int y = dir is > 2 and < 6 ? 2 : dir == 7 || dir < 2 ? -2 : 0;
            if (!Knockback.MovePos(map, src, target.X + x, target.Y + y, true, true)) return;
            Knockback.Blown(map, src);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>KO_SETSUDAN (soulcutter.cpp): more on a soul-linked target, and the link ends.</summary>
    public sealed class Setsudan() : WeaponSkillImpl(KO_SETSUDAN)
    {
        private static readonly int[] Links = [KagerouOboroSc.Spirit, KagerouOboroSc.SoulGolem, KagerouOboroSc.SoulShadow,
            KagerouOboroSc.SoulFalcon, KagerouOboroSc.SoulFairy];

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100 * (lv - 1);
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (target.Unit is { } t && Links.Select(t.Sc.Get).FirstOrDefault(e => e is not null) is { } sce) ratio += 200 * sce.Val1;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            foreach (var type in Links) StatusChange.End(map, target, type);
        }
    }

    /// <summary>KO_BAKURETSU (kunaiexplosion.cpp): a splash scaled by Throwing Mastery, DEX and job level.</summary>
    public sealed class Bakuretsu() : SplashSkillImpl(KO_BAKURETSU)
    {
        protected override bool SplashHitsSkillUnits => true;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var tobidougu = src.Player is { } sd ? SkillTree.Check(sd, NinjaSkills.NJ_TOBIDOUGU) : 1;
            ratio += -100 + tobidougu * (50 + src.Status.Dex / 4) * lv * 4 / 10;
            RangerSkills.LvlDmod(src, ref ratio, 120);
            ratio += 10 * (src.Player?.Character.JobLevel ?? 1);
            Kagemusya(src, ref ratio);
        }
    }

    /// <summary>KO_HAPPOKUNAI (kunaisplash.cpp): kunai around the caster; the base damage is in battle.cpp:4112-4128.</summary>
    public sealed class Happokunai() : SplashSkillImpl(KO_HAPPOKUNAI)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
            if (SkillAttack.AreaTemp[2] == 0)
                UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, SkillId, lv, DamageType.Single);
        }
    }

    /// <summary>battle_calc_skill_base_damage KO_HAPPOKUNAI (battle.cpp:4112-4128, RENEWAL): 3 * (2 * BATK + weapon ATK + ammo ATK)
    /// * (lv + 5) / 5, with SC_KAGEMUSYA. Null for other skills.</summary>
    public static long? BaseDamage(BattleUnit src, int skillId, int lv)
    {
        if (skillId != KO_HAPPOKUNAI || src.Player is not { } sd) return null;
        var ammo = sd.Inventory.FirstOrDefault(i => (i.Equip & (uint)Data.EquipPos.Ammo) != 0);
        var ammoAtk = ammo is not null && sd.Map?.Data?.Items.Get(ammo.NameId) is { } d ? d.Attack : 0;
        long v = 3L * (2 * src.Status.Batk + src.Status.Rhw.Atk + ammoAtk) * (lv + 5) / 5;
        if (sd.Sc.Get(KagerouOboroSc.Kagemusya) is { } k) v += v * k.Val2 / 100;
        return v;
    }

    /// <summary>KO_MUCHANAGE (rapidthrow.cpp): a DEX / LUK roll decides whether the zeny is thrown at the area.</summary>
    public sealed class Muchanage() : SplashSkillImpl(KO_MUCHANAGE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var st = Combat.StatusOf(src);
            var i = map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 0;
            var rate = Math.Max(0, (100 - 1000 / Math.Max(1, st.Dex + st.Luk) * 5) * (lv / 2 + 5) / 10);
            SkillAttack.AreaTemp[0] = SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, SkillFlag.BctEnemy, null);
            if (map.Random.Next(100) < rate)
                SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, flag | SkillFlag.BctEnemy | 1,
                    bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, flag | SkillFlag.BctEnemy | 1));
        }
    }

    /// <summary>battle_calc_misc_attack KO_MUCHANAGE (battle.cpp:6490-6507). Null for other skills.</summary>
    public static long? MiscDamage(BattleUnit src, BattleUnit target, World.GameData data, IBattleRandom rnd, int skillId, int lv)
    {
        if (skillId != KO_MUCHANAGE) return null;
        long d = data.Skills.Get(skillId)?.Require.Zeny[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1] ?? 0;
        if (d == 0) d = 10;
        d = d / 2 + rnd.Next((int)Math.Min(d - d / 2 + 1, int.MaxValue)); // rnd_value(damage / 2, damage)
        if (src.Player is not { } sd || SkillTree.Check(sd, NinjaSkills.NJ_TOBIDOUGU) == 0) d /= 2;
        if (target.Unit is Mob { Data.Class: Data.MobClass.Boss }) d /= 2;
        return d;
    }

    /// <summary>KO_HUUMARANKA (swirlingpetal.cpp).</summary>
    public sealed class Huumaranka() : SplashSkillImpl(KO_HUUMARANKA)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 150 * lv + src.Status.Str + (src.Player is { } sd ? SkillTree.Check(sd, NinjaSkills.NJ_HUUMA) * 100 : 0);
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Kagemusya(src, ref ratio);
        }
    }

    /// <summary>KO_MAKIBISHI (makibishi.cpp): lv + 2 caltrops on random cells next to the caster.</summary>
    public sealed class Makibishi() : NinjaSkills.SelfUnit(KO_MAKIBISHI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -100 + 20 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 10 * lv, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            for (var i = 0; i < lv + 2; i++)
                SkillUnits.Place(map, src, SkillId, lv, src.X - 1 + map.Random.Next(3), src.Y - 1 + map.Random.Next(3), tick);
        }
    }

    /// <summary>KO_ZANZOU (illusionshadow.cpp): a shadow clone that draws the monsters, and the caster steps back.</summary>
    public sealed class Zanzou() : SkillImpl(KO_ZANZOU)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) // skill.cpp:9438-9445
        {
            var (all, ofClass) = MobSummons.Count(map, p.Id, MobIdZanzou, SkillId);
            if (ofClass < (map.Data!.Skills.Get(SkillId)?.GetMaxCount(lv) ?? 1) && ofClass == all) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player) return;
            if (ShadowClone(map, src, SkillId, lv) is not { } clone) return;
            HomunSkills.ChangeTargetAround(map, src, clone, monstersOnly: true); // the monsters on the caster turn to the clone (illusionshadow.cpp:28)
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Knockback.Blown(map, src, target, map.Data!.Skills.Get(SkillId)?.GetBlewCount(lv) ?? 0, (int)target.Dir, BlownFlag.None);
        }
    }

    /// <summary>The Zanzou shadow clone (MOBID_ZANZOU, AI_ZANZOU) on the caster's cell for the skill's duration; the Shinkiro /
    /// Shiranui skills use it too.</summary>
    public static Mob? ShadowClone(MapInstance map, Unit src, int skillId, int lv) =>
        MobSummons.Summon(map, src, src.X, src.Y, MobIdZanzou, MobAiType.Zanzou, UnitSkill.Time(map, skillId, lv), skillId, lv);

    /// <summary>KO_KYOUGAKU (illusionshock.cpp): players only, by the target's INT.</summary>
    public sealed class Kyougaku() : StatusSkillImpl(KO_KYOUGAKU)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player && !target.Sc.Has(KagerouOboroSc.Kyougaku) && map.Random.Next(100) < Combat.StatusOf(target).Int / 2)
                base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>KO_JYUSATSU (illusiondeath.cpp): curse, a share of the HP and maybe coma, on players.</summary>
    public sealed class Jyusatsu() : SkillImpl(KO_JYUSATSU)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? Sc.Curse;
            if (target is Player && !target.Sc.Has(type)
                && map.Random.Next(100) < 45 + 5 * lv + lv * 5 - Combat.StatusOf(target).Int / 2)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv,
                    StatusChange.Start(map, src, target, type, 10000, lv, 0, 0, 0, UnitSkill.Time(map, SkillId, lv), ScStart.NoAvoid | ScStart.NoTickDef));
                var dmg = JyusatsuHpLoss(Combat.Hp(target), Combat.MaxHp(target), lv);
                if (dmg > 0) Combat.StatusDamage(map, src, target, dmg, 0);
                if (SkillHelpers.Level(target) <= SkillHelpers.Level(src))
                    StatusChange.Start(map, src, target, ScComa, 10, lv, 0, src.Id, 0, 0);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }

        /// <summary>
        /// status_percent_damage(src, target, tstatus->hp * skill_lv * 5, 0, false) (illusiondeath.cpp:24): the rate argument is
        /// an int8, so the product keeps only its low byte as a signed value. status_percent_change (status.cpp:1911-1923) then
        /// takes: &gt; 99 all of the HP, 1-99 that % of the HP, &lt; -99 the max HP, -1 to -99 that % of the max HP, 0 nothing,
        /// and never more than HP - 1 (flag 2).
        /// </summary>
        public static long JyusatsuHpLoss(long hp, long maxHp, int lv)
        {
            int rate = unchecked((sbyte)(uint)(hp * lv * 5));
            long loss = rate > 99 ? hp : rate > 0 ? ApplyRate(hp, rate) : rate < -99 ? maxHp : rate < 0 ? ApplyRate(maxHp, -rate) : 0;
            if (rate != 0 && loss == 0) loss = 1;
            if (loss >= hp) loss = hp - 1; // Must not kill target.
            return Math.Max(loss, 0);
        }

        private static long ApplyRate(long val, int rate) => rate == 100 ? val : val > 100000 ? val / 100 * rate : val * rate / 100; // utils.hpp apply_rate
    }

    /// <summary>The four charms (firecharm.cpp, icecharm.cpp, windcharm.cpp, earthcharm.cpp).</summary>
    public sealed class Charm(int skillId) : SkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (SpiritCharms.Type(p) != map.Data!.Skills.Get(SkillId)?.GetElement(lv) || SpiritCharms.Count(p) < SpiritCharms.Max) return true;
            UnitSkill.Fail(p, SkillId, FailSummon);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SpiritCharms.Add(map, sd, UnitSkill.Time(map, SkillId, lv), SpiritCharms.Max, map.Data!.Skills.Get(SkillId)?.GetElement(lv) ?? 0);
        }
    }

    private static bool NeedCharms(Player p, int skillId)
    {
        if (SpiritCharms.Count(p) > 0) return true;
        UnitSkill.Fail(p, skillId, FailSummonNone);
        return false;
    }

    /// <summary>KO_KAIHOU (releaseninjaspell.cpp): every charm becomes a BF_MAGIC hit of their element.</summary>
    public sealed class Kaihou() : SkillImpl(KO_KAIHOU)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedCharms(p, SkillId);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (SpiritCharms.Count(src.Unit) is var n and > 0)
            {
                ratio += -100 + 200 * n;
                RangerSkills.LvlDmod(src, ref ratio, 100);
            }
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
            if (src is Player sd) SpiritCharms.Del(map, sd, SpiritCharms.Count(sd), SpiritCharms.Type(sd)); // the charms are spent
        }
    }

    /// <summary>KO_ZENKAI (castninjaspell.cpp): the charms go into a field of their element (skill.cpp:6100-6108).</summary>
    public sealed class Zenkai() : SkillImpl(KO_ZENKAI)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedCharms(p, SkillId);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            int count = SpiritCharms.Count(src), type = SpiritCharms.Type(src);
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is not { } g || src is not Player sd || count == 0) return;
            g.Val1 = count;
            g.Val2 = type;
            g.Limit = 6000L * count;
            SpiritCharms.Del(map, sd, count, type);
        }
    }

    /// <summary>UNT_ZENKAI_* (skill.cpp:7461-7517): enemies may get the element's ailment, others SC_ZENKAI.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != KO_ZENKAI) return false;
        if (!hit()) return true;
        var time2 = UnitSkill.Time2(map, g.SkillId, g.SkillLv);
        var rate = g.Val1 * 5;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) > 0)
        {
            switch (g.Val2)
            {
                case SpiritCharms.TypeWater:
                    StatusChange.ScStart1(map, ss, bl, map.Random.Next(2) == 0 ? Sc.Freeze : ScFreezing, rate, g.SkillLv, time2);
                    break;
                case SpiritCharms.TypeLand:
                    if (map.Random.Next(2) == 0)
                        StatusChange.Start(map, ss, bl, Sc.StoneWait, 100 * rate, g.SkillLv, ss.Id, 0, 0, time2);
                    else StatusChange.ScStart2(map, ss, bl, Sc.Poison, rate, g.SkillLv, ss.Id, time2);
                    break;
                case SpiritCharms.TypeFire:
                    StatusChange.ScStart4(map, ss, bl, Sc.Burning, rate, g.SkillLv, 1000, ss.Id, 0, time2);
                    break;
                case SpiritCharms.TypeWind:
                    StatusChange.ScStart1(map, ss, bl, map.Random.Next(3) switch { 0 => Sc.Sleep, 1 => Sc.Silence, _ => ScDeepSleep }, rate, g.SkillLv, time2);
                    break;
            }
        }
        else StatusChange.ScStart2(map, ss, bl, KagerouOboroSc.Zenkai, 100, g.Val1, g.Val2, time2);
        return true;
    }

    /// <summary>KO_GENWAKU (illusionbewitch.cpp): swap places with the target; both get confused.</summary>
    public sealed class Genwaku() : SkillImpl(KO_GENWAKU)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not (Player or Mob) || !SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy)) return;
            const uint mdIgnoreAll = 0x80000 | 0x100000 | 0x200000 | 0x400000; // MD_IGNOREMELEE|MAGIC|RANGED|MISC
            if ((Combat.Side(target).Mode & mdIgnoreAll) != 0) return;
            int x = src.X, y = src.Y;
            if (src is Player sd && map.Random.Next(100) > 45 + 5 * lv - Combat.StatusOf(target).Int / 10)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.Start(map, src, src, Sc.Confusion, 2500, lv, 0, 0, 0, time, ScStart.NoRateDef);
            StatusChange.Start(map, src, target, Sc.Confusion, 7500, lv, 0, 0, 0, time, ScStart.NoRateDef);
            if (!Knockback.CheckUnitMovePos(map, 5, src, target.X, target.Y, false, false)) return;
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            Knockback.Blown(map, src);
            if (target is Mob m && (m.Mode & Data.MobMode.KnockbackImmune) != 0) return; // unit_blown_immune
            Knockback.MovePos(map, target, x, y, false, false);
            if (target is Player tsd && Sitting.IsSitting(tsd)) Sitting.NotifySit(map, tsd); // avoid sitting sync problem (illusionbewitch.cpp:40-41)
            Knockback.Blown(map, target);
            HomunSkills.ChangeTargetAround(map, src, target, monstersOnly: false); // whoever was on the caster turns to the target (illusionbewitch.cpp:43)
        }
    }

    /// <summary>KG_KAGEHUMI (shadowtrampling.cpp): hidden players around are revealed and pinned.</summary>
    public sealed class Kagehumi() : SkillImpl(KG_KAGEHUMI)
    {
        private static readonly int[] Reveals = [ScHiding, ScCloaking, ScCloakingExceed, ScCamouflage, ScNewMoon];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                if (target is not Player) return;
                var sc = target.Sc;
                if (!StatusChange.IsHiding(target) && !Reveals.Any(sc.Has) && !sc.Has(ScShadowForm) && !sc.Has(ScMarionette) && !sc.Has(ScHarmonize))
                    return;
                foreach (var t in Reveals) StatusChange.End(map, target, t);
                if (sc.Get(ScShadowForm) is { } sf && map.Random.Next(100) < 100 - sf.Val1 * 10) StatusChange.End(map, target, ScShadowForm);
                StatusChange.End(map, target, ScMarionette);
                StatusChange.End(map, target, ScHarmonize);
                StatusChange.ScStart1(map, src, target, KagerouOboroSc.Kagehumi, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            var splash = map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 0;
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, splash, src, f, bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f), hidden: true);
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, SkillId, lv, DamageType.Single);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    // ---- status ----

    /// <summary>status_check_skilluse flag 1 (after the cast time): SC_KYOMU fails a skill 25% of the time, not for
    /// MD_STATUSIMMUNE units (status.cpp:2097-2105). True = it failed (the player was told).</summary>
    public static bool KyomuFails(MapInstance map, Unit src, int skillId)
    {
        if (src.Sc.Empty || !src.Sc.Has(KagerouOboroSc.Kyomu) || (Combat.Side(src).Mode & MdStatusImmune) != 0) return false;
        if (map.Random.Next(100) >= 25) return false;
        if (src is Player sd) UnitSkill.Fail(sd, skillId);
        return true;
    }

    /// <summary>battle_calc_return_damage / battle_do_reflect: a target under SC_KYOMU reflects nothing (battle.cpp:5353, 6810).</summary>
    public static bool NoReflect(Unit target) => !target.Sc.Empty && target.Sc.Has(KagerouOboroSc.Kyomu);

    /// <summary>status_check_skilluse: SC_KAGEHUMI blocks the IgnoreKagehumi skills, not item-cast ones (status.cpp:2170-2185,
    /// skill_block_check skill.cpp:14604-14607).</summary>
    public static bool KagehumiBlocks(Unit src, Data.SkillData s)
    {
        if (src.Sc.Empty || !src.Sc.Has(KagerouOboroSc.Kagehumi)) return false;
        if (src is Player p && p.SkillState.SkillItem == s.Id) return false;
        return s.Inf2.Contains("IgnoreKagehumi");
    }

    /// <summary>The heals that SC_AKAITSUKI turns into damage: heal = ~heal + 1 (heal.cpp:48-49 and the others above).</summary>
    public static int Akaitsuki(Unit target, int heal) => heal != 0 && !target.Sc.Empty && target.Sc.Has(KagerouOboroSc.Akaitsuki) ? -heal : heal;

    /// <summary>skill_attack: under SC_GENSOU a magic hit sends half of its damage to a random enemy within 2 cells of the
    /// target (battle_getenemyarea, at most 30 looked at) as OB_OBOROGENSOU_TRANSITION_ATK; the target keeps the other half
    /// (skill.cpp:2896-2903).</summary>
    public static long Gensou(MapInstance map, Unit src, Unit bl, long damage, int div, long tick)
    {
        if (damage == 0 || bl.Sc.Empty || !bl.Sc.Has(KagerouOboroSc.Gensou)) return damage;
        var list = new List<Unit>();
        foreach (var u in map.ForRange(bl.X, bl.Y, 2))
        {
            if (list.Count >= 30) break; // MAX_ENEMY_SEARCH_COUNT
            if (u == bl || u.IsDead || Math.Abs(u.X - bl.X) > 2 || Math.Abs(u.Y - bl.Y) > 2) continue;
            if (u is Player or Mob or Companion && SkillAttack.CheckTarget(bl, u, SkillFlag.BctEnemy)) list.Add(u);
        }
        if (list.Count == 0) return damage;
        var nbl = list[map.Random.Next(list.Count)];
        damage /= 2;
        UnitSkill.Damage(map, bl, nbl, tick, Combat.StatusOf(src).Amotion, 0, damage, div, OB_OBOROGENSOU_TRANSITION_ATK, -1, DamageType.Single);
        Combat.StatusDamage(map, bl, nbl, damage, 0); // battle_fix_damage
        return damage;
    }

    /// <summary>battle_attack_sc_bonus: SC_ZENKAI +200 equip ATK when the weapon is of its element (RENEWAL, battle.cpp:4618-4623).</summary>
    public static int ZenkaiAtk(Unit? src, int weaponElement) =>
        src is not null && !src.Sc.Empty && src.Sc.Get(KagerouOboroSc.Zenkai) is { } z && z.Val2 == weaponElement ? 200 : 0;

    /// <summary>status_change_start values (status.cpp:11941-11946, 12339-12360).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case KagerouOboroSc.Meikyousisui:
                val2 = val1 * 2; // % HP each second
                val3 = val1; // % SP each second
                val4 = (int)Math.Max(1, tick / 1000);
                tickTime = 1000;
                break;
            case KagerouOboroSc.Kyougaku:
                val2 = 2 * val1 + (val1 > 0 ? map.Random.Next(val1) : 0);
                StatusChange.Icon(map, bl, EfstActiveMonsterTransform, true, 0, 1002, 0, 0); // the Poring look (status.cpp:12339-12342)
                break;
            case KagerouOboroSc.Kagemusya:
                val2 = 20; // damage bonus
                val3 = val1 * 2;
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
            case KagerouOboroSc.Zangetsu:
            {
                var lv = SkillHelpers.Level(bl);
                if (Combat.Hp(bl) % 2 == 0) val2 = lv / 3 + 20 * val1;
                else val2 -= lv / 3 + 30 * val1;
                var sp = bl is Player p ? p.Character.Sp : 0;
                if (sp % 2 == 0) val3 = lv / 3 + 20 * val1;
                else val3 -= lv / 3 + 30 * val1;
                break;
            }
        }
    }

    /// <summary>status_change_end (status.cpp:13896-13899): SC_KYOUGAKU takes off its icon and the monster look.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != KagerouOboroSc.Kyougaku) return;
        StatusChange.Icon(map, bl, EfstKyougaku, false, 0, 0, 0, 0); // avoid client crash
        StatusChange.Icon(map, bl, EfstActiveMonsterTransform, false, 0, 0, 0, 0);
    }

    /// <summary>status_change_timer: SC_MEIKYOUSISUI heals, SC_KAGEMUSYA costs 1 SP a second (status.cpp:13950-13964).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case KagerouOboroSc.Meikyousisui:
                if (--e.Val4 < 0) return 0;
                var st = Combat.StatusOf(bl);
                SkillHelpers.Heal(map, bl, st.MaxHp * e.Val2 / 100, st.MaxSp * e.Val3 / 100);
                return 1000;
            case KagerouOboroSc.Kagemusya:
                if (--e.Val4 < 0) return 0;
                if (bl is Player p && p.Character.Sp < 1) return 0; // status_charge fails
                SkillHelpers.Heal(map, bl, 0, -1);
                return 1000;
        }
        return null;
    }

    /// <summary>SC_KYOUGAKU lowers every stat (status.cpp:6797-7142).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(KagerouOboroSc.Kyougaku) is not { } k) return;
        s.Str -= k.Val2; s.Agi -= k.Val2; s.Vit -= k.Val2; s.Int -= k.Val2; s.Dex -= k.Val2; s.Luk -= k.Val2;
    }

    /// <summary>status_calc_batk: SC_ZANGETSU (status.cpp:7316-7317).</summary>
    public static int Batk(StatusChanges sc) => sc.Get(KagerouOboroSc.Zangetsu)?.Val2 ?? 0;

    /// <summary>status_calc_matk: SC_ZANGETSU and SC_IZAYOI (status.cpp:7464, 7472).</summary>
    public static int Matk(StatusChanges sc) => (sc.Get(KagerouOboroSc.Zangetsu)?.Val3 ?? 0) + 25 * (sc.Get(KagerouOboroSc.Izayoi)?.Val1 ?? 0);

    /// <summary>battle_calc_multi_attack: SC_KAGEMUSYA doubles a normal attack val1 * 10% of the time (battle.cpp:4314-4330).</summary>
    public static int Double(MapInstance map, Player sd, IBattleRandom rnd)
    {
        if (sd.Sc.Get(KagerouOboroSc.Kagemusya) is not { } k || sd.Status.WeaponType1 == WFist) return 0;
        if (rnd.Next(100) >= k.Val1 * 10) return 0;
        return map.Data!.Skills.Get(SkillIds.TF_DOUBLE)?.GetNum(Math.Max(1, SkillTree.Check(sd, SkillIds.TF_DOUBLE))) ?? 2;
    }

    /// <summary>battle_status_block_damage: SC_MEIKYOUSISUI avoids 40% of hits (battle.cpp:1586-1589).</summary>
    public static bool Block(MapInstance map, Unit target) =>
        target.Sc.Has(KagerouOboroSc.Meikyousisui) && map.Random.Next(100) < 40;
}
