// Gunslinger (GS_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/gunslinger/skill_factory_gunslinger.cpp:61-104 (GS_ADJUSTMENT, GS_INCREASING, GS_MADNESSCANCEL and,
//     in RENEWAL, GS_MAGICALBULLET are plain StatusSkillImpl);
//   gunslinger/bullseye.cpp, chainaction.cpp, cracker.cpp, desperado.cpp, disarm.cpp, dust.cpp, fling.cpp, fullbuster.cpp,
//     gatlingfever.cpp, glittering.cpp, grounddrift.cpp, piercingshot.cpp, rapidshower.cpp, spreadattack.cpp, tracking.cpp,
//     tripleaction.cpp (ratios, casts and effects);
//   src/map/skill.cpp:8415-8421 (GS_FLING keeps the coins it used in spiritball_old), 8673-8678 (Glittering and Rich's Coin
//     fail at 10 coins), 6000-6020 (Ground Drift's element is decided when placed), 7311-7320 (a Ground Drift bullet
//     goes off: skill_trap_splash, then it is a used trap);
//   src/map/battle.cpp:6532-6534 (GS_FLING damage, in Battle/MiscAttack.cs), 4332-4340 (GS_CHAINACTION and SC_E_CHAIN:
//     the normal attack hits several times and readies Quick Draw Shot), 4560-4561 (SC_MADNESSCANCEL +100 equip ATK);
//   src/map/status.cpp:10543-10548 (SC_MADNESSCANCEL toggles), 11648-11660 (SC_GATLINGFEVER and SC_FLING values),
//     6846-6847 and 7066-7067 (SC_INCREASING AGI / DEX), 7303-7306 (GATLINGFEVER / MADNESSCANCEL BATK), 7559-7562
//     (ADJUSTMENT / INCREASING HIT), 7645-7646 (ADJUSTMENT FLEE), 7808-7809 and 7896-7897 (SC_FLING DEF / soft DEF), 8100-8101
//     (GATLINGFEVER speed), 8280-8281 (MADNESSCANCEL fixed ASPD), the GATLINGFEVER ASPD rate in status_calc_aspd.
// The GS_SINGLEACTION / GS_SNAKEEYE passives are in Status/StatusCalcPort.cs.
// Different here: Full Buster's self blind is applied by ApplyAdditionalEffects (there is no applyCounterAdditionalEffects hook), Ground
// Drift's bullet element (the unit uses the weapon element). The Desperado / Fire Dance canequip_tick is set in
// UnitSkill.SelfLock (skill.cpp:5113-5116).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Status change ids of the Gunslinger skills (enum sc_type at commit 1c33058).</summary>
public static class GunslingerSc
{
    public const int MadnessCancel = 228, Adjustment = 229, Increasing = 230, GatlingFever = 231, Fling = 240, MagicalBullet = 573,
        Coma = 185;
}

