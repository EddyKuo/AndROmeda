// The Taekwon family hooks (Taekwon, Star Gladiator, Soul Linker, Star Emperor, Soul Reaper) and the Doram ones:
// the shared status, battle, combo and skill unit code calls these with one line each, so the jobs stay in their own
// files (TaekwonSkills.cs, SoulLinkerSkills.cs, StarEmperorSkills.cs, SoulReaperSkills.cs, SummonerSkills.cs).
// Ported from rathena (commit 1c33058), GPL-3.0; each job file names its lines. The calc parts here:
//   status.cpp:6773 (SC_SPURT +10 STR), 6876-6877 (SC_ARCLOUSEDASH AGI), 7408-7411 (Catnip Powder, Chattering WATK),
//   7711-7736 (Grooming FLEE, Hiss / Doram FLEE2), 7802 / 7876-7889 (SC_SKE, SC_SKA, SC_SUN_COMFORT DEF),
//   8104 / 8126-8127 (SC_SWOO, SC_CATNIPPOWDER slow), 8181-8184 (SC_ARCLOUSEDASH, SC_DORAM_WALKSPEED haste),
//   8858-8859 (SC_SHADOWWEAPON / SC_GHOSTWEAPON element); battle.cpp:1872-1873 (SC_SU_STOOP -90%).
// The soul links of the Soul Reaper (status.cpp:12748-12775 values): SC_SOULGOLEM DEF 7834-7835 / MDEF 7964-7965,
//   SC_SOULSHADOW CRIT 7527-7528 / ASPD 8387-8388 (status_calc_fix_aspd), SC_SOULFALCON WATK 7414-7415 / HIT
//   7593-7594, SC_SOULFAIRY MATK 7458-7459 / variable cast skill.cpp:10340-10341. SC_NYANGGRASS DEF / MDEF
//   7765-7770 / 7935-7940. SC_SOULDIVISION's val2 (12776-12778) is read nowhere in rathena, so it does nothing.
// The B3 / B4 fourth jobs (Sky Emperor, Soul Ascetic, Spirit Handler) can use TaekwonSkills.IsKick / StanceTrigger,
// SoulLinkerSkills.HasSpirit / LinkTargetOk, SoulBalls.Add / Del, SoulReaperSkills.UsesSouls and the Sc classes.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class TaekwonHooks
{
    public static void Register(Action<SkillImpl> add)
    {
        TaekwonSkills.Register(add);
        SoulLinkerSkills.Register(add);
        StarEmperorSkills.Register(add);
        SoulReaperSkills.Register(add);
        SoulAsceticSkills.Register(add); // SOA_* (Skills/SoulAsceticSkills.cs)
        SummonerSkills.Register(add);
    }

    // ---- status_change_start / end / timer (ThirdJobHooks.cs) ----

    public static bool? Check(MapInstance map, Unit bl, int type, int val2)
    {
        if (type == TaekwonSc.Spirit && val2 != 0 && !SoulLinkerSkills.SpiritFits(map, bl, val2)) return false;
        return null;
    }

    public static void Start(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        TaekwonSkills.StartValues(map, bl, type, ref val2, ref val3, ref val4, ref tick);
        SoulLinkerSkills.StartValues(bl, type, val1, ref val2, ref val3, ref val4, ref tick);
        StarEmperorSkills.StartValues(map, bl, type, val1, ref val2, ref val4, ref tick, ref tickTime);
        SoulReaperSkills.StartValues(type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        SoulAsceticSkills.StartValues(map, src, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // status.cpp:12970-12990
        SkyEmperorSkills.StartValues(type, ref val4, tick, ref tickTime); // SC_STAR_BURST (status.cpp:13007-13010)
        SummonerSkills.StartValues(map, src, bl, type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case TaekwonSc.Run: TaekwonSkills.RunEnded(map, bl, e); break;
            case TaekwonSc.Warm: TaekwonSkills.WarmEnded(map, bl, e); break;
            case StarEmperorSc.FlashKick: StarEmperorSkills.FlashKickEnded(map, e); break;
            case SoulReaperSc.SoulUnity: SoulReaperSkills.SoulUnityEnded(map, e); break;
            case SoulReaperSc.SoulEnergy: SoulBalls.EnergyEnded(map, bl); break;
            case TaekwonSc.Spirit: SoulLinkerSkills.SpiritChanged(map, bl); break;
        }
    }

    /// <summary>After a status started (SkillStatusHooks.AfterStart): SC_SPIRIT rebuilds the skill tree.</summary>
    public static void AfterStart(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == TaekwonSc.Spirit) SoulLinkerSkills.SpiritChanged(map, bl);
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now) =>
        StarEmperorSkills.Tick(map, bl, e, now) ?? SoulReaperSkills.Tick(map, bl, e) ?? SummonerSkills.Tick(map, bl, e)
        ?? SoulAsceticSkills.Tick(map, bl, e) ?? SkyEmperorSkills.Tick(map, bl, e, now); // SC_TALISMAN_OF_PROTECTION, SC_STAR_BURST

    // ---- status calc (Status/StatusChangeCalc.cs) ----

    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        SoulLinkerSkills.Stats(sc, s);
        if (sc.Has(TaekwonSc.Spurt)) s.Str += 10;
        if (sc.Get(SummonerSc.ArclouseDash) is { } ad) s.Agi += ad.Val2;
    }

    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        if (sc.Has(TaekwonSc.Ske)) { s.Def /= 2; s.Def2 -= s.Def2 * 50 / 100; }
        if (sc.Get(TaekwonSc.SunComfort) is { } sun) s.Def2 += sun.Val2;
        if (sc.Has(TaekwonSc.Ska)) s.Def2 += 80; // RENEWAL
        if (sc.Get(TaekwonSc.MoonComfort) is { } moon) s.Flee += moon.Val2;
        if (sc.Get(SummonerSc.Grooming) is { } gr) s.Flee += gr.Val2;
        if (sc.Get(SummonerSc.Hiss) is { } hiss) s.Flee2 += hiss.Val2 * 10;
        if (sc.Get(SummonerSc.DoramFlee2) is { } df) s.Flee2 += df.Val1;
        if (sc.Get(SoulReaperSc.SoulGolem) is { } golem) { s.Def += golem.Val2; s.Mdef += golem.Val3; }
        if (sc.Get(SoulReaperSc.SoulFalcon) is { } falcon) s.Hit += falcon.Val3;
        SoulAsceticSkills.Derived(sc, s); // the talismans' P.ATK / S.MATK (status.cpp:8568-8569, 8603-8606)
    }

    public static int Watk(StatusChanges sc, int watk)
    {
        if (sc.Empty) return 0;
        var add = 0;
        if (sc.Get(SummonerSc.CatnipPowder) is { } cp) add += watk * cp.Val2 / 100;
        if (sc.Get(SummonerSc.Chattering) is { } ch) add += ch.Val2;
        if (sc.Get(SoulReaperSc.SoulFalcon) is { } falcon) add += falcon.Val2;
        return add;
    }

    /// <summary>status_calc_critical: SC_SOULSHADOW (status.cpp:7527-7528), cri in tenths.</summary>
    public static int Critical(StatusChanges sc) => sc.Get(SoulReaperSc.SoulShadow) is { } e ? 10 * e.Val3 : 0;

    /// <summary>status_calc_pseudobuff_matk: SC_SOULFAIRY (status.cpp:7458-7459).</summary>
    public static int Matk(StatusChanges sc) => sc.Get(SoulReaperSc.SoulFairy)?.Val2 ?? 0;

    /// <summary>status_calc_fix_aspd: SC_SOULSHADOW takes 10 * val2 off the attack motion (status.cpp:8387-8388).</summary>
    public static int FixAspd(StatusChanges sc) => sc.Get(SoulReaperSc.SoulShadow) is { } e ? 10 * e.Val2 : 0;

    /// <summary>skill_castfix_sc's VARCAST_REDUCTION of SC_SOULFAIRY (skill.cpp:10340-10341); 0 = none.</summary>
    public static int VarCastReduction(StatusChanges sc) => sc.Get(SoulReaperSc.SoulFairy)?.Val3 ?? 0;

    /// <summary>status_calc_def / status_calc_mdef: SC_NYANGGRASS returns 0 for a player, half for others
    /// (status.cpp:7765-7770, 7935-7940). def0 / mdef0 are the values the functions started from.</summary>
    public static void NyangGrassDefs(StatusChanges sc, StatusData s, bool isPc, int def0, int mdef0)
    {
        if (!sc.Has(SummonerSc.NyangGrass)) return;
        s.Def = isPc ? 0 : def0 / 2;
        s.Mdef = isPc ? 0 : mdef0 / 2;
    }

    public static int Slow(StatusChanges sc)
    {
        if (sc.Empty) return 0;
        var slow = 0;
        if (sc.Has(TaekwonSc.Swoo)) slow = Math.Max(slow, 300);
        if (sc.Get(SummonerSc.CatnipPowder) is { } cp) slow = Math.Max(slow, cp.Val3);
        return slow;
    }

    public static int Haste(StatusChanges sc)
    {
        if (sc.Empty) return 0;
        var haste = 0;
        if (sc.Get(SummonerSc.ArclouseDash) is { } ad) haste = Math.Max(haste, ad.Val3);
        if (sc.Get(SummonerSc.DoramWalkSpeed) is { } dw) haste = Math.Max(haste, dw.Val1);
        return haste;
    }

    /// <summary>status_calc_attack_element: -1 when none of these statuses.</summary>
    public static int AttackElement(StatusChanges sc) => sc.Empty ? -1 : TaekwonSkills.EndowElement(sc);

    // ---- battle ----

    /// <summary>battle_status_block_damage: Tuna Party, the dimension shields, Dodge, Kaupe (battle.cpp:1391-1411, 1596-1614).</summary>
    public static bool BlockDamage(MapInstance map, Unit? src, Unit target, int flag, ref long damage)
    {
        if (target.Sc.Empty) return false;
        SummonerSkills.TunaShield(map, target, ref damage);
        if (StarEmperorSkills.DimensionBlocks(map, target, damage)) return true;
        if (target.Sc.Has(TaekwonSc.Dodge) && ((flag & 0x40) != 0 || target.Sc.Has(TaekwonSc.Spurt)) && map.Random.Next(100) < 20) // BF_LONG
        {
            UnitSkill.NoDamage(map, target, target, TaekwonSkills.TK_DODGE, 1);
            if (src is not null) TaekwonSkills.StartKickWindow(map, target, TaekwonSkills.TK_JUMPKICK, src.Id, 1, 2000);
            return true;
        }
        return SoulLinkerSkills.KaupeBlocks(map, target);
    }

    /// <summary>battle_calc_damage's tsc reductions: SC_SU_STOOP (battle.cpp:1872-1873).</summary>
    public static long TargetDamage(Unit target, long damage) =>
        damage > 0 && target.Sc.Has(SummonerSc.SuStoop) ? damage - damage * 90 / 100 : damage;

    /// <summary>battle_weapon_attack before the calc: SC_KAAHI (battle.cpp:7332-7338).</summary>
    public static void BeforeWeaponHit(MapInstance map, Unit target) => SoulLinkerSkills.Kaahi(map, target);

    /// <summary>battle_weapon_attack after the hit: SC_FALLINGSTAR (battle.cpp:7583-7588).</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, long tick) =>
        StarEmperorSkills.FallingStarAutocast(map, src, target, tick);

    // ---- combos (Skills/MonkSkills.cs Combo) ----

    public static int IsCombo(int skillId) => TaekwonSkills.IsKick(skillId) || skillId == StarEmperorSkills.SJ_SOLARBURST ? 1 : 0;

    /// <summary>skill_combo's Taekwon part: true when it handled ending the window.</summary>
    public static bool EndsCombo(MapInstance map, Unit src, int skillId) => TaekwonSkills.EndsKickWindow(map, src, skillId);

    // ---- skill units (Skills/SkillUnits.cs) ----

    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick) =>
        TaekwonSkills.WarmOnPlace(map, g, u, ss, bl, tick) || StarEmperorSkills.CreatingStarOnPlace(map, g, u, ss, bl)
        || SummonerSkills.FieldOnPlace(map, g, ss, bl);

    /// <summary>skill_unit_onleft: off Nyang Grass and the creating star field the status ends (skill.cpp:7738-7747).</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        foreach (var (skillId, type) in new[] { (SummonerSkills.SU_NYANGGRASS, SummonerSc.NyangGrass),
                     (StarEmperorSkills.SJ_BOOKOFCREATINGSTAR, StarEmperorSc.CreatingStar),
                     (SoulAsceticSkills.SOA_TOTEM_OF_TUTELARY, SoulAsceticSc.TotemOfTutelary) }) // skill.cpp:7635-7636
            if (bl.Sc.Has(type) && !SkillUnits.Groups(map).Any(g => g.SkillId == skillId && g.Units.Any(c => c.Alive && c.Covers(bl.X, bl.Y))))
                StatusChange.End(map, bl, type);
    }

    public static void OnDelGroup(MapInstance map, SkillUnitGroup g) => TaekwonSkills.WarmGroupDeleted(map, g);

    // ---- casting (Skills/MonkSkills.cs sphere checks) ----

    public static bool UsesSouls(int skillId) => SoulReaperSkills.UsesSouls(skillId);

    /// <summary>The castbegin soul check also covers SOA_EXORCISM_OF_MALICIOUS_SOUL, which consumption does not (skill.cpp:9283, 9630-9645).</summary>
    public static bool ChecksSouls(int skillId) => UsesSouls(skillId) || SoulAsceticSkills.ChecksSouls(skillId);
}
