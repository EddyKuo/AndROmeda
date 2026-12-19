// Third-job skills that had no class yet. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/other/skill_factory_other.cpp (ALL_FULL_THROTTLE as StatusSkillImpl);
//   src/map/skills/mage/elementalshield.cpp (SO_ELEMENTAL_SHIELD);
//   src/map/skills/archer/poemofthenetherworld.cpp (WM_POEMOFNETHERWORLD), improvisedsong.cpp (WM_RANDOMIZESPELL);
//   src/map/skills/merchant/illusiondoping.cpp (GN_ILLUSIONDOPING, SkillImplRecursiveDamageSplash);
//   src/map/skills/thief/emergencyescape.cpp (SC_ESCAPE);
//   src/map/skill.cpp:4443-4445 (a self skill with a unit is placed on the caster), 4970-4976 (SC_ESCAPE goes to
//     skill_castend_pos), 5866-5872 (SC_ESCAPE's trap item), 6238-6240 (its unit HP), 6997 (it does not snare the caster),
//     7385-7392 (UNT_NETHERWORLD), 11786-11792 (the snared unit is let go when the unit goes);
//   src/map/status.cpp:6803-7152 (SC_FULL_THROTTLE +val3 % stats), 7581-7582 (SC_ILLUSIONDOPING HIT), 8122-8123 and
//     8179-8180 (SC_REBOUND slow, SC_FULL_THROTTLE haste), 9786-9789 (SC_NETHERWORLD tick_def2), 12455-12464
//     (SC_FULL_THROTTLE / SC_REBOUND values), 12524-12526 (SC_ILLUSIONDOPING), 13287-13289 (Full Throttle heals all HP),
//     13925-13934 (SC_FULL_THROTTLE ends into SC_REBOUND), 14951-14964 (their timers). SC_REBOUND stopping regen is in
//     Status/NaturalHeal.cs already.
//
// Coverage:
//   ALL_FULL_THROTTLE     done (+20% stats, 25 haste, full HP, val2 % SP a second, SC_REBOUND afterwards)
//   SO_ELEMENTAL_SHIELD   done (Safety Wall lv + 5 and Pneuma on the caster or each party member in the splash;
//                         the elemental goes)
//   WM_POEMOFNETHERWORLD  done (trap unit: SC_NETHERWORLD on the first enemy, then the trap is used up)
//   WM_RANDOMIZESPELL     done (30 + 10 * lv % to end the Minstrel / Wanderer songs on the target)
//   GN_ILLUSIONDOPING     done (splash, SC_ILLUSIONDOPING -50 HIT then SC_HALLUCINATION)
//   SC_ESCAPE             done (Ankle Snare unit under the caster, backslide, alloy trap given back unused)
// The Netherworld trap has 1 + lv HP (1 a hit, is_infinite_defense) and hits everyone on GvG maps (BCT_ALL).
// The EFST_DEC_AGI icon goes on when Full Throttle ends into SC_REBOUND and off with SC_REBOUND (status.cpp:13924-13933);
// the ActiveInstance limit is SkillUnits.PosMaxCountCheck. SC_REBOUND's timer shows the sweat emotion
// (status.cpp:14958-14963).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>The sc_type values of these skills (status.hpp).</summary>
public static class ThirdJobGapSc
{
    public const int Netherworld = 412, FullThrottle = 559, Rebound = 560, IllusionDoping = 568;
}

