// Shadow Cross (SHC_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/thief/skill_factory_thief.cpp:261-280 (SHC_ENCHANTING_SHADOW, SHC_POTENT_VENOM and SHC_SHADOW_EXCEED are
//     plain StatusSkillImpl);
//   thief/crossslash.cpp, dancingknife.cpp, eternalslash.cpp, fatalshadowcrow.cpp, impactcrater.cpp, savageimpact.cpp,
//     shadowstab.cpp (ratios, casts, jumps);
//   src/map/status.cpp:4523-4524 and 4534-4541 (SHC_SHADOW_SENSE FLEE and CRIT), 12860-12866 (SC_DANCING_KNIFE and
//     SC_POTENT_VENOM values), 15138-15144 (SC_DANCING_KNIFE: a splash around the caster every 300 ms);
//   src/map/battle.cpp:2701-2702 (battle_range_type: Savage Impact and Fatal Shadow Crow are melee), 3091-3104
//     (is_attack_critical: half the crit rate; Impact Crater only crits with a katar), 5597-5598 (SC_POTENT_VENOM RES
//     pierce, in CardinalSkills.IgnoreRes).
// SC_SHADOW_WEAPON's Shadow Scars: skill.cpp:1300-1308 (the chance on a hit), unit.cpp:4225-4275 (unit_shadowscar_timer,
// unit_addshadowscar: one timer per scar, at most MAX_SHADOW_SCAR 100), clif.cpp:1568-1580 (clif_enchantingshadow_spirit)
// and battle.cpp:1814-1815 (+3 % damage taken per scar). A scar's timer runs on the map where it was made; if the unit has
// left that map when it runs out, the scar is dropped without touching the unit (map actors never reach into other maps).
// The unit_skilluse rule that Shadow Stab and Savage Impact keep cloaking
// (unit.cpp:2544-2549) has no counterpart because ro_server does not end cloaking on a skill use; the skills end it
// themselves as their files do.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Shadow Cross status change ids (enum sc_type at commit 1c33058).</summary>
public static class ShadowCrossSc
{
    public const int ShadowExceed = 814, DancingKnife = 815, PotentVenom = 816, ShadowScar = 817, ESlashCount = 818, ShadowWeapon = 819;
}

