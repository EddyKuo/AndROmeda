// Rebellion (RL_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/gunslinger/skill_factory_gunslinger.cpp:135-176 (RL_E_CHAIN, RL_HEAT_BARREL and RL_P_ALTER are status
//     skills); banishingbuster.cpp: calculateSkillRatio 1000 + 200 * lv with RE_LVL_DMOD(100); applyAdditionalEffects ends
//     up to lv statuses of the target in status_db order (skipping NoBanishingBuster, songs inside their area, Assumptio on
//     monsters), fails on Soul Linkers or when rnd() % 100 >= 50 + 5 * lv, and clears BSF_REM_ON_BANISHING_BUSTER bonus
//     scripts (banishingbuster.cpp:82-85);
//   gunslinger/richscoin.cpp, massspiral.cpp, bindtrap.cpp, flicker.cpp, shatterstorm.cpp, quickdrawshot.cpp,
//     crimsonmarker.cpp, firedance.cpp, howlingmine.cpp, fallenangel.cpp, roundtrip.cpp, dragontail.cpp, firerain.cpp,
//     antimaterialblast.cpp, slugshot.cpp, hammerofgod.cpp (ratios, casts and effects);
//   src/map/skill.cpp:3933-3939 (a Fire Rain wave puts its unit), 7519-7530 (UNT_B_TRAP and UNT_FIRE_RAIN);
//   src/map/status.cpp:10530-10541 (SC_C_MARKER only one marker per target), 12563-12605 (Rebellion status values),
//     7571-7572 (SC_HEAT_BARREL HIT), 7661-7662 (SC_C_MARKER FLEE), 8124-8125 (SC_B_TRAP speed), 14920-14935 (SC_C_MARKER
//     timer), 13325 / 14600-14615 (SC_C_MARKER end frees the caster's slot).
// status_isimmune (status.cpp:9285-9301): SC_HERMODE, SC_DEADLY_DEFEASANCE, bNoMagicDamage >= gtb_sc_immunity.
// Also (C4, 2026-12-12): the Crimson Marker mini-map packet ZC_C_MARKERINFO (clif_crimson_marker, clif.cpp:20527-20550;
//   sent on start, status.cpp:13325-13330, every second, 14980-14987, and on removal, 13940-13952); the Round Trip
//   follow-up hit when the target is not pushed all the way (skill.cpp:2663-2666); Fire Rain removing the
//   UF_REMOVEDBYFIRERAIN units of a wave's area at 15 + 5 lv % (skill.cpp:3933-3939, skill_cell_overlap 11305-11316);
//   SC_HEAT_BARREL's ATK rate (battle.cpp:4650-4653), fixed cast rate (skill.cpp:10349-10350) and fixed ASPD
//   (status.cpp:8389-8390); SC_P_ALTER's barrier (battle.cpp:1380-1389); SC_ANTI_M_BLAST's neutral damage taken
//   (RENEWAL, battle.cpp:678-684). The Silver Bullet requirement of RL_P_ALTER is in MechanicSkills.CheckEquipment
//   (skill.cpp:9176-9189).
// The extra ammo of skill.cpp:9512-9516 is in Ammo.CheckSkill; SC_P_ALTER ending on an ammo change (pc.cpp:12491-12493)
// is in InventoryOps.Unequip.
// SC_H_MINE's dropped mine: status.cpp:13954-13975 (TimedOut).
using RoServer.Core.Items;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>Status change ids of the Rebellion skills (enum sc_type at commit 1c33058).</summary>
public static class RebellionSc
{
    public const int HeatBarrel = 572, PAlter = 574, EChain = 575, CMarker = 576, AntiMBlast = 577, BTrap = 578, HMine = 579,
        QdShotReady = 580, FallenAngel = 684;
}

public static class RebellionSkills
{
    public const int RL_RICHS_COIN = 2552, RL_MASS_SPIRAL = 2553, RL_BANISHING_BUSTER = 2554, RL_B_TRAP = 2555, RL_FLICKER = 2556,
        RL_S_STORM = 2557, RL_E_CHAIN = 2558, RL_QD_SHOT = 2559, RL_C_MARKER = 2560, RL_FIREDANCE = 2561, RL_H_MINE = 2562,
        RL_P_ALTER = 2563, RL_FALLEN_ANGEL = 2564, RL_R_TRIP = 2565, RL_D_TAIL = 2566, RL_FIRE_RAIN = 2567, RL_HEAT_BARREL = 2568,
        RL_AM_BLAST = 2569, RL_SLUGSHOT = 2570, RL_HAMMER_OF_GOD = 2571, RL_R_TRIP_PLUSATK = 2572;