public static class GunslingerSkills
{
    public const int GS_GLITTERING = 500, GS_FLING = 501, GS_TRIPLEACTION = 502, GS_BULLSEYE = 503, GS_MADNESSCANCEL = 504,
        GS_ADJUSTMENT = 505, GS_INCREASING = 506, GS_MAGICALBULLET = 507, GS_CRACKER = 508, GS_SINGLEACTION = 509, GS_SNAKEEYE = 510,
        GS_CHAINACTION = 511, GS_TRACKING = 512, GS_DISARM = 513, GS_PIERCINGSHOT = 514, GS_RAPIDSHOWER = 515, GS_DESPERADO = 516,
        GS_GATLINGFEVER = 517, GS_DUST = 518, GS_FULLBUSTER = 519, GS_SPREADATTACK = 520, GS_GROUNDDRIFT = 521;
    private const uint MdStatusImmune = 0x4000000;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(GS_ADJUSTMENT));
        add(new StatusSkillImpl(GS_INCREASING));
        add(new StatusSkillImpl(GS_MADNESSCANCEL)); // the toggle is in status_change_start (Check below)
        add(new StatusSkillImpl(GS_MAGICALBULLET)); // RENEWAL
        add(new StatusSkillImpl(GS_GATLINGFEVER, endIfRunning: true)); // gatlingfever.cpp
        add(new Coins(GS_GLITTERING));
        add(new Fling());
        add(new Ratio(GS_TRIPLEACTION, (_, _, lv) => 50 * lv));
        add(new Bullseye());
        add(new WeaponSkillImpl(GS_CHAINACTION)); // chainaction.cpp: DMG_MULTI_HIT
        add(new Cracker());
        add(new Ratio(GS_TRACKING, (_, _, lv) => 100 * (lv + 1)));
        add(new Disarm());
        add(new PiercingShot());
        add(new Ratio(GS_RAPIDSHOWER, (_, _, lv) => 400 + 50 * lv));
        add(new Desperado());
        add(new Ratio(GS_DUST, (_, _, lv) => 50 * lv));
        add(new FullBuster());
        add(new SpreadAttack());
        add(new GroundDrift());
    }

    /// <summary>A plain weapon skill whose ratio is the formula.</summary>
    public sealed class Ratio(int skillId, Func<BattleUnit, BattleUnit, int, int> add) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += add(src, target, lv);
    }

    /// <summary>GS_GLITTERING (glittering.cpp) and the castbegin check it shares with RL_RICHS_COIN (skill.cpp:8673-8678).</summary>
    public sealed class Coins(int skillId) : SkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.SkillState.SpiritBall < 10) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var time = UnitSkill.Time(map, SkillId, lv);
            if (SkillId == RebellionSkills.RL_RICHS_COIN)
            {
                for (var i = 0; i < 10; i++) SpiritBalls.Add(map, sd, time, 10); // richscoin.cpp
                return;
            }
            if (map.Random.Next(100) < 20 + 10 * lv) SpiritBalls.Add(map, sd, time, 10);
            else if (sd.SkillState.SpiritBall > 0 && SkillTree.Check(sd, RebellionSkills.RL_RICHS_COIN) == 0) SpiritBalls.Del(map, sd, 1);
        }
    }

    /// <summary>GS_FLING (fling.cpp): a BF_MISC hit (job level damage) and SC_FLING with the coins spent.</summary>
    public sealed class Fling() : SkillImpl(GS_FLING)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            var req = map.Data!.Skills.Get(SkillId)?.Require.SpiritBall[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1] ?? 0;
            var st = p.SkillState;
            st.SpiritBallOld = st.SpiritBall > 0 && st.SpiritBall < req ? st.SpiritBall : req; // skill.cpp:8415-8421
            return true;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, GunslingerSc.Fling, 100, src is Player sd ? sd.SkillState.SpiritBallOld : 5, UnitSkill.Time(map, SkillId, lv));
    }

    /// <summary>GS_BULLSEYE (bullseye.cpp): +400% against brutes and humans that are not status immune; may cause Coma.</summary>
    public sealed class Bullseye() : WeaponSkillImpl(GS_BULLSEYE)
    {
        private static bool Fits(int race) => race is RcBrute or RcDemihuman or RcPlayerHuman or RcPlayerDoram;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (Fits(target.Race) && (target.Mode & MdStatusImmune) == 0) ratio += 400;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (Fits(Combat.StatusOf(target).Race)) StatusChange.Start(map, src, target, GunslingerSc.Coma, 10, lv, 0, src.Id, 0, 0);
        }
    }

    /// <summary>GS_CRACKER (cracker.cpp): stuns players and monsters, the farther the less likely (30% at least).</summary>
    public sealed class Cracker() : SkillImpl(GS_CRACKER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player || target is not (Player or Mob)) return;
            var rate = Math.Max(30, 65 - 5 * Combat.Distance(src, target));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            StatusChange.ScStart1(map, src, target, Sc.Stun, rate, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>GS_DISARM (disarm.cpp): the hit strips the weapon.</summary>
    public sealed class Disarm() : WeaponSkillImpl(GS_DISARM)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            EquipBreak.Strip(map, src, target, SkillId, lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>GS_PIERCINGSHOT (piercingshot.cpp, RENEWAL): more with a rifle; may cause bleeding.</summary>
    public sealed class PiercingShot() : WeaponSkillImpl(GS_PIERCINGSHOT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += src.Player is { } sd && sd.Status.WeaponType1 == WRifle ? 150 + 30 * lv : 100 + 20 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart2(map, src, target, Sc.Bleeding, lv * 3, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>GS_DESPERADO (desperado.cpp): a unit around the caster; double under SC_FALLEN_ANGEL.</summary>
    public sealed class Desperado() : NinjaSkills.SelfUnit(GS_DESPERADO)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 50 * (lv - 1);
            if (src.Unit?.Sc.Has(RebellionSc.FallenAngel) == true) ratio *= 2;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        /// <summary>desperado.cpp:20-21: the ammo is deleted on group-delete.</summary>
        public override bool AmmoAtGroupDelete => true;
    }

    /// <summary>GS_FULLBUSTER (fullbuster.cpp): may blind the caster.</summary>
    public sealed class FullBuster() : WeaponSkillImpl(GS_FULLBUSTER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 100 * (lv + 2);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, src, Sc.Blind, 2 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>GS_SPREADATTACK (spreadattack.cpp, RENEWAL).</summary>
    public sealed class SpreadAttack() : SplashSkillImpl(GS_SPREADATTACK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 30 * lv;
    }

    /// <summary>GS_GROUNDDRIFT (grounddrift.cpp): a bullet put on the ground that goes off when an enemy steps on it.</summary>
    public sealed class GroundDrift() : SkillImpl(GS_GROUNDDRIFT)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            d.Amotion = src.Status.Amotion;
            d.Blewcount = 0;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 100 + 20 * lv; // RENEWAL

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>The Ground Drift bullet: skill_trap_splash around the cell, then a used trap (skill.cpp:7311-7320).</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        if (g.SkillId != GS_GROUNDDRIFT) return false;
        if (g.UnitId == SkillUnits.UntUsedTraps || !SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return true;
        var splash = map.Data!.Skills.Get(g.SkillId)?.GetSplash(g.SkillLv) ?? 1;
        SkillAttack.ForEachInArea(map, u.X - splash, u.Y - splash, u.X + splash, u.Y + splash, ss, SkillFlag.BctEnemy,
            t => SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, t, g.SkillId, g.SkillLv, tick, SkillFlag.Splash, u.Id));
        g.UnitId = SkillUnits.UntUsedTraps;
        g.Limit = tick - g.Tick;
        return true;
    }

    // ---- status ----

    /// <summary>status_change_start's toggle of SC_MADNESSCANCEL (status.cpp:10543-10548): a running one ends.</summary>
    public static bool? Check(MapInstance map, Unit bl, int type)
    {
        if (type == GunslingerSc.MadnessCancel && bl.Sc.Has(type))
        {
            StatusChange.End(map, bl, type);
            return false;
        }
        return null;
    }

    /// <summary>status_change_start values (status.cpp:11648-11660).</summary>
    public static void StartValues(Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4)
    {
        if (type == GunslingerSc.GatlingFever)
        {
            val2 = 20 * val1; // ASPD
            val3 = 20 + 10 * val1; // ATK
            val4 = 5 * val1; // FLEE
        }
        else if (type == GunslingerSc.Fling)
        {
            val2 = bl is Player ? 0 : 5 * val1; // DEF
            val3 = 5 * val1; // soft DEF
        }
    }

    /// <summary>SC_INCREASING AGI / DEX (status.cpp:6846-6847, 7066-7067).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Has(GunslingerSc.Increasing)) { s.Agi += 4; s.Dex += 4; }
    }

    /// <summary>HIT, FLEE, DEF and soft DEF (status.cpp:7559-7562, 7645-7646, 7808-7809, 7896-7897).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Has(GunslingerSc.Adjustment)) { s.Hit -= 30; s.Flee += 30; }
        if (sc.Has(GunslingerSc.Increasing)) s.Hit += 20;
        if (sc.Get(GunslingerSc.GatlingFever) is { } gf) s.Flee -= gf.Val4;
        if (sc.Get(GunslingerSc.Fling) is { } fl)
        {
            s.Def -= s.Def * fl.Val2 / 100;
            s.Def2 -= s.Def2 * fl.Val3 / 100;
        }
    }

    /// <summary>battle_attack_sc_bonus: in Renewal SC_GATLINGFEVER and SC_MADNESSCANCEL add equip ATK, not base ATK
    /// (battle.cpp:4558-4559, 4571-4572; status.cpp:7302-7307 is pre-Renewal).</summary>
    public static int EquipAtk(StatusChanges sc) => (sc.Get(GunslingerSc.GatlingFever)?.Val3 ?? 0) + (sc.Has(GunslingerSc.MadnessCancel) ? 100 : 0);

    /// <summary>battle_attack_sc_bonus: SC_MAGICALBULLET adds what the caster's MATK leaves after the target's MDEF.</summary>
    // Ported from rathena src/map/battle.cpp:4560-4570 (commit 1c33058), GPL-3.0
    public static int MagicalBulletAtk(StatusChanges sc, StatusData s, StatusData t, Battle.IBattleRandom rnd)
    {
        if (!sc.Has(GunslingerSc.MagicalBullet)) return 0;
        var tmdef = t.Mdef + t.Mdef2;
        var matk = s.MatkMin > tmdef && s.MatkMax > s.MatkMin ? s.MatkMin + rnd.Next(s.MatkMax - s.MatkMin) : s.MatkMin;
        return Math.Max(matk - tmdef, 0);
    }

    /// <summary>status_calc_speed: SC_GATLINGFEVER (status.cpp:8100-8101).</summary>
    public static int Slow(StatusChanges sc) => sc.Has(GunslingerSc.GatlingFever) ? 100 : 0;

    /// <summary>status_calc_aspd(fixed): SC_MADNESSCANCEL at least 20 (status.cpp:8280-8281).</summary>
    public static int AspdFixed(StatusChanges sc, int bonus) => bonus < 20 && sc.Has(GunslingerSc.MadnessCancel) ? 20 : bonus;

    /// <summary>status_calc_aspd(rate): SC_GATLINGFEVER.</summary>
    public static int AspdBonus(StatusChanges sc) => sc.Get(GunslingerSc.GatlingFever)?.Val1 ?? 0;

    /// <summary>battle_calc_multi_attack: GS_CHAINACTION with a revolver, or SC_E_CHAIN (battle.cpp:4332-4340). The new div,
    /// or 0 when it does not trigger; a hit readies Quick Draw Shot.</summary>
    public static int ChainAction(MapInstance map, Player sd, Unit target, IBattleRandom rnd)
    {
        var lv = sd.Status.WeaponType1 == WRevolver ? SkillTree.Check(sd, GS_CHAINACTION) : 0;
        if (lv <= 0 && sd.Sc.Get(RebellionSc.EChain) is { Val1: > 0 } ec) lv = ec.Val1;
        if (lv <= 0 || rnd.Next(100) >= 5 * lv) return 0;
        StatusChange.ScStart1(map, sd, sd, RebellionSc.QdShotReady, 100, target.Id, UnitSkill.Time(map, RebellionSkills.RL_QD_SHOT, 1));
        return map.Data!.Skills.Get(GS_CHAINACTION)?.GetNum(lv) ?? 2;
    }
}
