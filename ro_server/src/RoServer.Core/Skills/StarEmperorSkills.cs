// Star Emperor (SJ_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/taekwon/skill_factory_taekwon.cpp, fullmoonkick.cpp, newmoonkick.cpp, flashkick.cpp,
//   staremperoradvent.cpp, novaexplosion.cpp, fallingstar.cpp, gravitycontrol.cpp, bookofcreatingstar.cpp,
//   documentofsunmoonandstar.cpp, solarburst.cpp, prominencekick.cpp;
//   skill.cpp:8454 (SJ_SOLARBURST needs the Prominence Kick window), 8940-8957 (Full Moon Kick needs SC_NEWMOON; the
//   map_flag_vs skills), 2494-2497 (skill_combo: Prominence Kick opens Solar Burst), 6690-6693 (UNT_CREATINGSTAR),
//   7738 (leaving it ends SC_CREATINGSTAR);
//   status.cpp:12708-12760 (stance, light, new moon, falling star, creating star values), 13598-13606 (SC_FLASHKICK
//   end frees the mark), 15069-15090 (SC_NEWMOON, SC_CREATINGSTAR timers); battle.cpp:1401-1411 (SC_DIMENSION1/2
//   shields), 6579-6585 (SJ_NOVAEXPLOSING misc damage, Battle/MiscAttack.cs), 7583-7588 (SC_FALLINGSTAR autocast).
// SC_NEWMOON ends after 7 attacks (Combat.BattleWeaponAttack) or with another skill (UnitSkill.ShowOnCast).
// Left out: SC_GRAVITYCONTROL's fall damage at the end (a skill of the PvP maps), the stellar mark cleanup on logout.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>status.hpp sc_type of the Star Emperor statuses.</summary>
public static class StarEmperorSc
{
    public const int LightOfMoon = 706, LightOfSun = 707, LightOfStar = 708, LunarStance = 709, UniverseStance = 710,
        SunStance = 711, FlashKick = 712, NewMoon = 713, StarStance = 714, Dimension = 715, Dimension1 = 716,
        Dimension2 = 717, CreatingStar = 718, FallingStar = 719, NovaExplosing = 720, GravityControl = 721;
}

public static class StarEmperorSkills
{
    public const int SJ_LIGHTOFMOON = 2574, SJ_LUNARSTANCE = 2575, SJ_FULLMOONKICK = 2576, SJ_LIGHTOFSTAR = 2577,
        SJ_STARSTANCE = 2578, SJ_NEWMOONKICK = 2579, SJ_FLASHKICK = 2580, SJ_STAREMPEROR = 2581, SJ_NOVAEXPLOSING = 2582,
        SJ_UNIVERSESTANCE = 2583, SJ_FALLINGSTAR = 2584, SJ_GRAVITYCONTROL = 2585, SJ_BOOKOFDIMENSION = 2586,
        SJ_BOOKOFCREATINGSTAR = 2587, SJ_DOCUMENT = 2588, SJ_PURIFY = 2589, SJ_LIGHTOFSUN = 2590, SJ_SUNSTANCE = 2591,
        SJ_SOLARBURST = 2592, SJ_PROMINENCEKICK = 2593, SJ_FALLINGSTAR_ATK = 2594, SJ_FALLINGSTAR_ATK2 = 2595;

