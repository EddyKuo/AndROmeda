// Soul Reaper (SP_) skills and the soul energy spheres. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/taekwon/golemssoul.cpp, shadowssoul.cpp, falconssoul.cpp, fairyssoul.cpp, curseexplosion.cpp,
//   soulcurse.cpp, espa.cpp, esha.cpp, eswhoo.cpp, soulunity.cpp, souldivision.cpp, soulrevolution.cpp,
//   soulcollect.cpp, soulexplosion.cpp, kaute.cpp (StatusSkillImpl: SP_SOULREAPER);
//   pc.cpp:984-1028 (pc_addsoulball / pc_delsoulball); skill.cpp:9268-9288 (the soul requirement), 9630-9645 (it is
//   used), 8690-8695 (SP_KAUTE below 30% HP fails), 8958-8960 (SP_SWHOO needs SC_USE_SKILL_SP_SPA), 1739
//   (applyCounterAdditionalEffects after the attack);
//   status.cpp:12760-12800 (the soul values), 13608-13617 (SC_SOULUNITY end), 13985-13993 (SC_SOULENERGY end),
//   15092-15107 (SC_SOULUNITY, SC_SOULCOLLECT timers); battle.cpp:2013-2016 (SC_SOULREAPER soul gain).
// The soul statuses (SC_SOULGOLEM / SHADOW / FALCON / FAIRY) are in Skills/TaekwonHooks.cs. SC_SOULDIVISION's val2 (the
// aftercast) is read nowhere in rathena (set at status.cpp:12776-12778), so it changes nothing here either.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

/// <summary>status.hpp sc_type of the Soul Reaper statuses.</summary>
public static class SoulReaperSc
{
    public const int SoulCollect = 722, SoulReaper = 723, SoulUnity = 724, SoulShadow = 725, SoulFairy = 726, SoulFalcon = 727,
        SoulGolem = 728, SoulDivision = 729, SoulEnergy = 730, UseSkillSpSpa = 731, UseSkillSpSha = 732, SpSha = 733,
        SoulCurse = 734;
}

/// <summary>pc_addsoulball / pc_delsoulball: the soul energy spheres (ZC_SOULENERGY).</summary>
public static class SoulBalls
{
    public const int Max = 20; // MAX_SOUL_BALL (pc.hpp:43)

    public static void Add(MapInstance map, Player sd, int number, int max = Max)
    {
        var st = sd.SkillState;
        var before = st.SoulBall;
        if (!sd.Sc.Has(SoulReaperSc.SoulEnergy)) st.SoulBall = 0;
        st.SoulBall = Math.Clamp(st.SoulBall + number, 0, Math.Min(max, Max));
        if (st.SoulBall != before) Refresh(map, sd); // the 10 minute SC_SOULENERGY timer; the soul goes when it ends
        Send(map, sd);
    }

    public static void Del(MapInstance map, Player sd, int count, bool silent = false)
    {
        if (count <= 0) return;
        var st = sd.SkillState;
        if (st.SoulBall <= 0) st.SoulBall = 0;
        else
        {
            st.SoulBall -= Math.Clamp(count, 0, st.SoulBall);
            if (st.SoulBall == 0) StatusChange.End(map, sd, SoulReaperSc.SoulEnergy);
            else Refresh(map, sd); // refresh val1
        }
        if (!silent) Send(map, sd);
    }

    [ThreadStatic] private static bool _refreshing;

    /// <summary>sc_start(SC_SOULENERGY, soulball): here the old entry is ended first, which must not take a soul.</summary>
    private static void Refresh(MapInstance map, Player sd)
    {
        _refreshing = true;
        try
        {
            StatusChange.End(map, sd, SoulReaperSc.SoulEnergy, silent: true);
            StatusChange.Start(map, sd, sd, SoulReaperSc.SoulEnergy, 10000, sd.SkillState.SoulBall, 0, 0, 0,
                UnitSkill.Time2(map, SoulReaperSkills.SP_SOULCOLLECT, 1));
        }
        finally { _refreshing = false; }
    }

    public static void Send(MapInstance map, Player sd) =>
        map.SendArea(sd.X, sd.Y, new ZcSoulenergy { Aid = (uint)sd.Id, Num = (ushort)sd.SkillState.SoulBall });