public static class ThirdJobGapSkills
{
    public const int UntNetherworld = 0xde; // skill.hpp e_skill_unit_id UNT_NETHERWORLD
    public const int WM_POEMOFNETHERWORLD = 2419, WM_RANDOMIZESPELL = 2424, GN_ILLUSIONDOPING = 5003, SO_ELEMENTAL_SHIELD = 5008,
        SC_ESCAPE = 5010, ALL_FULL_THROTTLE = 5014;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(ALL_FULL_THROTTLE));
        add(new ElementalShield());
        add(new PoemOfTheNetherworld());
        add(new ImprovisedSong());
        add(new IllusionDoping());
        add(new EmergencyEscape());
    }

    public sealed class ElementalShield() : SkillImpl(SO_ELEMENTAL_SHIELD)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || sd.Character.PartyId is not > 0 || (flag & 1) != 0)
            {
                if (sd is not null && sd.Character.PartyId is not > 0)
                {
                    UnitSkill.NoDamage(map, src, target, SkillId, lv);
                    if (sd.Elem is { } ed) ElementalPort.Delete(map, ed); // ST_ELEMENTALSPIRIT2
                }
                SkillUnits.Place(map, target, SkillIds.MG_SAFETYWALL, lv + 5, target.X, target.Y, tick);
                SkillUnits.Place(map, target, SkillIds.AL_PNEUMA, 1, target.X, target.Y, tick);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (sd.Elem is { } e2) ElementalPort.Delete(map, e2);
            // party_foreachsamemap(skill_area_sub, ..., flag|BCT_PARTY|1)
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctParty | 1;
            foreach (var m in map.Units.OfType<Player>().Where(m => m.Character.PartyId == sd.Character.PartyId && !m.IsDead
                         && Combat.CheckDistance(sd, m, range)).ToList())
                UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, f);
        }
    }

    public sealed class PoemOfTheNetherworld() : SkillImpl(WM_POEMOFNETHERWORLD)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is { } g)
                foreach (var u in g.Units) u.Val1 = 1 + lv; // the trap's HP in hits (skill.cpp:6275-6277)
        }
    }

    public sealed class ImprovisedSong() : SkillImpl(WM_RANDOMIZESPELL)
    {
        private static readonly int[] Songs =
        [
            MinstrelSc.SongOfMana, MinstrelSc.DanceWithWug, MinstrelSc.LeradsDew, MinstrelSc.SaturdayNightFever,
            MinstrelSc.BeyondOfWarcry, MinstrelSc.MelodyOfSink, MinstrelSc.UnlimitedHummingVoice,
        ];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (map.Random.Next(100) >= 30 + 10 * lv) return;
            foreach (var sc in Songs) StatusChange.End(map, target, sc);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class IllusionDoping() : SplashSkillImpl(GN_ILLUSIONDOPING)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var time = UnitSkill.Time(map, SkillId, lv);
            if (StatusChange.ScStart1(map, src, target, ThirdJobGapSc.IllusionDoping, 100 - lv * 10, lv, time))
                StatusChange.ScStart1(map, src, target, BardSc.Hallucination, 100, lv, time);
        }
    }

    public sealed class EmergencyEscape() : SkillImpl(SC_ESCAPE)
    {
        // skill.cpp:4970-4976: cast on the caster, it is placed on the caster's cell
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndPos2(map, src, src.X, src.Y, lv, tick, flag);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is { } g)
            {
                foreach (var u in g.Units) u.Val1 = 3500; // the trap's HP (skill.cpp:6238-6240)
                foreach (var id in s.Require.ItemId) // the alloy trap comes back unused (skill.cpp:5866-5872)
                    if (id is 1065 or 7940) { g.ItemId = id; break; }
            }
            Knockback.Blown(map, src, src, s.GetBlewCount(lv), (int)src.Dir, BlownFlag.IgnoreNoKnockback);
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    // ---- skill units ----

    /// <summary>skill_unit_onplace_timer UNT_NETHERWORLD (skill.cpp:7385-7392); true when handled.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl, long tick)
    {
        if (g.SkillId != WM_POEMOFNETHERWORLD || g.UnitId == SkillUnits.UntUsedTraps) return false;
        var gvg = map.World is { } w && WoeBattle.FlagGvg2(w, map.Name);
        // skill_unitsetting: BCT_ALL on GvG maps (skill.cpp:6061-6063)
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, gvg ? SkillFlag.BctAll : SkillFlag.BctEnemy) <= 0) return true;
        var immune = bl is Mob m && (m.Mode & MobMode.StatusImmune) != 0;
        if (!immune || (!gvg && !SkillAttack.CheckTarget(ss, bl, SkillFlag.BctParty)))
        {
            if (!bl.Sc.Has(ThirdJobGapSc.Netherworld))
            {
                StatusChange.ScStart1(map, ss, bl, ThirdJobGapSc.Netherworld, 100, g.SkillLv, UnitSkill.Time2(map, g.SkillId, g.SkillLv));
                g.Limit = tick - g.Tick;
                g.UnitId = SkillUnits.UntUsedTraps;
            }
        }
        return true;
    }

    /// <summary>skill_unit_timer for a Netherworld trap (skill.cpp:12311-12322 expired, 12395-12404 broken): a cell
    /// knocked to 0 HP goes at once when it runs out; otherwise the trap turns into a used trap for 1 s.</summary>
    public static bool NetherworldTimer(MapInstance map, SkillUnitGroup g, long tick, bool expired)
    {
        if (g.UnitId != UntNetherworld) return false;
        if (expired)
            foreach (var u in g.Units.Where(u => u.Alive && u.Val1 <= 0).ToList()) SkillUnits.DelUnit(map, g, u);
        else if (!g.Units.Any(u => u.Alive && u.Val1 <= 0)) return false;
        if (!g.Units.Any(u => u.Alive))
        {
            SkillUnits.DelGroup(map, g);
            return true;
        }
        foreach (var c in g.Units.Where(c => c.Alive))
            map.SendArea(c.X, c.Y, new RoServer.Protocol.ZcSpriteChange2 { Aid = (uint)c.Id, Type = 0, Val = SkillUnits.UntUsedTraps });
        g.Limit = tick - g.Tick + 1000;
        g.UnitId = SkillUnits.UntUsedTraps;
        return true;
    }

    /// <summary>is_infinite_defense (battle.cpp:2895-2899): Reverberation and Netherworld units take 1 damage a hit.</summary>
    public static bool InfiniteDefenseUnit(Unit? u) =>
        u is SkillUnitBl { Group.SkillId: WM_POEMOFNETHERWORLD or MinstrelSkills.NPC_REVERBERATION };

    /// <summary>skill_delunit: the unit Emergency Escape snared is let go (skill.cpp:11786-11792).</summary>
    public static bool ReleasesSnare(int skillId) => skillId == SC_ESCAPE;

    // ---- status ----

    /// <summary>status_get_sc_def's tick_def2 for SC_NETHERWORLD (status.cpp:9786-9789).</summary>
    public static int NetherworldTickDef2(Unit bl) =>
        SkillHelpers.Level(bl) * 20 + (bl is Player p ? p.Character.JobLevel : 1) * 100;

    /// <summary>status_change_start's val setup (status.cpp:12455-12464, 12524-12526).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case ThirdJobGapSc.FullThrottle:
                val2 = val1 == 1 ? 6 : 6 - val1; // % SP a second
                val3 = 20; // +% all stats
                tickTime = 1000;
                val4 = (int)Math.Min(tick / tickTime, int.MaxValue);
                if (Combat.MaxHp(bl) - Combat.Hp(bl) is var missing and > 0) SkillHelpers.Heal(map, bl, missing, 0); // status.cpp:13287-13289
                break;
            case ThirdJobGapSc.Rebound:
                tickTime = 2000;
                val4 = (int)Math.Min(tick / tickTime, int.MaxValue);
                break;
            case ThirdJobGapSc.IllusionDoping:
                val2 = 50; // -HIT
                break;
        }
    }

    /// <summary>status_change_end: Full Throttle leaves the unit Rebounding (status.cpp:13925-13934).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == ThirdJobGapSc.Rebound)
        {
            StatusChange.Icon(map, bl, Efst.DecAgi, false, 0, 0, 0, 0); // clif_status_load(bl, EFST_DEC_AGI, 0) (status.cpp:13931-13933)
            return;
        }
        if (e.Type != ThirdJobGapSc.FullThrottle) return;
        var sec = UnitSkill.Time2(map, ALL_FULL_THROTTLE, e.Val1);
        StatusChange.Icon(map, bl, Efst.DecAgi, true, sec, 0, 0, 0); // the slowed look of SC_REBOUND (status.cpp:13924-13928)
        StatusChange.ScStart1(map, bl, bl, ThirdJobGapSc.Rebound, 100, e.Val1, sec);
    }

    /// <summary>status_change_timer (status.cpp:14951-14964): the next interval, 0 to end, null when not handled.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case ThirdJobGapSc.FullThrottle:
                if (--e.Val4 < 0) return 0;
                if (bl is Player p) // status_percent_damage(bl, bl, 0, val2, false)
                {
                    var sp = Math.Min(p.Character.Sp, Math.Max(1, p.Status.MaxSp * e.Val2 / 100));
                    if (sp > 0) SkillHelpers.Heal(map, p, 0, -sp);
                }
                return 1000;
            case ThirdJobGapSc.Rebound:
                if (--e.Val4 < 0) return 0;
                map.SendArea(bl.X, bl.Y, new Protocol.ZcEmotion { Gid = bl.Id, Type = Units.HomunculusPort.EtSweat }); // clif_emotion(*bl, ET_SWEAT)
                return 2000;
        }
        return null;
    }

    /// <summary>SC_FULL_THROTTLE: +val3 % to each stat (status.cpp:6803-7152).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty || sc.Get(ThirdJobGapSc.FullThrottle) is not { } ft) return;
        s.Str += s.Str * ft.Val3 / 100; s.Agi += s.Agi * ft.Val3 / 100; s.Vit += s.Vit * ft.Val3 / 100;
        s.Int += s.Int * ft.Val3 / 100; s.Dex += s.Dex * ft.Val3 / 100; s.Luk += s.Luk * ft.Val3 / 100;
    }

    /// <summary>SC_ILLUSIONDOPING: -val2 HIT (status.cpp:7581-7582).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (!sc.Empty && sc.Get(ThirdJobGapSc.IllusionDoping) is { } d) s.Hit -= d.Val2;
    }

    /// <summary>SC_REBOUND slows by 25 (status.cpp:8122-8123).</summary>
    public static int Slow(StatusChanges sc) => !sc.Empty && sc.Has(ThirdJobGapSc.Rebound) ? 25 : 0;

    /// <summary>SC_FULL_THROTTLE hastes by 25 (status.cpp:8179-8180).</summary>
    public static int Haste(StatusChanges sc) => !sc.Empty && sc.Has(ThirdJobGapSc.FullThrottle) ? 25 : 0;
}