    private const int MaxStellarMarks = 5; // pc.hpp MAX_STELLAR_MARKS
    /// <summary>sd->stellar_mark[]: the targets each player marked with Flash Kick.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, int[]> Marks = new();
    public static int[] StellarMarks(Player sd) => Marks.GetValue(sd, _ => new int[MaxStellarMarks]);

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { SJ_LUNARSTANCE, SJ_STARSTANCE, SJ_SUNSTANCE, SJ_UNIVERSESTANCE }) add(new StatusSkillImpl(id, true));
        foreach (var id in new[] { SJ_LIGHTOFMOON, SJ_LIGHTOFSTAR, SJ_LIGHTOFSUN }) add(new StatusSkillImpl(id));
        add(new VsStatus(SJ_BOOKOFDIMENSION));
        add(new VsStatus(SJ_FALLINGSTAR, vs: false));
        add(new LightKick(SJ_FULLMOONKICK, 1000, 100, StarEmperorSc.LightOfMoon));
        add(new LightKick(SJ_SOLARBURST, 900, 220, StarEmperorSc.LightOfSun));
        add(new LightKick(SJ_FALLINGSTAR_ATK, 0, 100, StarEmperorSc.LightOfStar));
        add(new LightKick(SJ_FALLINGSTAR_ATK2, 0, 100, StarEmperorSc.LightOfStar));
        add(new NewMoonKick());
        add(new ProminenceKick());
        add(new FlashKickSkill());
        add(new StarEmperorAdvent());
        add(new NovaExplosion());
        add(new GravityControl());
        add(new BookOfCreatingStar());
        add(new Document());
    }

    /// <summary>The map_flag_vs requirement of skill.cpp:8946-8956 (SP_SOULDIVISION and SP_SOULEXPLOSION too).</summary>
    public static bool VsOnly(MapInstance map, Player sd, int skillId)
    {
        if (map.World is { } w && WoeBattle.FlagVs(w, map.Name)) return true;
        UnitSkill.Fail(sd, skillId);
        return false;
    }

    public sealed class VsStatus(int skillId, bool vs = true) : StatusSkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => !vs || VsOnly(map, p, SkillId);
    }

    /// <summary>The light-boosted kicks: ratio, RE_LVL_DMOD(100), then + val2% of the matching SC_LIGHTOF*.</summary>
    public sealed class LightKick(int skillId, int ratioBase, int ratioLv, int light) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += ratioBase + ratioLv * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit.Sc.Get(light) is { } l) ratio += ratio * l.Val2 / 100;
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (SkillId == SJ_FULLMOONKICK && !p.Sc.Has(StarEmperorSc.NewMoon)) { UnitSkill.Fail(p, SkillId); return false; }
            if (SkillId == SJ_SOLARBURST && p.Sc.Get(MonkSc.Combo) is not { Val1: SJ_PROMINENCEKICK }) return false; // skill.cpp:8454
            return true;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == SJ_FULLMOONKICK) StatusChange.ScStart1(map, src, target, Sc.Blind, 15 + 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillId is not (SJ_FALLINGSTAR_ATK)) return base.SplashDamage(map, src, target, lv, tick, flag);
            // fallingstar.cpp: only the targets marked by this caster (or by a monster's Flash Kick)
            if (target.Sc.Get(StarEmperorSc.FlashKick) is not { } fk) return 0;
            if (src is Player sd ? fk.Val4 != 1 || !StellarMarks(sd).Contains(target.Id) : fk.Val4 != 2) return 0;
            var dmg = base.SplashDamage(map, src, target, lv, tick, flag);
            UnitSkill.CastEndDamageId(map, src, target, SJ_FALLINGSTAR_ATK2, lv, tick, 0);
            return dmg;
        }
    }

    /// <summary>SJ_NEWMOONKICK (newmoonkick.cpp): toggles SC_NEWMOON and kicks.</summary>
    public sealed class NewMoonKick() : SplashSkillImpl(SJ_NEWMOONKICK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 600 + 100 * lv;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (target.Sc.Has(StarEmperorSc.NewMoon)) { StatusChange.End(map, target, StarEmperorSc.NewMoon); return; }
            StatusChange.ScStart1(map, src, target, StarEmperorSc.NewMoon, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SJ_PROMINENCEKICK (prominencekick.cpp): two hits on each target, the second one fire.</summary>
    public sealed class ProminenceKick() : SplashSkillImpl(SJ_PROMINENCEKICK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 50 + 50 * lv;

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dmg = base.SplashDamage(map, src, target, lv, tick, flag);
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag | 8 | SkillFlag.Animation);
            return dmg;
        }
    }

    /// <summary>skill_combo for SJ_PROMINENCEKICK (skill.cpp:2494-2497): opens the Solar Burst window.</summary>
    public static bool OpensCombo(Player sd, int skillId) => skillId == SJ_PROMINENCEKICK && SkillTree.Check(sd, SJ_SOLARBURST) > 0;

    /// <summary>SJ_FLASHKICK (flashkick.cpp): kick and mark up to 5 targets for Falling Star.</summary>
    public sealed class FlashKickSkill() : SkillImpl(SJ_FLASHKICK)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var sd = src as Player;
            if (target is not (Player or Mob) || src is not (Player or Mob))
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId, (SkillFail)10);
                return;
            }
            if (target.Sc.Get(StarEmperorSc.FlashKick) is { } fk && fk.Val1 != src.Id)
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId, (SkillFail)10);
                _noConsume = true;
                return;
            }
            if (sd is not null)
            {
                var marks = StellarMarks(sd);
                var i = Array.IndexOf(marks, target.Id);
                if (i < 0) i = Array.IndexOf(marks, 0);
                if (i < 0)
                {
                    UnitSkill.Fail(sd, SkillId, (SkillFail)10);
                    _noConsume = true;
                    return;
                }
                if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag) > 0)
                {
                    marks[i] = target.Id;
                    StatusChange.ScStart4(map, src, target, StarEmperorSc.FlashKick, 100, src.Id, i, lv, 1, UnitSkill.Time(map, SkillId, lv));
                }
            }
            else if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag) > 0)
                StatusChange.ScStart4(map, src, target, StarEmperorSc.FlashKick, 100, 0, 0, lv, 2, UnitSkill.Time(map, SkillId, lv));
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    /// <summary>SC_FLASHKICK's end (status.cpp:13598-13606): the caster's mark slot is free again.</summary>
    public static void FlashKickEnded(MapInstance map, StatusChangeEntry e)
    {
        if (e.Val4 == 1 && map.Find(e.Val1) is Player sd && e.Val2 is >= 0 and < MaxStellarMarks) StellarMarks(sd)[e.Val2] = 0;
    }

    /// <summary>SJ_STAREMPEROR (staremperoradvent.cpp): with SC_DIMENSION it turns into two shields.</summary>
    public sealed class StarEmperorAdvent() : SplashSkillImpl(SJ_STAREMPEROR)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => VsOnly(map, p, SkillId);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 700 + 200 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Silence, 50 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src.Sc.Has(StarEmperorSc.Dimension))
            {
                if (src is Player sd)
                {
                    SpiritBalls.Del(map, sd, sd.SkillState.SpiritBall);
                    var maxSp = Combat.StatusOf(src).MaxSp;
                    var t = UnitSkill.Time2(map, SJ_BOOKOFDIMENSION, 1);
                    StatusChange.ScStart2(map, src, target, StarEmperorSc.Dimension1, 100, lv, maxSp, t);
                    StatusChange.ScStart2(map, src, target, StarEmperorSc.Dimension2, 100, lv, maxSp, t);
                }
                StatusChange.End(map, src, StarEmperorSc.Dimension);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SJ_NOVAEXPLOSING (novaexplosion.cpp): misc damage; without SC_DIMENSION a short skill block.</summary>
    public sealed class NovaExplosion() : SkillImpl(SJ_NOVAEXPLOSING)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => VsOnly(map, p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);
            if (src.Sc.Has(StarEmperorSc.Dimension)) StatusChange.End(map, src, StarEmperorSc.Dimension);
            else StatusChange.ScStart1(map, src, src, StarEmperorSc.NovaExplosing, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>SJ_GRAVITYCONTROL (gravitycontrol.cpp): lift the target; val2 is the fall damage.</summary>
    public sealed class GravityControl() : SkillImpl(SJ_GRAVITYCONTROL)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => VsOnly(map, p, SkillId);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = Combat.StatusOf(src);
            var t = Combat.StatusOf(target);
            var fall = s.Batk + s.Rhw.Atk - t.Def2;
            fall += target is Player tp ? tp.Status.Weight / 10 - t.Def : 50 * Combat.Side(src).Level - t.Def;
            fall = Math.Max(1, fall);
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, StarEmperorSc.GravityControl, 100, lv, fall, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>SJ_BOOKOFCREATINGSTAR (bookofcreatingstar.cpp): the star field; standing in it gets SC_CREATINGSTAR.</summary>
    public sealed class BookOfCreatingStar() : SkillImpl(SJ_BOOKOFCREATINGSTAR)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => VsOnly(map, p, SkillId);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // flag |= 1 only keeps the ammo; skill_unitsetting gets 0 (bookofcreatingstar.cpp:10-11)
    }

    /// <summary>UNT_CREATINGSTAR (skill.cpp:6690-6693).</summary>
    public static bool CreatingStarOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl)
    {
        if (g.SkillId != SJ_BOOKOFCREATINGSTAR) return false;
        if (!bl.Sc.Has(StarEmperorSc.CreatingStar) && SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy))
            StatusChange.ScStart4(map, ss, bl, StarEmperorSc.CreatingStar, 100, g.SkillLv, ss.Id, u.Id, 0, g.Limit);
        return true;
    }

    /// <summary>SJ_DOCUMENT (documentofsunmoonandstar.cpp): forget the felt maps, the hated monsters or both.</summary>
    public sealed class Document() : SkillImpl(SJ_DOCUMENT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd)
            {
                if (lv is 1 or 3) TaekwonSkills.ResetFeel(map, sd);
                if (lv is 2 or 3) TaekwonSkills.ResetHate(map, sd);
                TaekwonSkills.StarSkill(sd, "", 0, 0, 30); // clif_feel_hate_reset
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>status_change_start values (status.cpp:12708-12760).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case StarEmperorSc.SunStance or StarEmperorSc.LunarStance or StarEmperorSc.UniverseStance:
                val2 = 2 + val1;
                tick = StatusChange.Infinite;
                break;
            case StarEmperorSc.StarStance:
                val2 = 4 + 2 * val1;
                tick = StatusChange.Infinite;
                break;
            case StarEmperorSc.Dimension1 or StarEmperorSc.Dimension2:
                if (bl is Player sd) SpiritBalls.Add(map, sd, UnitSkill.Time2(map, SJ_BOOKOFDIMENSION, 1), 2);
                break;
            case StarEmperorSc.NewMoon:
                val2 = 7;
                tickTime = 1000;
                val4 = (int)(tick / tickTime);
                break;
            case StarEmperorSc.FallingStar:
                val2 = 8 + 2 * (1 + val1) / 2 + (val1 >= 7 ? 1 : 0);
                break;
            case StarEmperorSc.CreatingStar:
                tickTime = 500;
                val4 = (int)(tick / tickTime);
                break;
            case StarEmperorSc.LightOfSun or StarEmperorSc.LightOfMoon or StarEmperorSc.LightOfStar:
                val2 = 5 * val1;
                break;
        }
    }

    /// <summary>status_change_timer (status.cpp:15069-15090).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        switch (e.Type)
        {
            case StarEmperorSc.NewMoon:
                if (--e.Val4 >= 0 && StatusChange.Charge(map, bl, 0, 1)) return 1000;
                return 0;
            case StarEmperorSc.CreatingStar:
                if (--e.Val4 < 0 || map.Find(e.Val2) is not { IsDead: false } caster) return 0;
                SkillAttack.Attack(map, BattleFlagType.Weapon, caster, caster, bl, SJ_BOOKOFCREATINGSTAR, e.Val1, now, 0, e.Val3);
                return 500;
        }
        return null;
    }

    /// <summary>battle_status_block_damage's dimension shields (battle.cpp:1401-1411).</summary>
    public static bool DimensionBlocks(MapInstance map, Unit target, long damage)
    {
        if (damage <= 0) return false;
        foreach (var type in new[] { StarEmperorSc.Dimension1, StarEmperorSc.Dimension2 })
        {
            if (target.Sc.Get(type) is not { } d) continue;
            d.Val2 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
            if (d.Val2 <= 0) StatusChange.End(map, target, type);
            return true;
        }
        return false;
    }

    /// <summary>battle_weapon_attack's SC_FALLINGSTAR autocast (battle.cpp:7583-7588).</summary>
    public static void FallingStarAutocast(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src.Sc.Get(StarEmperorSc.FallingStar) is not { } fs || map.Random.Next(100) >= fs.Val2) return;
        var lv = src is Player sd ? Math.Max(1, SkillTree.Check(sd, SJ_FALLINGSTAR)) : fs.Val1;
        UnitSkill.CastEndNoDamageId(map, src, target, SJ_FALLINGSTAR_ATK, lv, tick, 0);
    }
}