    private const int ScHermode = 158, ScDeadlyDefeasance = 791;

    public static void Register(Action<SkillImpl> add)
    {
        add(new BanishingBuster());
        add(new GunslingerSkills.Coins(RL_RICHS_COIN));
        add(new Plain(RL_MASS_SPIRAL, (_, _, lv) => -100 + 200 * lv,
            (map, src, t, lv) => StatusChange.ScStart2(map, src, t, Sc.Bleeding, 30 + 10 * lv, lv, src.Id, UnitSkill.Time(map, RL_MASS_SPIRAL, lv))));
        add(new BindTrap());
        add(new Flicker());
        add(new ShatterStorm());
        add(new StatusSkillImpl(RL_E_CHAIN));
        add(new QdShot());
        add(new CrimsonMarker());
        add(new SelfSplash(RL_FIREDANCE, (src, lv) =>
            100 + 100 * lv + (src.Player is { } sd ? SkillTree.Check(sd, GunslingerSkills.GS_DESPERADO) * 20 : 0)));
        add(new HowlingMine());
        add(new StatusSkillImpl(RL_P_ALTER));
        add(new FallenAngel());
        add(new RoundTrip());
        add(new DragonTail());
        add(new FireRain());
        add(new StatusSkillImpl(RL_HEAT_BARREL));
        add(new Plain(RL_AM_BLAST, (_, _, lv) => -100 + 3500 + 300 * lv,
            (map, src, t, lv) => StatusChange.ScStart1(map, src, t, RebellionSc.AntiMBlast, 20 + 10 * lv, lv, UnitSkill.Time2(map, RL_AM_BLAST, lv))));
        add(new SlugShot());
        add(new HammerOfGod());
        add(new Plain(RL_R_TRIP_PLUSATK, (_, _, lv) => -100 + 300 + 300 * lv, null));
    }

    /// <summary>status_isimmune (status.cpp:9285-9301): 100 under SC_HERMODE, 0 under SC_DEADLY_DEFEASANCE, else a
    /// player's bNoMagicDamage when it reaches gtb_sc_immunity.</summary>
    public static int StatusIsImmune(MapInstance map, Unit bl)
    {
        if (!bl.Sc.Empty)
        {
            if (bl.Sc.Has(ScHermode)) return 100;
            if (bl.Sc.Has(ScDeadlyDefeasance)) return 0;
        }
        if (bl is Player p && p.Status is { } st && st.Bonus.NoMagicDamage >= (map.Data?.Battle.Get("gtb_sc_immunity", 50) ?? 50))
            return st.Bonus.NoMagicDamage;
        return 0;
    }