    /// <summary>SC_SOULENERGY's end (status.cpp:13985-13993): all souls with SC_SOULCOLLECT, else one.</summary>
    public static void EnergyEnded(MapInstance map, Unit bl)
    {
        if (_refreshing || bl is not Player sd || sd.SkillState.SoulBall <= 0) return;
        var n = sd.Sc.Has(SoulReaperSc.SoulCollect) ? sd.SkillState.SoulBall : 1;
        sd.SkillState.SoulBall -= n; // the status is already gone: no refresh
        Send(map, sd);
    }
}

public static class SoulReaperSkills
{
    public const int SP_SOULGOLEM = 2596, SP_SOULSHADOW = 2597, SP_SOULFALCON = 2598, SP_SOULFAIRY = 2599,
        SP_CURSEEXPLOSION = 2600, SP_SOULCURSE = 2601, SP_SPA = 2602, SP_SHA = 2603, SP_SWHOO = 2604, SP_SOULUNITY = 2605,
        SP_SOULDIVISION = 2606, SP_SOULREAPER = 2607, SP_SOULREVOLVE = 2608, SP_SOULCOLLECT = 2609, SP_SOULEXPLOSION = 2610,
        SP_SOULENERGY = 2611, SP_KAUTE = 2612;

    private const int MaxUnitedSouls = 12; // pc.hpp MAX_UNITED_SOULS
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, int[]> United = new();
    public static int[] UnitedSouls(Player sd) => United.GetValue(sd, _ => new int[MaxUnitedSouls]);

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { SP_SOULGOLEM, SP_SOULSHADOW, SP_SOULFALCON, SP_SOULFAIRY }) add(new SoulStatus(id));
        add(new StatusSkillImpl(SP_SOULREAPER));
        add(new CurseExplosion());
        add(new SoulCurse());
        add(new Espa());
        add(new EsSplash(SP_SHA));
        add(new EsSplash(SP_SWHOO));
        add(new SoulUnity());
        add(new SoulDivision());
        add(new SoulRevolution());
        add(new SoulCollect());
        add(new SoulExplosion());
        add(new Kaute());
    }

    /// <summary>The skills that take soul spheres instead of spirit spheres (skill.cpp:9268-9288).</summary>
    public static bool UsesSouls(int skillId) => skillId is SP_SOULGOLEM or SP_SOULSHADOW or SP_SOULFALCON or SP_SOULFAIRY
        or SP_SOULCURSE or SP_SPA or SP_SHA or SP_SWHOO or SP_SOULUNITY or SP_SOULDIVISION or SP_SOULREAPER or SP_SOULEXPLOSION or SP_KAUTE;

    public static bool CheckSouls(Player sd, Data.SkillData s, int lv)
    {
        var req = s.Require.SpiritBall[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1];
        if (req <= 0 || sd.SkillState.SoulBall >= req) return true;
        UnitSkill.Fail(sd, s.Id, SkillFail.Spirits, req);
        return false;
    }

    public static void ConsumeSouls(MapInstance map, Player sd, Data.SkillData s, int lv) =>
        SoulBalls.Del(map, sd, s.Require.SpiritBall[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1]);

    /// <summary>Has one of the soul links SP_SOULEXPLOSION and SP_SOULREVOLVE look for.</summary>
    public static bool HasSoulLink(Unit u) => u.Sc.Has(TaekwonSc.Spirit) || u.Sc.Has(SoulReaperSc.SoulGolem)
        || u.Sc.Has(SoulReaperSc.SoulShadow) || u.Sc.Has(SoulReaperSc.SoulFalcon) || u.Sc.Has(SoulReaperSc.SoulFairy);

    public static void EndSoulLinks(MapInstance map, Unit u)
    {
        foreach (var t in new[] { TaekwonSc.Spirit, SoulReaperSc.SoulGolem, SoulReaperSc.SoulShadow, SoulReaperSc.SoulFalcon, SoulReaperSc.SoulFairy })
            StatusChange.End(map, u, t);
    }

    /// <summary>golemssoul.cpp and the other three: the status or a failure.</summary>
    public sealed class SoulStatus(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type >= 0 && StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)10);
        }
    }

    /// <summary>SP_CURSEEXPLOSION (curseexplosion.cpp): stronger on a SC_SOULCURSE target.</summary>
    public sealed class CurseExplosion() : SplashSkillImpl(SP_CURSEEXPLOSION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += target.Unit.Sc.Has(SoulReaperSc.SoulCurse) ? -100 + 1200 + 300 * lv : -100 + 400 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>SP_SOULCURSE (soulcurse.cpp): curse the enemies around the target.</summary>
    public sealed class SoulCurse() : SkillImpl(SP_SOULCURSE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, SoulReaperSc.SoulCurse, 30 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SP_SPA (espa.cpp): a magic bolt; afterwards SC_USE_SKILL_SP_SPA opens SP_SWHOO.</summary>
    public sealed class Espa() : SkillImpl(SP_SPA)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 400 + 250 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SoulLinkerSkills.EsBlocked(map, src, target, SkillId, lv)) return;
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
            StatusChange.ScStart1(map, src, src, SoulReaperSc.UseSkillSpSpa, 100, lv, UnitSkill.Time(map, SkillId, lv)); // applyCounterAdditionalEffects
        }
    }

    /// <summary>SP_SHA, SP_SWHOO (esha.cpp, eswhoo.cpp): magic splashes; non-monsters only with allow_es_magic_pc.</summary>
    public sealed class EsSplash(int skillId) : SplashSkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => SkillId != SP_SWHOO || p.Sc.Has(SoulReaperSc.UseSkillSpSpa);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (SkillId == SP_SHA) { ratio += -100 + 5 * lv; return; }
            ratio += 1000 + 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == SP_SHA) StatusChange.ScStart1(map, src, target, SoulReaperSc.SpSha, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            if (SkillId == SP_SWHOO) StatusChange.End(map, src, SoulReaperSc.UseSkillSpSpa);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0 && src is Player sd && target is not Mob && map.Data!.Battle.Get("allow_es_magic_player", 0) == 0)
            {
                StatusChange.Start(map, src, target, Sc.Stun, 10000, lv, 0, 0, 0, 500, ScStart.NoTickDef | ScStart.NoRateDef);
                UnitSkill.Fail(sd, SkillId, (SkillFail)10);
                return;
            }
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            if ((flag & 1) == 0) // applyCounterAdditionalEffects (skill.cpp:1739)
                StatusChange.ScStart1(map, src, src, SoulReaperSc.UseSkillSpSha, 100, lv,
                    SkillId == SP_SHA ? UnitSkill.Time2(map, SkillId, lv) : UnitSkill.Time(map, SkillId, lv));
        }

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            map.Data!.Battle.Get("allow_es_magic_player", 0) == 0 && target is not Mob ? 0 : base.SplashDamage(map, src, target, lv, tick, flag);
    }

    /// <summary>SP_SOULUNITY (soulunity.cpp): unite the party's souls; they heal every 3 s near the caster.</summary>
    public sealed class SoulUnity() : SkillImpl(SP_SOULUNITY)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                if (target is not Player || sd is null) { if (sd is not null) UnitSkill.Fail(sd, SkillId, (SkillFail)10); return; }
                if (target.Sc.Get(SoulReaperSc.SoulUnity) is { } su && su.Val2 != src.Id)
                {
                    UnitSkill.Fail(sd, SkillId, (SkillFail)10);
                    _noConsume = true;
                    return;
                }
                var souls = UnitedSouls(sd);
                var count = Math.Min(5 + lv, MaxUnitedSouls);
                var i = Array.IndexOf(souls, target.Id, 0, count);
                if (i < 0) i = Array.IndexOf(souls, 0, 0, count);
                if (i < 0) { UnitSkill.Fail(sd, SkillId, (SkillFail)10); _noConsume = true; return; }
                souls[i] = target.Id;
                UnitSkill.NoDamage(map, src, target, SkillId, lv,
                    StatusChange.ScStart4(map, src, target, SoulReaperSc.SoulUnity, 100, lv, src.Id, i, 0, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    /// <summary>SP_SOULDIVISION (souldivision.cpp): a player only, on vs maps.</summary>
    public sealed class SoulDivision() : StatusSkillImpl(SP_SOULDIVISION)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => StarEmperorSkills.VsOnly(map, p, SkillId);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Player) { if (src is Player sd) UnitSkill.Fail(sd, SkillId); return; }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, -30000, 1, SkillId, lv, DamageType.Single); // DMGVAL_IGNORE
        }
    }

    /// <summary>SP_SOULREVOLVE (soulrevolution.cpp): end the soul links for SP.</summary>
    public sealed class SoulRevolution() : SkillImpl(SP_SOULREVOLVE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!HasSoulLink(target)) { if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)10); return; }
            SkillHelpers.Heal(map, target, 0, 50 * lv);
            EndSoulLinks(map, target);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SP_SOULCOLLECT (soulcollect.cpp): toggles the timer that gathers souls.</summary>
    public sealed class SoulCollect() : SkillImpl(SP_SOULCOLLECT)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (target.Sc.Has(SoulReaperSc.SoulCollect))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.End(map, target, SoulReaperSc.SoulCollect));
                _noConsume = true;
                return;
            }
            var energy = src is Player sd ? SkillTree.Check(sd, SP_SOULENERGY) : 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, SoulReaperSc.SoulCollect, 100, lv, energy, UnitSkill.Time(map, SkillId, lv)));
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    /// <summary>SP_SOULEXPLOSION (soulexplosion.cpp): needs a soul link and 10% HP; misc damage (Battle/MiscAttack.cs).</summary>
    public sealed class SoulExplosion() : SkillImpl(SP_SOULEXPLOSION)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => StarEmperorSkills.VsOnly(map, p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!HasSoulLink(target) || Combat.Hp(target) < 10 * Combat.MaxHp(target) / 100)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            EndSoulLinks(map, target);
    }

    /// <summary>SP_KAUTE (kaute.cpp): give SP for HP to a linked player.</summary>
    public sealed class Kaute() : SkillImpl(SP_KAUTE)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.Character.Hp >= 30 * p.Character.MaxHp / 100) return true;
            UnitSkill.Fail(p, SkillId, (SkillFail)10);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && !SoulLinkerSkills.LinkTargetOk(map, sd, target, soulUnity: true))
            {
                SoulLinkerSkills.SelfStun(map, src, lv);
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (!StatusChange.Charge(map, src, Combat.MaxHp(src) * (10 + 2 * lv) / 100, 0))
            {
                if (src is Player p) UnitSkill.Fail(p, SkillId, (SkillFail)10);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillHelpers.Heal(map, target, 0, Combat.StatusOf(target).MaxSp * (10 + 2 * lv) / 100);
        }
    }

    /// <summary>status_change_start values (status.cpp:12760-12800).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case SoulReaperSc.SoulGolem: val2 = 60 * val1; val3 = 15 + 5 * val1; break;
            case SoulReaperSc.SoulShadow: val2 = (1 + val1) / 2; val3 = 10 + 2 * val1; break;
            case SoulReaperSc.SoulFalcon: val2 = 10 * val1; val3 = val1 >= 3 ? 13 : 10; break; // the >= 5 branch is never reached
            case SoulReaperSc.SoulFairy: val2 = 10 * val1; val3 = val1 >= 3 ? 7 : 5; break;
            case SoulReaperSc.SoulUnity: tickTime = 3000; val4 = (int)(tick / tickTime); break;
            case SoulReaperSc.SoulDivision: val2 = 10 * val1; break;
            case SoulReaperSc.SoulReaper: val2 = 10 + 5 * val1; break;
            case SoulReaperSc.SoulCollect:
                val2 = 5 + 3 * val2;
                val3 = tick > 0 ? (int)tick : 60000;
                tickTime = val3;
                tick = StatusChange.Infinite;
                break;
            case SoulReaperSc.SpSha: val2 = 50; break;
        }
    }

    /// <summary>status_change_timer (status.cpp:15092-15107).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case SoulReaperSc.SoulUnity:
                if (--e.Val4 < 0 || map.Find(e.Val2) is not { IsDead: false } caster || !Combat.CheckDistance(bl, caster, 11)) return 0;
                SkillHelpers.Heal(map, bl, 150 * e.Val1, 0);
                return 3000;
            case SoulReaperSc.SoulCollect:
                if (bl is Player sd) SoulBalls.Add(map, sd, 1, e.Val2);
                return e.Val3;
        }
        return null;
    }

    /// <summary>SC_SOULUNITY's end (status.cpp:13608-13617): the caster's slot is free again.</summary>
    public static void SoulUnityEnded(MapInstance map, StatusChangeEntry e)
    {
        if (map.Find(e.Val2) is Player sd && e.Val3 is >= 0 and < MaxUnitedSouls) UnitedSouls(sd)[e.Val3] = 0;
    }

    /// <summary>battle_calc_damage (battle.cpp:2013-2016): a target with SC_SOULREAPER may gain a soul when hit.</summary>
    public static void ReaperSoul(MapInstance map, Unit target)
    {
        if (target is Player sd && sd.Sc.Get(SoulReaperSc.SoulReaper) is { } r && map.Random.Next(100) < r.Val2)
            SoulBalls.Add(map, sd, 1, 5 + 3 * SkillTree.Check(sd, SP_SOULENERGY));
    }
}