public static class ShadowCrossSkills
{
    public const int SHC_SHADOW_EXCEED = 5285, SHC_DANCING_KNIFE = 5286, SHC_SAVAGE_IMPACT = 5287, SHC_SHADOW_SENSE = 5288,
        SHC_ETERNAL_SLASH = 5289, SHC_POTENT_VENOM = 5290, SHC_SHADOW_STAB = 5291, SHC_IMPACT_CRATER = 5292,
        SHC_ENCHANTING_SHADOW = 5293, SHC_FATAL_SHADOW_CROW = 5294, SHC_CROSS_SLASH = 6511;
    private const int ScCloaking = 25, ScDarkCrow = 558;
    private const int ASC_BREAKER = 379;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(SHC_SHADOW_EXCEED));
        add(new StatusSkillImpl(SHC_POTENT_VENOM));
        add(new StatusSkillImpl(SHC_ENCHANTING_SHADOW));
        add(new DancingKnife());
        add(new SavageImpact());
        add(new EternalSlash());
        add(new ShadowStab());
        add(new ImpactCrater());
        add(new FatalShadowCrow());
        add(new CrossSlash());
    }

    private static bool Exceed(BattleUnit src) => src.Unit?.Sc.Has(ShadowCrossSc.ShadowExceed) == true;
    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);

    // ---- Shadow Scars ----

    /// <summary>MAX_SHADOW_SCAR (unit.cpp:43-45).</summary>
    public const int MaxShadowScar = 100;

    /// <summary>ud->shadow_scar_timer: the running scar timers of each unit.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Unit, List<TimerHandle>> ScarTimers = new();

    /// <summary>ud->shadow_scar_timer.size().</summary>
    public static int ScarCount(Unit bl) => ScarTimers.TryGetValue(bl, out var l) ? l.Count : 0;

    /// <summary>skill_additional_effect (skill.cpp:1300-1308): under SC_SHADOW_WEAPON a hit has val1 % to leave a Shadow Scar
    /// for SHC_ENCHANTING_SHADOW's Duration2. Runs with the item effects: players only, also when the hit was blocked.</summary>
    public static void EnchantingShadowOnHit(MapInstance map, Player sd, Unit bl, int skillId)
    {
        if (skillId is WhitesmithSkills.WS_CARTTERMINATION or SkillIds.AM_DEMONSTRATION or SkillIds.CR_REFLECTSHIELD or 8205 /* MS_REFLECTSHIELD */
            or GeneticSkills.GN_HELLS_PLANT_ATK) return;
        if (sd.Sc.Get(ShadowCrossSc.ShadowWeapon) is not { } sce) return;
        if (map.Random.Next(100) >= sce.Val1) return; // rnd_chance(val1, 100)
        AddShadowScar(map, bl, UnitSkill.Time2(map, SHC_ENCHANTING_SHADOW, sce.Val1));
    }

    /// <summary>unit_addshadowscar (unit.cpp:4258-4275): one more scar for interval ms; SC_SHADOW_SCAR val1 counts them.</summary>
    public static void AddShadowScar(MapInstance map, Unit bl, int interval)
    {
        var timers = ScarTimers.GetOrCreateValue(bl);
        if (timers.Count >= MaxShadowScar) return; // ShowWarning: the maximum amount of Shadow Scars
        TimerHandle? h = null;
        h = map.Actor.AddTimer(map.Now + interval, _ => ShadowScarTimer(map, bl, h!));
        timers.Add(h);
        if (bl.Sc.Get(ShadowCrossSc.ShadowScar) is { } scar) scar.Val1 = timers.Count;
        else StatusChange.ScStart1(map, bl, bl, ShadowCrossSc.ShadowScar, 100, 1, -1); // INFINITE_TICK
        // clif_enchantingshadow_spirit: ZC_TARGET_SPIRITS with the scar count, to the area
        map.SendArea(bl.X, bl.Y, new Protocol.ZcTargetSpirits { Gid = (uint)bl.Id, UnknownVal = 0, Amount = (ushort)timers.Count });
    }

    /// <summary>unit_shadowscar_timer (unit.cpp:4225-4250): drop the scar; the status ends with the last one. val1 is not
    /// lowered and nothing is sent, as in rathena.</summary>
    private static void ShadowScarTimer(MapInstance map, Unit bl, TimerHandle h)
    {
        if (!ScarTimers.TryGetValue(bl, out var timers)) return;
        timers.Remove(h);
        if (timers.Count == 0 && bl.Map == map) StatusChange.End(map, bl, ShadowCrossSc.ShadowScar);
    }

    /// <summary>The time each scar had left when its unit left the map, restarted on the next map (OnEnterMap).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Unit, List<long>> ScarCarried = new();

    /// <summary>The scar timers belong to the map's actor, but rathena's run on the global timer and keep counting across a
    /// map change (unit_shadowscar_timer, unit.cpp:4225-4250; SC_SHADOW_SCAR has no RemoveOnChangeMap in db/re/status.yml):
    /// keep the time each scar has left when the unit leaves the map.</summary>
    public static void OnLeaveMap(MapInstance map, Unit bl)
    {
        if (!ScarTimers.TryGetValue(bl, out var timers) || timers.Count == 0) return;
        var carried = ScarCarried.GetOrCreateValue(bl);
        foreach (var t in timers)
        {
            t.Cancel();
            carried.Add(Math.Max(1, t.Due - map.Now));
        }
        timers.Clear();
    }

    /// <summary>On entering a map: the carried scars run out on this map's actor; SC_SHADOW_SCAR ends with the last one.
    /// Nothing is sent, as rathena sends ZC_TARGET_SPIRITS only when a scar is added (clif.cpp:1570, unit.cpp:4275).</summary>
    public static void OnEnterMap(MapInstance map, Unit bl)
    {
        if (!ScarCarried.TryGetValue(bl, out var carried) || carried.Count == 0) return;
        var timers = ScarTimers.GetOrCreateValue(bl);
        foreach (var left in carried)
        {
            TimerHandle? h = null;
            h = map.Actor.AddTimer(map.Now + left, _ => ShadowScarTimer(map, bl, h!));
            timers.Add(h);
        }
        carried.Clear();
    }

    /// <summary>battle_calc_damage on the target (battle.cpp:1814-1815): +3 % a scar.</summary>
    public static long TargetDamage(Unit target, long damage) =>
        target.Sc.Get(ShadowCrossSc.ShadowScar) is { } scar ? damage + damage * (3 * scar.Val1) / 100 : damage;

    // ---- status ----

    /// <summary>status_change_start values (status.cpp:12860-12866).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        if (type == ShadowCrossSc.DancingKnife)
        {
            val4 = (int)(tick / 300);
            tickTime = 300;
        }
        else if (type == ShadowCrossSc.PotentVenom) val2 = 2 * val1; // RES pierce %
    }

    /// <summary>status_change_timer SC_DANCING_KNIFE (status.cpp:15138-15144).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != ShadowCrossSc.DancingKnife) return null;
        if (--e.Val4 < 0) return 0;
        UnitSkill.CastEndNoDamageId(map, bl, bl, SHC_DANCING_KNIFE, e.Val1, now, 1);
        return 300;
    }

    /// <summary>SHC_SHADOW_SENSE in status_calc_pc (status.cpp:4523-4524, 4534-4541).</summary>
    public static void CalcPlayer(Player p, StatusData s)
    {
        if (SkillTree.Check(p, SHC_SHADOW_SENSE) is not (var lv and > 0)) return;
        s.Flee += 10 * lv;
        if (p.Status.Weapon is WDagger or WDoubleDd or WDoubleDs or WDoubleDa) s.Cri += 100 + 40 * lv;
        else if (p.Status.Weapon == WKatar) s.Cri += 50 + 20 * lv;
    }

    /// <summary>is_attack_critical's per-skill rule (battle.cpp:3091-3104): the crit rate after it, or null for no crit.
    /// Also covers GC_CROSSIMPACT and ASC_BREAKER, which share the case.</summary>
    public static int? Critical(int skillId, Player? sd, int cri) => skillId switch
    {
        ASC_BREAKER or GuillotineCrossSkills.GC_CROSSIMPACT or SHC_SAVAGE_IMPACT or SHC_ETERNAL_SLASH or SHC_CROSS_SLASH => cri / 2,
        SHC_IMPACT_CRATER => sd is null || sd.Status.Weapon != WKatar ? null : cri / 2,
        _ => cri,
    };

    /// <summary>battle_range_type (battle.cpp:2701-2702).</summary>
    public static bool ShortRange(int skillId) => skillId is SHC_SAVAGE_IMPACT or SHC_FATAL_SHADOW_CROW;

    /// <summary>The jump of Savage Impact / Fatal Shadow Crow: one cell next to the target, on the caster's side.</summary>
    private static void Jump(MapInstance map, Unit src, Unit target, int skillId, int lv)
    {
        var dir = (int)Dir.NorthEast; // up-right when src is on the target's cell
        if (target.X != src.X || target.Y != src.Y) dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
        if (Knockback.CheckUnitMovePos(map, 5, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], false, true))
            Knockback.Blown(map, src); // clif_blown
        UnitSkill.NoDamage(map, src, target, skillId, lv);
    }

    // ---- skills ----

    /// <summary>SHC_DANCING_KNIFE (dancingknife.cpp): the status on the caster; each tick hits everything around it.</summary>
    public sealed class DancingKnife() : SplashSkillImpl(SHC_DANCING_KNIFE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                SkillAttack.AreaTemp[1] = 0;
                var f = flag | SkillFlag.BctEnemy | SkillFlag.Level | SkillFlag.Splash;
                SkillAttack.ForEachInRange(map, target, SplashSearchSize(map.Data!.Skills.Get(SkillId)!, lv), src, f,
                    bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), true);
                return;
            }
            var ok = StatusChange.ScStart1(map, src, target, ShadowCrossSc.DancingKnife, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv + 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>SHC_SAVAGE_IMPACT (savageimpact.cpp): jump next to the target; from Cloaking Exceed it hits twice more.</summary>
    public sealed class SavageImpact() : SplashSkillImpl(SHC_SAVAGE_IMPACT)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            if (src.Sc.Has(GuillotineCrossSc.CloakingExceed))
            {
                SkillAttack.AreaTemp[0] = 2;
                StatusChange.End(map, src, GuillotineCrossSc.CloakingExceed);
            }
            Jump(map, src, target, SkillId, lv);
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => d.Div += d.MiscFlag;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 130 * lv + 5 * src.Status.Pow;
            if (Exceed(src)) ratio += 30 * lv + 2 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>SHC_ETERNAL_SLASH (eternalslash.cpp): each use raises SC_E_SLASH_COUNT (up to 5), the hit count.</summary>
    public sealed class EternalSlash() : WeaponSkillImpl(SHC_ETERNAL_SLASH)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var count = src.Sc.Get(ShadowCrossSc.ESlashCount) is { } c ? Math.Min(5, 1 + c.Val1) : 1;
            StatusChange.ScStart1(map, src, src, ShadowCrossSc.ESlashCount, 100, count, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit?.Sc.Get(ShadowCrossSc.ESlashCount) is { } c) d.Div = c.Val1;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 * lv + 2 * src.Status.Pow;
            if (Exceed(src)) ratio += 120 * lv + src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>SHC_SHADOW_STAB (shadowstab.cpp): ends cloaking, then a weapon hit.</summary>
    public sealed class ShadowStab() : WeaponSkillImpl(SHC_SHADOW_STAB)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.End(map, src, ScCloaking);
            StatusChange.End(map, src, GuillotineCrossSc.CloakingExceed);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 650 * lv + 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>SHC_IMPACT_CRATER (impactcrater.cpp): its status on the caster, then the splash around it.</summary>
    public sealed class ImpactCrater() : SplashSkillImpl(SHC_IMPACT_CRATER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (map.Data!.Skills.Get(SkillId)!.Sc is var sc and >= 0)
                StatusChange.ScStart1(map, src, target, sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv + 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>SHC_FATAL_SHADOW_CROW (fatalshadowcrow.cpp): jump, splash, SC_DARKCROW on each target hit.</summary>
    public sealed class FatalShadowCrow() : SplashSkillImpl(SHC_FATAL_SHADOW_CROW)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) => Jump(map, src, target, SkillId, lv);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var dc = src is Player sd ? SkillTree.Check(sd, GuillotineCrossSkills.GC_DARKCROW) : 0;
            StatusChange.ScStart1(map, src, target, ScDarkCrow, 100, Math.Max(1, dc), UnitSkill.Time(map, SkillId, lv));
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1300 * lv + 10 * src.Status.Pow;
            if (target.Race is RcDemihuman or RcDragon) ratio += 150 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>SHC_CROSS_SLASH (crossslash.cpp): its status on the caster, then the splash.</summary>
    public sealed class CrossSlash() : SplashSkillImpl(SHC_CROSS_SLASH)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (map.Data!.Skills.Get(SkillId)!.Sc is var sc and >= 0)
                StatusChange.ScStart1(map, src, src, sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 * lv + 5 * src.Status.Pow;
            if (Exceed(src)) ratio += 60 * lv + 2 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }
}
