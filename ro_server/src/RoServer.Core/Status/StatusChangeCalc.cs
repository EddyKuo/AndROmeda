// What active status changes do to a unit's status. Ported from rathena src/map/status.cpp
// (commit 1c33058), GPL-3.0: status_calc_str 6752-6826, status_calc_agi 6827-6899,
// status_calc_int 6961-7038, status_calc_dex 7039-7113, status_calc_luk 7114-7174,
// status_calc_hit 7544-7611, status_calc_def 7748-7856, status_calc_def2 7857-7922,
// status_calc_mdef 7923-7980, status_calc_speed 8018-8215, status_calc_aspd 8300-8360 (the
// SC_INCREASEAGI bonus), status_calc_element 8769-8800, and for monsters the stat-to-derived
// deltas of status_calc_bl_main 6005-6070 (hit, flee, def2 from dex/luk/agi/vit changes).
// Only the statuses this milestone starts are handled; the long SC_* lists of each function are
// not ported otherwise. battle_get_atkpercent (battle.cpp:4355-4398) is here as AtkPercent.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Status;

public static class StatusChangeCalc
{
    /// <summary>The STR..LUK part (status_calc_str..luk). Runs on the totals before derived values.</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        if (sc.Get(Sc.Blessing) is { } bless)
        {
            if (bless.Val2 != 0) { s.Str += bless.Val2; s.Int += bless.Val2; s.Dex += bless.Val2; }
            else { s.Str -= s.Str / 2; s.Int -= s.Int / 2; s.Dex -= s.Dex / 2; }
        }
        if (sc.Get(Sc.Concentrate) is { } conc && !sc.Has(Sc.Quagmire)) // status.cpp:6836, 7048
        {
            s.Agi += (s.Agi - conc.Val3) * conc.Val2 / 100;
            s.Dex += (s.Dex - conc.Val4) * conc.Val2 / 100;
        }
        if (Skills.BardSkills.AllStat(sc) is var nbl and > 0) // RINGNBL_ALLSTAT (status.cpp:6808-6809 ...)
        {
            s.Str += nbl; s.Agi += nbl; s.Vit += nbl; s.Int += nbl; s.Dex += nbl; s.Luk += nbl;
        }
        if (sc.Get(Sc.IncreaseAgi) is { } inc) s.Agi += inc.Val2;
        if (sc.Get(Sc.DecreaseAgi) is { } dec) s.Agi -= dec.Val2;
        s.Agi -= Skills.ArchBishopSkills.AgiDown(sc); // SC_ADORAMUS (status.cpp:6860-6861)
        if (Skills.WarlockSkills.MarshRate(sc) is var marsh and > 0) { s.Agi -= s.Agi * marsh / 100; s.Dex -= s.Dex * marsh / 100; } // SC_MARSHOFABYSS (6862-6863, 7088-7089)
        if (sc.Get(Sc.Quagmire) is { } quag) { s.Agi -= quag.Val2; s.Dex -= quag.Val2; } // status.cpp:6850-6851, 7058-7059
        if (sc.Has(Sc.Gloria)) s.Luk += 30; // status.cpp:7129-7130
        if (sc.Has(ScBattleOrders)) { s.Str += 5; s.Int += 5; s.Dex += 5; } // status.cpp:6765-6766, 6970-6971, 7050-7051
        if (sc.Get(ScStomachache) is { } ache) // a cooked dish gone wrong (status.cpp:6795-7140)
        {
            s.Str -= ache.Val1; s.Agi -= ache.Val1; s.Vit -= ache.Val1; s.Int -= ache.Val1; s.Dex -= ache.Val1; s.Luk -= ache.Val1;
        }
        s.Str += Skills.ClassicGapSkills.Str(sc); // SC_LOUD (status.cpp:6769-6770)
        Skills.ThirdJobHooks2.Stats(sc, s); // SC_INSPIRATION (status.cpp:6793-7138)
        Skills.ThirdJobExtras.Stats(sc, s); // Rune Knight / Guillotine Cross / Sura / Shadow Chaser
        Skills.TaekwonHooks.Stats(sc, s); // SL_HIGH, SC_SPURT, SC_ARCLOUSEDASH (status.cpp:6773-7135)
        Skills.ExpandedJobHooks.Stats(sc, s); // SC_MARINE_FESTIVAL, SC_SANDY_FESTIVAL (status.cpp:7182-7283)
        Skills.NinjaGunHooks.Stats(sc, s); // SC_INCREASING, SC_NEN, SC_SUITON, SC_KYOUGAKU
        Skills.HomunBasicSkills.Stats(sc, s); // SC_CHANGE, SC_DEFENCE (status.cpp:6911-6912, 6937-6938, 6972-6973)
        Skills.LordKnightSkills.Stats(sc, s); // SC_INCALLSTATUS (status.cpp:6761-7126)
        Skills.SniperSkills.Stats(sc, s); // SC_TRUESIGHT +5 (status.cpp:6771-7128)
        s.Str += Skills.StalkerSkills.Str(sc); // SC_CHASEWALK2 (status.cpp:6763-6764)
        Skills.ClownSkills.Stats(sc, s); // SC_MARIONETTE / SC_MARIONETTE2 (status.cpp:6783-7134)
        Skills.ThirdJobGapSkills.Stats(sc, s); // SC_FULL_THROTTLE (status.cpp:6803-7152)
        Skills.GuildActiveSkills.Stats(sc, s); // SC_LEADERSHIP / GLORYWOUNDS / SOULCOLD / HAWKEYES (status.cpp:6767-7055)
        Skills.NpcStatusSkills.Stats(sc, s); // SC_ALL_STAT_DOWN (status.cpp:6813-7162)
        Skills.WeddingRingSkills.Stats(sc, s); // SC_CHEERUP (status.cpp:6805-7153)
        if (sc.Has(659)) { s.Str++; s.Vit++; } // SC_SWORDCLAN (status.cpp:6799-6800, 6929-6930)
        if (sc.Has(660)) { s.Int++; s.Dex++; } // SC_ARCWANDCLAN (7002-7003, 7080-7081)
        if (sc.Has(661)) { s.Int++; s.Luk++; } // SC_GOLDENMACECLAN (7004-7005, 7147-7148)
        if (sc.Has(662)) { s.Agi++; s.Dex++; } // SC_CROSSBOWCLAN (6870-6871, 7082-7083)
        if (sc.Has(663)) { s.Str++; s.Agi++; s.Vit++; s.Int++; s.Dex++; s.Luk++; } // SC_JUMPINGCLAN (6801-7150)
        if (sc.Get(Skills.StarEmperorSc.UniverseStance) is { } universe) // status.cpp:6811-7160
        {
            s.Str += universe.Val2; s.Agi += universe.Val2; s.Vit += universe.Val2;
            s.Int += universe.Val2; s.Dex += universe.Val2; s.Luk += universe.Val2;
        }
        if (sc.Has(Sc.Curse)) s.Luk = 0;
        // strips on monsters (val2 is 0 for players; status.cpp:6933-6934, 7016-7017)
        if (sc.Get(Skills.StripSc.StripArmor) is { } sa) s.Vit -= s.Vit * sa.Val2 / 100;
        if (sc.Get(Skills.StripSc.StripHelm) is { } sh) s.Int -= s.Int * sh.Val2 / 100;
        s.Vit = Math.Clamp(s.Vit, 0, ushort.MaxValue);
        s.Str = Math.Clamp(s.Str, 0, ushort.MaxValue);
        s.Agi = Math.Clamp(s.Agi, 0, ushort.MaxValue);
        s.Int = Math.Clamp(s.Int, 0, ushort.MaxValue);
        s.Dex = Math.Clamp(s.Dex, 0, ushort.MaxValue);
        s.Luk = Math.Clamp(s.Luk, 0, ushort.MaxValue);
    }

    private const int ScBattleOrders = 152, ScStomachache = 427, ScIncAspdRate = 247, ScWatkFood = 212; // status.hpp sc_type

    /// <summary>The non-stat part: hit, DEF, soft DEF, MDEF, element (status_calc_hit/def/def2/mdef/element).</summary>
    private const int ScEternalChaos = 167, ScSka = 225, ScDefSet = 556, ScMdefSet = 557; // status.hpp sc_type

    /// <summary>
    /// SC_DEFSET / SC_MDEFSET: DEF and soft DEF (MDEF and soft MDEF) become val1, unless one of the statuses checked before
    /// them returned first (SC_BERSERK, SC_ETERNALCHAOS, SC_SKA, SC_NYANGGRASS).
    /// </summary>
    // Ported from rathena src/map/status.cpp:7754-7772, 7866-7871, 7928-7942, 7990-7995 (commit 1c33058), GPL-3.0
    private static void DefSet(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        var berserk = sc.Has(ScBerserk);
        var nyang = sc.Has(Skills.SummonerSc.NyangGrass);
        if (sc.Get(ScDefSet) is { } ds)
        {
            if (!berserk && !sc.Has(ScEternalChaos) && !nyang) s.Def = ds.Val1;
            if (!berserk && !sc.Has(ScEternalChaos)) s.Def2 = ds.Val1;
        }
        if (sc.Get(ScMdefSet) is { } ms)
        {
            if (!berserk && !nyang) s.Mdef = ms.Val1;
            if (!berserk && !sc.Has(ScSka)) s.Mdef2 = ms.Val1;
        }
    }

    public static void Derived(StatusChanges sc, StatusData s, bool isPc, int vit)
    {
        if (sc.Empty) return;
        s.Hit += Skills.BardSkills.Hit(sc); // SC_HUMMING (status.cpp:7553-7554)
        s.Flee += Skills.BardSkills.Flee(sc); // SC_WHISTLE (status.cpp:7633-7634)
        s.Flee2 += Skills.BardSkills.Flee2(sc); // SC_WHISTLE (status.cpp:7729-7730)
        if (sc.Get(Sc.SpearQuicken) is { } sq) s.Flee += 2 * sq.Val1; // status.cpp:7666-7667
        if (sc.Get(Skills.SageSc.ViolentGale) is { } gale) s.Flee += gale.Val2; // status.cpp:7637-7638
        if (sc.Get(Skills.RogueSc.CloseConfine) is { } cc) s.Flee += cc.Val3; // status.cpp:7641-7642
        Skills.SniperSkills.HitFlee(sc, s); // SC_TRUESIGHT hit, SC_WINDWALK flee (status.cpp:7551-7552, 7635-7636)
        Skills.NpcStatusSkills.HitFlee(sc, s); // SC_POWERUP, SC_NPC_HALLUCINATIONWALK, SC_AGIUP, SC_WIDEWEB (status.cpp:7567, 7657, 7675-7677)
        Skills.ProfessorSkills.Derived(sc, s); // SC_MINDBREAKER mdef2, SC_SPIDERWEB flee (status.cpp:7677-7678, 7997-7998)
        if (sc.Has(Sc.Blind)) { s.Hit -= s.Hit * 25 / 100; s.Flee -= s.Flee * 25 / 100; } // status.cpp:7569-7570, 7681-7682
        if (sc.Get(Sc.Blessing) is { } bless) s.Hit += bless.Val1 * 2; // status.cpp:7584-7585
        if (sc.Get(Sc.TwoHandQuicken) is { } thq) s.Hit += thq.Val1 * 2; // status.cpp:7586-7587
        if (sc.Get(Sc.Adrenaline) is { } adr) s.Hit += adr.Val1 * 3 + 5; // status.cpp:7588-7589
        s.Hit = Math.Clamp(s.Hit, 1, short.MaxValue);
        int def0 = s.Def, mdef0 = s.Mdef; // what status_calc_def / status_calc_mdef start from (SC_NYANGGRASS)

        var def = s.Def;
        if (sc.Has(Sc.Stone)) def /= 2;
        if (sc.Has(Sc.Freeze)) def /= 2;
        if ((sc.Has(Sc.Poison) || sc.Has(Sc.DPoison)) && !isPc) def = def * 75 / 100;
        if (sc.Get(Sc.SignumCrucis) is { } sig) def -= def * sig.Val2 / 100;
        if (sc.Get(Skills.StripSc.StripShield) is { } ss && !isPc) def -= def * ss.Val2 / 100; // status.cpp:7806-7807
        if (sc.Get(Sc.Provoke) is { } prov && !isPc) def -= def * prov.Val3 / 100;
        if (sc.Has(Skills.RangerSc.Freezing)) def -= def * (isPc ? 30 : 10) / 100; // status.cpp:7810-7811
        def += Skills.BardSkills.Def(sc); // SC_DRUMBATTLE (status.cpp:7774-7775)
        def += Skills.HighPriestSkills.Def(sc); // SC_ASSUMPTIO (status.cpp:7776-7779, RENEWAL)
        if (Skills.BardSkills.NoDef(sc)) def = 0; // SC_ETERNALCHAOS (status.cpp:7756-7757, RENEWAL)
        def = Skills.RangerSkills.CamouflageDef(sc, def); // SC_CAMOUFLAGE (status.cpp:7822-7823)
        s.Def = Math.Clamp(def, short.MinValue, short.MaxValue);

        var def2 = s.Def2;
        if (sc.Get(Sc.Angelus) is { } ang) def2 += vit / 2 * ang.Val2 / 100; // RENEWAL: the VIT part is boosted
        if (sc.Has(Sc.Poison) || sc.Has(Sc.DPoison)) def2 = def2 * 75 / 100;
        if (sc.Get(Sc.Provoke) is { } prov2) def2 -= def2 * prov2.Val3 / 100;
        if (Skills.BardSkills.NoDef(sc)) def2 = 0; // SC_ETERNALCHAOS (status.cpp:7868-7869)
        def2 = Skills.RangerSkills.CamouflageDef(sc, def2); // SC_CAMOUFLAGE (status.cpp:7906-7907)
        s.Def2 = Math.Clamp(def2, 1, short.MaxValue);

        var mdef = s.Mdef;
        if (sc.Get(Sc.Endure) is { } end && end.Val3 == 0) mdef += end.Val4 == 0 ? end.Val1 : 1;
        if (sc.Has(Sc.Stone)) mdef += 25 * mdef / 100;
        if (sc.Has(Sc.Freeze)) mdef += 25 * mdef / 100;
        if (sc.Has(Skills.RangerSc.Burning)) // status.cpp:7954-7955, 7999-8000
        {
            mdef -= 25 * mdef / 100;
            s.Mdef2 -= s.Mdef2 * 25 / 100;
        }
        s.Mdef = Math.Clamp(mdef, short.MinValue, short.MaxValue);

        Skills.ThirdJobHooks2.Derived(sc, s, isPc); // Mechanic / Royal Guard DEF, MDEF, HIT, FLEE (Skills/MechanicSkills.cs, RoyalGuardSkills.cs)
        Skills.ThirdJobExtras.Derived(sc, s); // Rune Knight / Guillotine Cross / Sura / Shadow Chaser
        Skills.TaekwonHooks.Derived(sc, s); // SC_SKE, SC_SKA, comforts, Doram FLEE (status.cpp:7711-7889)
        Skills.LordKnightSkills.Derived(sc, s); // SC_CONCENTRATION, SC_BERSERK, SC_JOINTBEAT, Gospel's SC_INC* (Skills/LordKnightSkills.cs)
        Skills.ExpandedJobHooks.Derived(sc, s); // Night Watch (Skills/NightWatchSkills.cs)
        Skills.NinjaGunHooks.Derived(sc, s); // Gunslinger / Rebellion HIT, FLEE, DEF
        Skills.ClownSkills.Derived(sc, s); // SC_INCHITRATE (status.cpp:7565-7566)
        Skills.ThirdJobGapSkills.Derived(sc, s); // SC_ILLUSIONDOPING (status.cpp:7581-7582)
        Skills.HomunSkills.Derived(sc, s); // SC_ASH, SC_POISON_MIST (Skills/HomunSkills.cs)
        Skills.OtherSkills.Derived(sc, s); // SC_PARTYFLEE, SC_ODINS_POWER (Skills/OtherSkills.cs)
        Skills.HomunBasicSkills.Derived(sc, s); // SC_SPEED (status.cpp:7647-7648)
        Skills.HomunSSkills.Derived(sc, s); // the MH_* statuses; SC_OVERED_BOOST's FLEE last (Skills/HomunSSkills.cs)
        Skills.TaekwonHooks.NyangGrassDefs(sc, s, isPc, def0, mdef0); // SC_NYANGGRASS returns early (status.cpp:7765-7770, 7935-7940)
        DefSet(sc, s); // SC_DEFSET / SC_MDEFSET (bSetDefRace / bSetMDefRace)
        if (sc.Has(ScSka) && !sc.Has(ScBerserk)) s.Mdef2 = 90; // status.cpp:7992-7993
        Skills.NpcStatusSkills.Def(sc, s); // SC_KEEPING: DEF 90 (status.cpp:7759-7760)
        if (sc.Has(Sc.Freeze) || Skills.ElementalMasterSpirits.WaterArmor(sc)) { s.DefEle = EleWater; s.EleLv = 1; } // SC_CRYSTAL_ARMOR_OPTION (8774)
        else if (sc.Has(Sc.Stone) || Skills.ElementalMasterSpirits.EarthArmor(sc)) { s.DefEle = EleEarth; s.EleLv = 1; } // SC_STRONG_PROTECTION_OPTION (8776)
        else if (Skills.ElementalMasterSpirits.DefElement(sc) is var emArmor and >= 0) { s.DefEle = emArmor; s.EleLv = 1; } // status.cpp:8778-8783, 8822-8823
        else if (sc.Has(Sc.Benedictio)) { s.DefEle = EleHoly; s.EleLv = 1; } // status.cpp:8784-8785, 8812-8813
        else if (Skills.NpcStatusSkills.ChangeUndead(sc, s)) { } // SC_CHANGEUNDEAD: undead 1 (status.cpp:8786-8787, 8814-8815)
        else if (Skills.MechanicSkills.ShapeShiftElement(sc) is var shape and >= 0) { s.DefEle = shape; s.EleLv = 1; } // SC_SHAPESHIFT (8790-8791, 8818-8819)
    }

    /// <summary>status_calc_watk (RENEWAL: on status->watk): Impositio Manus (status.cpp:7348-7349).</summary>
    public static int Watk(StatusChanges sc, int watk)
    {
        if (sc.Empty) return watk;
        if (sc.Get(Sc.Impositio) is { } imp) watk += imp.Val2;
        watk += sc.Get(ScWatkFood)?.Val1 ?? 0; // status.cpp:7350-7351
        watk += Skills.ThirdJobHooks2.Watk(sc); // SC_SHIELDSPELL_ATK, SC_INSPIRATION (status.cpp:7373-7376)
        watk += Skills.ThirdJobExtras.Watk(sc); // SC_FIGHTINGSPIRIT (status.cpp:7371-7372)
        watk += Skills.TaekwonHooks.Watk(sc, watk); // SC_CATNIPPOWDER, SC_CHATTERING (status.cpp:7408-7411)
        watk += Skills.NinjaGunHooks.Watk(sc); // SC_P_ALTER
        watk += Skills.OtherSkills.Watk(sc); // SC_ODINS_POWER (status.cpp:7404-7405)
        watk += Skills.HomunSSkills.PlayerWatk(sc); // SC_PYROCLASTIC on a player (status.cpp:7400-7401)
        watk += watk * Skills.ThirdJobHooks2.WatkRate(sc) / 100; // insignia lv 2, SC_TIDAL_WEAPON (status.cpp:7387-7399)
        watk -= watk * Skills.ThirdJobExtras.AtkRate(sc) / 100; // SC__ENERVATION (status.cpp:7379-7380)
        if (sc.Get(Skills.StarEmperorSc.SunStance) is { } sun) watk += watk * sun.Val2 / 100; // status.cpp:7412-7413
        return Math.Clamp(watk, 0, ushort.MaxValue);
    }

    /// <summary>status_calc_pseudobuff_matk for these statuses: Impositio Manus (RENEWAL, status.cpp:7445-7446).</summary>
    public static int PseudoBuffMatk(StatusChanges sc, int matk)
    {
        if (sc.Empty) return Math.Clamp(matk, 0, ushort.MaxValue);
        if (sc.Get(Sc.Impositio) is { } imp) matk += imp.Val2;
        if (sc.Get(Skills.SageSc.Volcano) is { } vol) matk += vol.Val2; // RENEWAL (status.cpp:7447-7448)
        matk += Skills.ThirdJobHooks2.Matk(sc); // SC_INSPIRATION, SC_SHIELDSPELL_ATK (status.cpp:7460-7463)
        matk += Skills.ThirdJobExtras.Matk(sc); // SC__AUTOSHADOWSPELL (status.cpp:7468-7469)
        matk += Skills.NinjaGunHooks.Matk(sc); // SC_ZANGETSU, SC_IZAYOI (status.cpp:7464, 7472)
        matk += Skills.TaekwonHooks.Matk(sc); // SC_SOULFAIRY (status.cpp:7458-7459)
        matk += Skills.OtherSkills.Matk(sc); // SC_ODINS_POWER (status.cpp:7470-7471)
        matk += sc.Get(Skills.SummonerSc.DoramMatk)?.Val1 ?? 0; // status.cpp:7450-7451
        return Math.Clamp(matk, 0, ushort.MaxValue);
    }

    /// <summary>status_calc_attack_element for these statuses: Aspersio makes it holy (status.cpp:8856-8857).</summary>
    public static int AttackElement(StatusChanges sc, int element)
    {
        if (sc.Empty) return element;
        if (Skills.SageSkills.EndowElement(sc) is var endow and >= 0) return endow; // Sage endows (status.cpp:8848-8853)
        if (Skills.ThirdJobHooks2.AttackElement(sc) is var insignia and >= 0) return insignia; // SC_*_INSIGNIA lv 2 (status.cpp:8843-8852)
        if (sc.Has(Sc.EncPoison)) return 5; // ELE_POISON (status.cpp:8854-8855)
        if (sc.Has(Sc.Aspersio)) return EleHoly;
        if (Skills.TaekwonHooks.AttackElement(sc) is var tkEle and >= 0) return tkEle; // SC_SHADOWWEAPON, SC_GHOSTWEAPON (status.cpp:8858-8859)
        if (sc.Has(Skills.ShadowChaserSc.Invisibility)) return 8; // SC__INVISIBILITY: ELE_GHOST (status.cpp:8860-8861; SC_SHADOWWEAPON / SC_GHOSTWEAPON not ported)
        if (Skills.ThirdJobHooks2.AttackElementLast(sc) is var tidal and >= 0) return tidal; // SC_TIDAL_WEAPON(_OPTION) (status.cpp:8862-8863)
        return element;
    }

    /// <summary>status_calc_batk: Volcano (status.cpp:7300-7301).</summary>
    public static int Batk(StatusChanges sc, int batk)
    {
        if (sc.Get(Skills.SageSc.Volcano) is { } vol) batk = Math.Clamp(batk + vol.Val2, 0, ushort.MaxValue);
        batk += Skills.ClassicGapSkills.Batk(sc); // SC_LOUD (RENEWAL, status.cpp:7318-7320)
        if (Skills.BardSkills.BatkRate(sc) is var rate and > 0) batk += batk * rate / 100; // RINGNBL_ATKRATE (status.cpp:7321-7322)
        batk -= batk * Skills.ThirdJobExtras.AtkRate(sc) / 100; // SC__ENERVATION (status.cpp:7314-7315)
        if (sc.Get(Skills.StarEmperorSc.SunStance) is { } sun) batk += batk * sun.Val2 / 100; // status.cpp:7324-7325
        batk += Skills.ExpandedJobHooks.Batk(sc); // SC_INTENSIVE_AIM (status.cpp:7326-7327)
        batk += Skills.NinjaGunHooks.Batk(sc); // SC_ZANGETSU (status.cpp:7316-7317)
        batk = Skills.HomunSkills.Batk(sc, batk); // SC_ASH (status.cpp:7308-7309)
        return batk;
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_FIX by status: SC_INCMHP, SC_MARIONETTE and the RENEWAL SC_ANGELUS (status.cpp:3166-3192).</summary>
    public static int MaxHpFix(StatusChanges sc) => sc.Empty ? 0 : (sc.Get(ScIncMhp)?.Val1 ?? 0)
        - (sc.Has(Skills.ClownSc.Marionette) ? 1000 : 0) + 50 * (sc.Get(Sc.Angelus)?.Val1 ?? 0); // RENEWAL

    internal const int ScIncMhp = 526, ScIncMsp = 527; // SC_INCMHP, SC_INCMSP

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE by status: Deluge (3204-3205) and those of the other jobs.</summary>
    public static int MaxHpRate(StatusChanges sc) => (sc.Get(Skills.StarEmperorSc.LunarStance)?.Val2 ?? 0) // status.cpp:3240-3241
        + (sc.Get(Skills.SageSc.Deluge)?.Val2 ?? 0) + Skills.BardSkills.MaxHpRate(sc) // + SC_APPLEIDUN (3202)
        + Skills.ArchBishopSkills.MaxHpRate(sc) // SC_EPICLESIS, SC_LAUDAAGNUS (3210-3211, 3234-3235)
        + Skills.ThirdJobHooks2.MaxHpRate(sc) // SC_FORCEOFVANGUARD, SC_INSPIRATION (3216-3219)
        + Skills.ThirdJobExtras.MaxHpRate(sc) // SC_RAISINGDRAGON, SC_GT_REVITALIZE (3220-3223)
        + Skills.LordKnightSkills.MaxHpRate(sc) // SC_INCMHPRATE, SC_BERSERK (3200-3207)
        + Skills.HomunSSkills.MaxHpRate(sc); // SC_ANGRIFFS_MODUS, SC_EQC (3224-3225, 3254-3255)

    /// <summary>status_calc_speed for these statuses and the item speed bonus (no cart, no Madogear here).</summary>
    /// <param name="mountHaste">GetMoveHasteValue2 for a player: 25 on a Peco or dragon, the warg, the Reins of Mount (status.cpp:8049-8060).</param>
    /// <param name="tunnelDrive">RG_TUNNELDRIVE level: hidden, the slow value is 120 - 6 * lv (status.cpp:8062-8063).</param>
    /// <param name="freeCast">SA_FREECAST level while casting: the rate is 175 - 5 * lv (status.cpp:8040-8044).</param>
    /// <param name="castRate">The rate while casting (SageSkills.CastSpeedRate: Free Cast or LG_EXEEDBREAK), 0 = not casting;
    /// replaces freeCast when given.</param>
    /// <param name="itemSpeed">sd->bonus.speed_rate + speed_add_rate: above 0 slows, below 0 hastes (status.cpp:8137-8138, 8199-8200).</param>
    /// <param name="passiveHaste">TF_MISS of an Assassin (status.cpp:8155-8156): 1 % a level.</param>
    /// <param name="danceSlow">A player in SC_DANCING: 500 less 40 a level of the lesson (status.cpp:8076-8078).</param>
    public static int Speed(StatusChanges sc, int speed, int mountHaste = 0, int tunnelDrive = 0, int freeCast = 0, int castRate = 0, int itemSpeed = 0,
        int passiveHaste = 0, int danceSlow = 0)
    {
        if (castRate == 0 && freeCast > 0) castRate = 175 - 5 * freeCast;
        if (sc.Empty && mountHaste == 0 && castRate == 0 && itemSpeed == 0 && passiveHaste == 0) return Math.Clamp(speed, MinWalkSpeed, MaxWalkSpeed);
        var rate = 100 - mountHaste;
        if (castRate > 0) rate = castRate;
        else
        {
            var slow = 0;
            if (tunnelDrive > 0 && sc.Has(Sc.Hiding)) slow = 120 - 6 * tunnelDrive;
            else
            {
                if (sc.Has(Sc.DecreaseAgi)) slow = Math.Max(slow, 25);
                if (sc.Has(Sc.Quagmire)) slow = Math.Max(slow, 50); // status.cpp:8082-8083
                slow = Math.Max(slow, Skills.BardSkills.Slow(sc)); // SC_ENSEMBLEFATIGUE / SC_DONTFORGETME (status.cpp:8070, 8084)
                slow = Math.Max(slow, Skills.RangerSkills.CamouflageSlow(sc)); // SC_CAMOUFLAGE (status.cpp:8110-8111)
                slow = Math.Max(slow, Skills.WarlockSkills.MarshSlow(sc)); // SC_MARSHOFABYSS (status.cpp:8108-8109)
                slow = Math.Max(slow, Skills.ThirdJobHooks2.Slow(sc)); // SC_STEALTHFIELD (status.cpp:8112-8113)
                slow = Math.Max(slow, Skills.ThirdJobExtras.Slow(sc)); // SC_HALLUCINATIONWALK_POSTDELAY (status.cpp:8082-8083)
                slow = Math.Max(slow, Skills.TaekwonHooks.Slow(sc)); // SC_SWOO, SC_CATNIPPOWDER (status.cpp:8104, 8126-8127)
                slow = Math.Max(slow, Skills.NinjaGunHooks.Slow(sc)); // SC_GATLINGFEVER, SC_SUITON, SC_B_TRAP (status.cpp:8100-8125)
                slow = Math.Max(slow, Skills.LordKnightSkills.Slow(sc)); // SC_JOINTBEAT, an enemy's SC_GOSPEL (status.cpp:8092-8097)
                slow = Math.Max(slow, Skills.ThirdJobGapSkills.Slow(sc)); // SC_REBOUND (status.cpp:8122-8123)
                if (sc.Has(Sc.Curse)) slow = Math.Max(slow, 300);
                slow = Math.Max(slow, danceSlow); // SC_DANCING (status.cpp:8076-8078)
                if (sc.Has(Skills.RangerSc.Freezing)) slow = Math.Max(slow, 30); // status.cpp:8106-8107
                if (sc.Has(Skills.ShadowChaserSc.Laziness)) slow = Math.Max(slow, 25); // status.cpp:8114-8115
                if (sc.Get(Skills.SoulReaperSc.SpSha) is { } sha) slow = Math.Max(slow, sha.Val2); // SC_SP_SHA (status.cpp:8128-8129)
                if (sc.Has(Skills.StarEmperorSc.CreatingStar)) slow = Math.Max(slow, 90); // status.cpp:8130-8131
                if (sc.Has(63)) slow = Math.Max(slow, 100); // SC_WEDDING (status.cpp:8090-8091)
                if (sc.Get(64) is { } slowPotion) slow = Math.Max(slow, slowPotion.Val1); // SC_SLOWDOWN (status.cpp:8098-8099)
                slow = Math.Max(slow, Skills.StalkerSkills.Slow(sc)); // SC_CHASEWALK (status.cpp:8088-8089)
                if (sc.Get(Sc.Cloaking) is { } ck && (ck.Val4 & 1) == 0) slow = Math.Max(slow, ck.Val1 < 3 ? 300 : 30 - 3 * ck.Val1); // status.cpp:8094-8095
                if (itemSpeed > 0) slow = Math.Max(slow, itemSpeed); // permanent item-based slowdown (status.cpp:8137-8138)
            }
            rate += slow;
            if (Skills.WarlockSkills.MarshSlow(sc) > 0 && rate > 150) rate = 150; // SC_MARSHOFABYSS (status.cpp:8143-8144)
            var haste = passiveHaste;
            if (sc.Has(Sc.IncreaseAgi)) haste = Math.Max(haste, 25);
            haste = Math.Max(haste, Skills.SniperSkills.Haste(sc)); // SC_WINDWALK (status.cpp:8151-8152)
            haste = Math.Max(haste, Skills.ThirdJobHooks2.Haste(sc)); // SC_GN_CARTBOOST, SC_SWINGDANCE, SC_WIND_STEP_OPTION (status.cpp:8173-8178)
            haste = Math.Max(haste, Skills.WhitesmithSkills.Haste(sc)); // SC_CARTBOOST (status.cpp:8153-8154)
            haste = Math.Max(haste, Skills.ExpandedJobHooks.Haste(sc)); // SC_SHADOW_CLOCK (status.cpp:8194-8196)
            if (sc.Get(Sc.Cloaking) is { } ck2 && (ck2.Val4 & 1) == 1) haste = Math.Max(haste, ck2.Val1 >= 10 ? 25 : 3 * ck2.Val1 - 3); // status.cpp:8157-8158
            haste = Math.Max(haste, Skills.GuillotineCrossSkills.Haste(sc)); // SC_CLOAKINGEXCEED (status.cpp:8167-8168)
            haste = Math.Max(haste, Skills.WindhawkSkills.Haste(sc)); // SC_WILD_WALK (status.cpp:8192-8193)
            haste = Math.Max(haste, Skills.TaekwonHooks.Haste(sc)); // SC_ARCLOUSEDASH, SC_DORAM_WALKSPEED (status.cpp:8181-8184)
            haste = Math.Max(haste, Skills.ThirdJobGapSkills.Haste(sc)); // SC_FULL_THROTTLE (status.cpp:8179-8180)
            haste = Math.Max(haste, Skills.LordKnightSkills.Haste(sc)); // SC_BERSERK (status.cpp:8159-8160)
            haste = Math.Max(haste, Skills.NpcStatusSkills.Haste(sc)); // SC_AGIUP, SC_INVINCIBLE (status.cpp:8147-8148, 8165-8166)
            haste = Math.Max(haste, Skills.HomunBasicSkills.Haste(sc)); // SC_AVOID (status.cpp:8163-8164)
            if (sc.Has(Skills.MechanicSc.Hovering)) haste = Math.Max(haste, 10); // status.cpp:8171-8172
            if (sc.Get(Skills.GuillotineCrossSkills.ScParalyse) is { Val3: 0 }) haste = Math.Max(haste, 50); // status.cpp:8169-8170
            if (sc.Has(Skills.MinstrelSc.RushWindmill)) haste = Math.Max(haste, 25); // status.cpp:8185-8186
            if (sc.Get(Skills.NpcSc.EmergencyMove) is { } away) haste = Math.Max(haste, away.Val2); // status.cpp:8187-8188
            if (sc.Has(Skills.TaekwonSc.Run)) haste = Math.Max(haste, 55); // SC_RUN (status.cpp:8161-8162)
            if (itemSpeed < 0) haste = Math.Max(haste, -itemSpeed); // permanent item-based speedup (status.cpp:8199-8200)
            rate -= haste;
            if (rate < 40) rate = 40;
        }
        if (rate != 100) speed = speed * rate / 100;
        if (sc.Has(Skills.MonkSc.SteelBody)) speed = 200; // status.cpp:8215-8216
        if (sc.Has(Sc.Defender)) speed = Math.Max(speed, 200); // status.cpp:8217-8218
        speed = Skills.NpcStatusSkills.SpeedFloor(sc, speed); // SC_ARMOR (status.cpp:8219-8220)
        if (sc.Get(277) is { Val1: > 0 } walk) speed = speed * 100 / walk.Val1; // SC_WALKSPEED, setwalkspeed-like items (status.cpp:8221-8222)
        return Math.Clamp(speed, MinWalkSpeed, MaxWalkSpeed);
    }

    /// <summary>status_calc_critical for these statuses (status.cpp:7470-7540): cri is in tenths of a percent.</summary>
    public static int Critical(StatusChanges sc, int critical)
    {
        if (sc.Empty) return critical;
        if (sc.Get(Skills.MonkSc.ExplosionSpirits) is { } es) critical += es.Val2; // status.cpp:7509-7510
        critical += Skills.BardSkills.Critical(sc); // SC_FORTUNE (status.cpp:7511-7512)
        critical += Skills.SniperSkills.Critical(sc); // SC_TRUESIGHT (status.cpp:7513-7514)
        if (sc.Has(Sc.Cloaking)) critical += critical; // status.cpp:7515-7516
        if (sc.Get(Sc.SpearQuicken) is { } sq) critical += 3 * sq.Val1 * 10; // status.cpp:7518-7519
        if (sc.Get(Sc.TwoHandQuicken) is { } thq) critical += (2 + thq.Val1) * 10; // status.cpp:7520-7521
        critical += Skills.ThirdJobExtras.Critical(sc); // SC__INVISIBILITY, SC__UNLUCKY (status.cpp:7523-7526)
        critical += Skills.ThirdJobHooks2.Critical(sc); // SC_BEYONDOFWARCRY (status.cpp:7529-7530)
        critical += Skills.ExpandedJobHooks.Critical(sc); // SC_INTENSIVE_AIM (status.cpp:7531-7532)
        critical += Skills.TaekwonHooks.Critical(sc); // SC_SOULSHADOW (status.cpp:7527-7528)
        return Math.Clamp(critical, 10, short.MaxValue);
    }

    /// <summary>
    /// status_calc_aspd(bl, sc, true) (RENEWAL_ASPD): the fixed ASPD bonus. Only the statuses ported so far
    /// (Two-Hand Quicken, One-Hand Quicken) are checked; SC_QUAGMIRE blocks them (status.cpp:8243-8255).
    /// </summary>
    public static int AspdFixed(StatusChanges sc)
    {
        if (sc.Empty) return 0;
        var bonus = 0;
        if (!sc.Has(Sc.Quagmire))
        {
            if (bonus < 7 && (sc.Has(Sc.TwoHandQuicken) || sc.Has(Sc.OneHand) || sc.Has(Sc.Adrenaline) || sc.Has(Sc.SpearQuicken))) bonus = 7;
            else if (bonus < 6 && sc.Has(Sc.Adrenaline2)) bonus = 6;
            else if (bonus < 5 && sc.Has(Skills.HomunBasicSkills.ScFleet)) bonus = 5; // status.cpp:8253-8254
        }
        bonus = Skills.NinjaGunHooks.AspdFixed(sc, bonus); // SC_MADNESSCANCEL (status.cpp:8280-8281)
        bonus = Skills.LordKnightSkills.AspdFixed(sc, Skills.BardSkills.AspdFixed(sc, bonus)); // SC_ASSNCROS (status.cpp:8257-8259), SC_BERSERK (8282-8283)
        // SC_ASPDPOTION3 .. SC_ASPDPOTION0, the strongest running one: Concentration, Awakening, Berserk Potion ... (8285-8290)
        for (var potion = AspdPotion0 + 3; potion >= AspdPotion0; potion--)
            if (sc.Get(potion) is { } drunk) return bonus + drunk.Val1;
        return bonus;
    }

    /// <summary>SC_ASPDPOTION0; 1 to 3 follow it (status.hpp).</summary>
    internal const int AspdPotion0 = 55;

    /// <summary>status_calc_aspd(bl, sc, false): the percent ASPD bonus of these statuses (Renewal).</summary>
    public static int AspdBonus(StatusChanges sc) =>
        (sc.Get(Sc.IncreaseAgi)?.Val1 ?? 0) - (sc.Get(Sc.Defender)?.Val4 ?? 0) / 10 // SC_DEFENDER: status.cpp:8299-8300
        - (sc.Has(Skills.MonkSc.SteelBody) ? 25 : 0) // status.cpp:8297-8298
        + Skills.BardSkills.AspdBonus(sc, isPc: true) // SC_DONTFORGETME / SC_ENSEMBLEFATIGUE (status.cpp:8288-8292)
        + Skills.ThirdJobExtras.AspdBonus(sc) // SC_GT_CHANGE, SC_HALLUCINATIONWALK_POSTDELAY (status.cpp:8315, 8331-8332)
        + Skills.ThirdJobHooks2.AspdBonus(sc) // Wind Insignia lv 2, SC_SWINGDANCE (status.cpp:8343-8344)
        + Skills.LordKnightSkills.AspdBonus(sc) // an enemy's SC_GOSPEL, SC_JOINTBEAT (status.cpp:8301-8312)
        + Skills.NinjaGunHooks.AspdBonus(sc) // SC_GATLINGFEVER
        + Skills.HomunSSkills.AspdBonus(sc) // SC_GOLDENE_FERSE (status.cpp:8335-8336)
        - (sc.Has(Skills.RangerSc.Freezing) ? 30 : 0) // status.cpp:8313-8314
        + (sc.Get(ScIncAspdRate)?.Val1 ?? 0) // status.cpp:8337-8338
        + 3 * (sc.Get(Skills.TaekwonSc.StarComfort)?.Val1 ?? 0) // status.cpp:8341-8342
        + (sc.Get(Skills.StarEmperorSc.StarStance)?.Val2 ?? 0); // status.cpp:8349-8350

    /// <summary>battle_get_atkpercent for the statuses here (Curse, Provoke, Concentration of AC_CONCENTRATION is SC_CONCENTRATE: no ATK).</summary>
    // Ported from rathena src/map/battle.cpp:4355-4398 (commit 1c33058), GPL-3.0
    public static int AtkPercent(StatusChanges sc)
    {
        var p = 100;
        if (sc.Has(Sc.Curse)) p -= 25;
        if (sc.Get(Sc.Provoke) is { } prov) p += prov.Val2;
        p += Skills.SniperSkills.AtkPercent(sc); // SC_TRUESIGHT (battle.cpp:4370-4371)
        if (sc.Get(Skills.StripSc.StripWeapon) is { } sw) p -= sw.Val2; // battle.cpp:4366-4367 (val2 0 for players)
        p += Skills.LordKnightSkills.AtkPercent(sc); // SC_CONCENTRATION, SC_JOINTBEAT, SC_INCATKRATE (battle.cpp:4368-4375)
        p += Skills.NpcStatusSkills.AtkPercent(sc); // SC_POWERUP, SC_INVINCIBLE (battle.cpp:4376-4385)
        p += Skills.HomunBasicSkills.AtkPercent(sc); // SC_BLOODLUST, SC_FLEET (battle.cpp:4380-4383)
        if (sc.Has(Skills.TaekwonSc.Ske)) p += 300; // battle.cpp:4378-4379
        return Math.Clamp(p, 0, ushort.MaxValue);
    }

    /// <summary>status_calc_bl for a monster: the database status with the status changes applied.</summary>
    // Ported from rathena src/map/status.cpp:6005-6070 (commit 1c33058), GPL-3.0
    public static void ApplyMob(Mob m, GameData data)
    {
        var b = m.Data.Status;
        var s = m.Status;
        s.Str = b.Str; s.Agi = b.Agi; s.Vit = b.Vit; s.Int = b.Int; s.Dex = b.Dex; s.Luk = b.Luk;
        s.Hit = b.Hit; s.Flee = b.Flee; s.Def = b.Def; s.Def2 = b.Def2; s.Mdef = b.Mdef; s.Mdef2 = b.Mdef2;
        s.DefEle = b.DefEle; s.EleLv = b.EleLv; s.Speed = b.Speed; s.Amotion = b.Amotion; s.Adelay = b.Adelay;
        var sc = m.Sc;
        if (sc.Empty) return;
        // status_get_element / status_get_element_level (status.cpp:8788-8789, 8816-8817): SC_ELEMENTALCHANGE
        if (sc.Get(data.StatusChanges.IdOf("SC_ELEMENTALCHANGE")) is { } ec) { s.DefEle = ec.Val2; s.EleLv = ec.Val1; }
        Stats(sc, s);
        s.Hit = b.Hit + (s.Dex - b.Dex) + (s.Luk / 3 - b.Luk / 3);
        s.Flee = b.Flee + (s.Agi - b.Agi) + (s.Luk / 5 - b.Luk / 5);
        s.Def2 = b.Def2 + (int)((float)s.Vit / 2 - (float)b.Vit / 2 + ((float)s.Agi / 5 - (float)b.Agi / 5));
        Derived(sc, s, isPc: false, s.Vit);
        s.Speed = Speed(sc, b.Speed);
        // amotion * aspd_rate / 1000 and status_calc_fix_aspd (SC_INVINCIBLE, SC_FREEZING, ...), capped to MAX_ASPD_NOPC..
        // MIN_ASPD; adelay never increases through aspd_rate and stays at least amotion (status.cpp:6418-6430)
        var rate = Units.MercenaryPort.AspdRate(m, data.StatusChanges, 1000);
        s.Amotion = Math.Clamp(Units.MercenaryPort.FixAspd(sc, data.StatusChanges, b.Amotion * rate / 1000), 100, 8000);
        s.Adelay = Math.Clamp(b.Adelay * Math.Min(rate, 1000) / 1000, s.Amotion, 8000);
    }
}