    /// <summary>RL_BANISHING_BUSTER: ends a status per level on the target and its BSF_REM_ON_BANISHING_BUSTER bonus scripts.</summary>
    public sealed class BanishingBuster() : WeaponSkillImpl(RL_BANISHING_BUSTER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1000 + 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target.Sc.Empty) return;
            if (StatusIsImmune(map, target) != 0) return; // banishingbuster.cpp:35-37
            var data = map.Data!;
            var dst = target as Player;
            var soulLinker = dst is not null && data.Jobs.Get(dst.Character.Class) is { } job && data.Jobs.IsJob(job.MapId, JobDb.SecondMask, "SOUL_LINKER");
            if (soulLinker || map.Random.Next(100) >= 50 + 5 * lv)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            var n = lv;
            foreach (var e in target.Sc.All.OrderBy(e => e.Type).ToList())
            {
                if (n <= 0) break;
                if (!target.Sc.Has(e.Type) || data.StatusChanges.Get(e.Type) is not { } scdb || scdb.Flags.Contains("NoBanishingBuster")) continue;
                if (e.Type is BardSc.Whistle or BardSc.AssnCros or BardSc.PoemBragi or BardSc.AppleIdun or BardSc.Humming
                        or BardSc.DontForgetMe or BardSc.Fortune or BardSc.Service4U && (data.Battle.Get("dispel_song", 0) == 0 || e.Val4 == 0)) continue; // in the song area
                if (e.Type == MechanicSc.Assumptio && target is Mob) continue;
                if (e.Type is ScBerserk or MinstrelSc.SaturdayNightFever) e.Val2 = 0; // banishingbuster.cpp
                StatusChange.End(map, target, e.Type);
                n--;
            }
            if (dst is not null) BonusScripts.Clear(map, dst, data, BonusScripts.BsfRemOnBanishingBuster); // banishingbuster.cpp:82-85
        }
    }

    /// <summary>A plain weapon skill: the ratio and an optional effect on hit.</summary>
    public sealed class Plain(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio, Action<MapInstance, Unit, Unit, int>? effect) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += ratio(src, target, lv);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);
    }

    /// <summary>A self skill that hits around the caster (firedance.cpp, roundtrip.cpp): RE_LVL_DMOD(100) on the ratio.</summary>
    public sealed class SelfSplash(int skillId, Func<BattleUnit, int, int> ratio) : SplashSkillImpl(skillId)
    {
        protected override bool SplashHitsSkillUnits => false;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            r += ratio(src, lv);
            RangerSkills.LvlDmod(src, ref r, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>RL_R_TRIP (roundtrip.cpp): a target not pushed all the way (a wall, or it cannot be moved) takes
    /// RL_R_TRIP_PLUSATK one attack motion later (skill_attack_blow, skill.cpp:2663-2666).</summary>
    public sealed class RoundTrip() : SplashSkillImpl(RL_R_TRIP)
    {
        protected override bool SplashHitsSkillUnits => false;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            r += -100 + 350 * lv;
            RangerSkills.LvlDmod(src, ref r, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            int ox = target.X, oy = target.Y;
            var damage = base.SplashDamage(map, src, target, lv, tick, flag);
            var blew = map.Data!.Skills.Get(SkillId)?.GetBlewCount(lv) ?? 0;
            // skill_attack: no knockback (and so no skill_attack_blow) when the hit does less than one per hit
            if (blew <= 0 || damage <= 0 || target.IsDead || target.Map != map) return damage;
            if (Combat.Distance(target.X - ox, target.Y - oy) < blew)
                SkillTimers.Add(map, src, tick + Combat.StatusOf(src).Amotion, target.Id, 0, 0, RL_R_TRIP_PLUSATK, lv,
                    (int)BattleFlagType.Weapon, flag | SkillFlag.Animation);
            return damage;
        }
    }

    /// <summary>RL_B_TRAP (bindtrap.cpp): a trap that binds whoever steps on it (UNT_B_TRAP, skill.cpp:7519-7524).</summary>
    public sealed class BindTrap() : SkillImpl(RL_B_TRAP)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>RL_FLICKER (flicker.cpp): the caster's Bind Traps go off and Howling Mine targets around explode.</summary>
    public sealed class Flicker() : SkillImpl(RL_FLICKER)
    {
        [ThreadStatic] internal static bool Active; // sd->flicker

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            Active = true;
            try
            {
                SkillAttack.AreaTemp[1] = 0;
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                if (SkillTree.Check(sd, RL_B_TRAP) > 0)
                    foreach (var g in SkillUnits.Groups(map).Where(g => g.SkillId == RL_B_TRAP && g.SrcId == src.Id && g.UnitId != SkillUnits.UntUsedTraps).ToList())
                    {
                        foreach (var u in g.Units.Where(u => u.Alive))
                            SkillAttack.ForEachInArea(map, u.X - u.Range, u.Y - u.Range, u.X + u.Range, u.Y + u.Range, src, SkillFlag.BctEnemy,
                                t => SkillAttack.Attack(map, BattleFlagType.Misc, src, src, t, RL_B_TRAP, g.SkillLv, tick, 0, u.Id)); // skill_trap_splash
                        g.UnitId = SkillUnits.UntUsedTraps;
                        g.Limit = tick - g.Tick + 500;
                    }
                if (SkillTree.Check(sd, RL_H_MINE) is var mineLv and > 0)
                {
                    var splash = map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 0;
                    var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash;
                    SkillAttack.ForEachInRange(map, src, splash, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, RL_H_MINE, mineLv, tick, f));
                }
            }
            finally { Active = false; }
        }
    }

    /// <summary>RL_S_STORM (shatterstorm.cpp): a splash that may break the headgear.</summary>
    public sealed class ShatterStorm() : SplashSkillImpl(RL_S_STORM)
    {
        private const int EqpHeadTop = 0x100;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -100 + 1700 + 200 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            EquipBreak.Break(map, src, target, EqpHeadTop, Math.Max(lv * 500, Combat.StatusOf(src).Dex * lv * 10 - Combat.StatusOf(target).Agi * 20),
                SkillFlag.BctEnemy);
    }

    /// <summary>RL_QD_SHOT (quickdrawshot.cpp): shoots every Crimson Marker target around; 1 + job level / 20 hits.</summary>
    public sealed class QdShot() : SkillImpl(RL_QD_SHOT)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) =>
            d.Div = 1 + (src.Player?.Character.JobLevel ?? 0) / 20;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = target.Id;
            var splash = map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 0;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, splash, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            StatusChange.End(map, src, RebellionSc.QdShotReady);
            SkillAttack.AreaTemp[1] = 0;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillAttack.AreaTemp[1] == target.Id || target.Sc.Has(RebellionSc.CMarker))
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }
    }

    public const int MaxCrimsonMarker = 3; // MAX_SKILL_CRIMSON_MARKER (skill.hpp)
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, int[]> Markers = new();

    /// <summary>sd->c_marker: the targets a player marked.</summary>
    public static int[] MarkersOf(Player sd) => Markers.GetValue(sd, _ => new int[MaxCrimsonMarker]);

    /// <summary>RL_C_MARKER (crimsonmarker.cpp): up to three marked targets per caster.</summary>
    public sealed class CrimsonMarker() : SkillImpl(RL_C_MARKER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var time = UnitSkill.Time(map, SkillId, lv);
            const ScStart how = ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef;
            if (src is Player sd)
            {
                if (target.Sc.Get(RebellionSc.CMarker) is { } old && old.Val2 != src.Id) StatusChange.End(map, target, RebellionSc.CMarker);
                var marks = MarkersOf(sd);
                var i = Array.IndexOf(marks, target.Id);
                if (i < 0) i = Array.IndexOf(marks, 0);
                if (i < 0)
                {
                    UnitSkill.Fail(sd, SkillId);
                    return;
                }
                marks[i] = target.Id;
            }
            if (StatusChange.Start(map, src, target, RebellionSc.CMarker, 10000, lv, src.Id, 0, 0, time, how) && src is Player caster)
                MarkerInfo(caster, target, false); // status.cpp:13325-13330: the mini-map now, not at the first timer
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>RL_H_MINE (howlingmine.cpp): a mine on the target; under Flicker it explodes around it and may burn.</summary>
    public sealed class HowlingMine() : SkillImpl(RL_H_MINE)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += Flicker.Active ? -100 + 500 + 300 * lv : -100 + 200 + 200 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var type = SkillAttack.TypeOf(sk);
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, type, src, src, target, SkillId, lv, tick, flag);
                if (Flicker.Active) _noConsume = true;
                return;
            }
            if (!Flicker.Active)
            {
                if (SkillAttack.Attack(map, type, src, src, target, SkillId, lv, tick, flag) > 0)
                    StatusChange.Start(map, src, target, RebellionSc.HMine, 10000, SkillId, 0, 0, 0, UnitSkill.Time(map, SkillId, lv),
                        ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
                return;
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, sk.GetSplash(lv), src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), true);
            _noConsume = true;
            if (target.Sc.Get(RebellionSc.HMine) is { } mine && mine.Val2 == src.Id)
            {
                StatusChange.End(map, target, RebellionSc.HMine);
                StatusChange.ScStart4(map, src, target, Sc.Burning, 10 * lv, lv, 1000, src.Id, 0, UnitSkill.Time2(map, SkillId, lv));
            }
        }

        public override bool SkipConsume(Unit src)
        {
            var n = _noConsume;
            _noConsume = false;
            return n;
        }
    }

    /// <summary>howlingmine.cpp modifyElement: fire when set off by Flicker.</summary>
    public static int? Element(int skillId) => skillId == RL_H_MINE && Flicker.Active ? 3 /* ELE_FIRE */ : null;

    /// <summary>RL_FALLEN_ANGEL (fallenangel.cpp): jump to the cell and get SC_FALLEN_ANGEL.</summary>
    public sealed class FallenAngel() : SkillImpl(RL_FALLEN_ANGEL)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (Knockback.MovePos(map, src, x, y, true, true))
            {
                Knockback.Blown(map, src); // clif_snap
                StatusChange.ScStart1(map, src, src, RebellionSc.FallenAngel, 100, SkillId, UnitSkill.Time(map, SkillId, lv));
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>RL_D_TAIL (dragontail.cpp): double damage when the target carries the caster's Crimson Marker.</summary>
    public sealed class DragonTail() : SplashSkillImpl(RL_D_TAIL)
    {
        [ThreadStatic] private static bool _alt; // SKILL_ALTDMG_FLAG

        protected override bool SplashHitsSkillUnits => false;

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            _alt = target.Sc.Get(RebellionSc.CMarker) is { } m && m.Val2 == src.Id;
            SkillAttack.AreaTemp[1] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 200 * lv;
            if (_alt) ratio *= 2;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>RL_HAMMER_OF_GOD (hammerofgod.cpp): the coins spent make it stronger, more on the caster's marked target.</summary>
    public sealed class HammerOfGod() : SkillImpl(RL_HAMMER_OF_GOD)
    {
        [ThreadStatic] private static bool _marked; // flag 8

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv;
            if (src.Player is { } sd) ratio += (_marked ? 400 : 150) * sd.SkillState.SpiritBallOld;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag | SkillFlag.Animation);
                return;
            }
            _marked = src is Player sd && target.Sc.Has(RebellionSc.CMarker) && Array.IndexOf(MarkersOf(sd), target.Id) >= 0;
            UnitSkill.PosEffect(map, src, SkillId, 1, target.X, target.Y, tick);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 0, src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            _marked = false;
        }
    }

    /// <summary>RL_SLUGSHOT (slugshot.cpp): bigger targets take more; the hit rate drops past 3 cells.</summary>
    public sealed class SlugShot() : WeaponSkillImpl(RL_SLUGSHOT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += target.Type == BlType.Mob ? -100 + 1200 * lv : -100 + 2000 * lv;
            ratio *= 2 + target.Size;
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate)
        {
            if (src.Unit is null || target.Unit is null) return;
            var dist = Combat.Distance(src.Unit, target.Unit);
            if (dist > 3) hitRate -= (11 - lv) * (dist - 3);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 100, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>RL_FIRE_RAIN (firerain.cpp): lv + 5 waves of units walking away from the caster, 80 ms apart.</summary>
    public sealed class FireRain() : SkillImpl(RL_FIRE_RAIN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -100 + 3500 + 300 * lv;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var wave = lv + 5;
            var dir = src.X == x && src.Y == y ? (int)src.Dir : SkillUnits.CalcDir(src.X, src.Y, x, y);
            int sx = src.X, sy = src.Y;
            for (var w = 0; w <= wave; w++)
            {
                switch (dir)
                {
                    case 0 or 1 or 7: sy = src.Y + w; break; // DIR_NORTH, NORTHWEST, NORTHEAST
                    case 2: sx = src.X - w; break; // DIR_WEST
                    case 3 or 4 or 5: sy = src.Y - w; break; // DIR_SOUTHWEST, SOUTH, SOUTHEAST
                    case 6: sx = src.X + w; break; // DIR_EAST
                }
                SkillTimers.Add(map, src, tick + 80 * w, 0, sx, sy, SkillId, lv, dir, flag);
            }
        }
    }

    /// <summary>skill_timerskill RL_FIRE_RAIN: the wave's unit (skill.cpp:3933-3939). True when handled.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId != RL_FIRE_RAIN) return false;
        var i = map.Data!.Skills.Get(skl.SkillId)?.GetSplash(skl.SkillLv) ?? 0;
        if (map.Random.Next(100) < 15 + 5 * skl.SkillLv) RemoveByFireRain(map, skl.X - i, skl.Y - i, skl.X + i, skl.Y + i);
        SkillUnits.Place(map, src, skl.SkillId, skl.SkillLv, skl.X, skl.Y, tick);
        return true;
    }

    /// <summary>skill_cell_overlap RL_FIRE_RAIN (skill.cpp:11305-11316): the UF_REMOVEDBYFIRERAIN units in the area go; a
    /// song or dance (UF_RANGEDSINGLEUNIT) goes as a whole group when its centre cell is there (rathena marks that cell with
    /// the UF_RANGEDSINGLEUNIT bit of val2; here it is the middle cell, as in SkillUnits.RemoveUnitsInArea).</summary>
    public static void RemoveByFireRain(MapInstance map, int x0, int y0, int x1, int y1)
    {
        foreach (var g in SkillUnits.Groups(map).ToList())
        {
            if (map.Data!.Skills.Get(g.SkillId) is not { } sk || !sk.UnitFlag.Contains("RemovedByFireRain")) continue;
            var live = g.Units.Where(c => c.Alive).ToList();
            if (live.Count == 0) continue;
            if (sk.UnitFlag.Contains("RangedSingleUnit"))
            {
                int cx = (live.Min(c => c.X) + live.Max(c => c.X)) / 2, cy = (live.Min(c => c.Y) + live.Max(c => c.Y)) / 2;
                if (cx >= x0 && cx <= x1 && cy >= y0 && cy <= y1) SkillUnits.DelGroup(map, g);
                continue;
            }
            foreach (var u in live.Where(c => c.X >= x0 && c.X <= x1 && c.Y >= y0 && c.Y <= y1))
                if (SkillUnits.Groups(map).Contains(g)) SkillUnits.DelUnit(map, g, u);
        }
    }

    /// <summary>UNT_B_TRAP and UNT_FIRE_RAIN (skill.cpp:7519-7530). True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        switch (g.SkillId)
        {
            case RL_B_TRAP:
                if (g.UnitId == SkillUnits.UntUsedTraps || bl.Sc.Has(RebellionSc.BTrap) || !SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return true;
                StatusChange.ScStart1(map, ss, bl, RebellionSc.BTrap, 100, g.SkillLv, UnitSkill.Time2(map, g.SkillId, g.SkillLv));
                u.Val2++; // ever used
                return true;
            case RL_FIRE_RAIN:
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy) || !hit()) return true;
                SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, g.SkillId, g.SkillLv, tick, SkillFlag.Animation | SkillFlag.Splash, u.Id);
                return true;
        }
        return false;
    }

    // ---- status ----

    /// <summary>status_change_start's SC_C_MARKER check (status.cpp:10530-10541): not on self, one caster per target.</summary>
    public static bool? Check(Unit? src, Unit bl, int type)
    {
        if (type != RebellionSc.CMarker) return null;
        if (src == bl) return false;
        if (src is not null && bl.Sc.Get(type) is { } e && e.Val2 != src.Id) return false;
        return null;
    }

    /// <summary>status_change_start values (status.cpp:12563-12605).</summary>
    public static void StartValues(Unit? src, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        var n = bl is Player sd ? sd.SkillState.SpiritBallOld : 10;
        switch (type)
        {
            case RebellionSc.BTrap:
                val2 = src?.Id ?? 0;
                val3 = val1 * 25; // move speed
                break;
            case RebellionSc.CMarker:
                val3 = 10; // FLEE
                val4 = (int)(tick / 1000);
                tickTime = 1000;
                break;
            case RebellionSc.HMine:
                val2 = src?.Id ?? 0;
                break;
            case RebellionSc.HeatBarrel:
                val2 = n * 5; // fixed cast time
                val3 = (6 + val1 * 2) * n; // ATK
                val4 = 25 + val1 * 5; // HIT
                break;
            case RebellionSc.PAlter:
                val2 = 10 * n; // ATK
                val3 = Combat.MaxHp(bl) * (val1 * 5) / 100; // barrier HP
                break;
            case RebellionSc.EChain:
                val2 = n;
                break;
            case RebellionSc.AntiMBlast:
                val2 = val1 * 10;
                break;
        }
    }

    /// <summary>status_change_timer SC_C_MARKER: ends when the caster is not on the map (status.cpp:14920-14935).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != RebellionSc.CMarker) return null;
        if (--e.Val4 < 0 || map.Find(e.Val2) is not Player caster) return 0;
        MarkerInfo(caster, bl, false); // status.cpp:14980-14987
        return 1000;
    }

    /// <summary>status_change_end SC_C_MARKER: the caster's slot is freed (status.cpp:14600-14612).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != RebellionSc.CMarker || map.Find(e.Val2) is not Player caster) return;
        var marks = MarkersOf(caster);
        var i = Array.IndexOf(marks, bl.Id);
        if (i < 0) return;
        marks[i] = 0;
        MarkerInfo(caster, bl, true); // status.cpp:13948-13951
    }

    /// <summary>
    /// status_change_end with a timer (status.cpp:13954-13975): an SC_H_MINE that ran out drops the mine item (RL_H_MINE's
    /// first ItemCost) under its living bearer, owned by the caster, when the caster is online.
    /// </summary>
    public static void TimedOut(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != RebellionSc.HMine || bl.IsDead || map.World?.OnlineByAccount(e.Val2) is not { } caster) return;
        var data = map.Data!;
        if (data.Skills.Get(RL_H_MINE)?.Require is not { } req || data.Items.Get(req.ItemId[0]) is null) return;
        var amount = Math.Max(req.Amount[0], 1);
        var it = new InventoryItem { NameId = req.ItemId[0], Amount = amount, Identify = true };
        FloorItems.Add(map, data, it, amount, bl.X, bl.Y, caster.CharId, 0, 0, 4, null, false, null, 0, new MapBattleRandom(map.Random)); // type BL_NUL
    }

    /// <summary>clif_crimson_marker: ZC_C_MARKERINFO to the caster only, x / y -1 when the mark goes (clif.cpp:20527-20550).</summary>
    public static void MarkerInfo(Player caster, Unit bl, bool remove) =>
        caster.Send(new RoServer.Protocol.ZcCMarkerinfo { Aid = (uint)bl.Id, X = (short)(remove ? -1 : bl.X), Y = (short)(remove ? -1 : bl.Y) });

    /// <summary>HIT and FLEE (status.cpp:7571-7572, 7661-7662).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(RebellionSc.HeatBarrel) is { } hb) s.Hit -= hb.Val4;
        if (sc.Get(RebellionSc.CMarker) is { } cm) s.Flee -= cm.Val3;
    }

    /// <summary>status_calc_watk: SC_P_ALTER's ATK (battle.cpp:3870-3875 adds it to the damage; here to the weapon ATK).</summary>
    public static int Watk(StatusChanges sc) => sc.Get(RebellionSc.PAlter)?.Val2 ?? 0;

    /// <summary>battle_attack_sc_bonus: SC_HEAT_BARREL adds val3 % to every ATK part (battle.cpp:4650-4653).</summary>
    public static int AtkRate(Unit? src) => src is null || src.Sc.Empty ? 0 : src.Sc.Get(RebellionSc.HeatBarrel)?.Val3 ?? 0;

    /// <summary>skill_vfcastfix: SC_HEAT_BARREL's fixed cast rate (skill.cpp:10349-10350).</summary>
    public static int FixcastRate(StatusChanges sc) => sc.Get(RebellionSc.HeatBarrel)?.Val2 ?? 0;

    /// <summary>status_calc_fix_aspd: SC_HEAT_BARREL, val1 * 10 off the amotion (status.cpp:8389-8390).</summary>
    public static int FixAspd(StatusChanges sc) => (sc.Get(RebellionSc.HeatBarrel)?.Val1 ?? 0) * 10;

    /// <summary>battle_attr_fix: SC_ANTI_M_BLAST raises the neutral damage taken by val2 % (RENEWAL, battle.cpp:678-684).</summary>
    public static int AttrRatio(StatusChanges? tsc, int atkElem) =>
        atkElem == 0 /* ELE_NEUTRAL */ && tsc?.Get(RebellionSc.AntiMBlast) is { } am ? am.Val2 : 0;

    private const int EfGuard = 336; // e_special_effects EF_GUARD (script.hpp)

    /// <summary>battle_calc_damage: SC_P_ALTER's barrier takes the damage until it is used up (battle.cpp:1380-1389).</summary>
    public static void PlatinumAlter(MapInstance map, Unit target, ref long damage)
    {
        if (damage <= 0 || target.Sc.Get(RebellionSc.PAlter) is not { } sce) return;
        Units.Disguise.SpecialEffect(map, target, (int)EfGuard);
        sce.Val3 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
        damage = sce.Val3 >= 0 ? 0 : -sce.Val3;
        if (sce.Val3 <= 0) StatusChange.End(map, target, RebellionSc.PAlter);
    }

    /// <summary>status_calc_speed: SC_B_TRAP (status.cpp:8124-8125).</summary>
    public static int Slow(StatusChanges sc) => sc.Get(RebellionSc.BTrap)?.Val3 ?? 0;
}
