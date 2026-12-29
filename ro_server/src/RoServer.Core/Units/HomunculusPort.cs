// Homunculus rules. Ported from rathena (commit 1c33058), GPL-3.0:
//  - homunculus.cpp: hom_dead 234-252, hom_vaporize 259-291, hom_delete 297-310, hom_levelup 483-571,
//    hom_change_class 578-589, hom_evolution 595-645, hom_gainexp 704-749, hom_increase_intimacy 755-766,
//    hom_decrease_intimacy 774-783, hom_heal 791-799, hom_menu 846-866, hom_food 872-926, hom_hungry 931-974,
//    hom_hungry_timer_delete 979-987, hom_change_name 992-1012, hom_change_name_ack 1018-1036, hom_alloc 1042-1091,
//    hom_init_timers 1098-1107, hom_call 1114-1167, hom_recv_data 1175-1235, hom_create_request 1242-1279,
//    hom_ressurect 1288-1332, hom_revive 1339-1355
//  - status.cpp: status_calc_homunculus_ 5049-5164 (Renewal), status_calc_misc 2600-2763 (BL_HOM, Renewal),
//    status_base_atk 2424-2490, status_base_atk_min/max 2522-2557, status_base_matk_min/max 2562-2591,
//    status_calc_bl_main dmotion for BL_HOM 6443-6446
//  - clif.cpp: clif_homunculus_updatestatus 1768-1822, clif_hominfo 1827-1915, clif_send_homdata 1929-1966,
//    clif_homskillinfoblock 1969-2004, clif_hom_food 2039-2048, clif_class_change 1470-1500,
//    clif_parse_LoadEndAck 10867-10882 and 10941-10942 (spawn after a map change, timers on login)
//  - unit.cpp: unit_remove_map_ 4000-4016 (BL_HOM), unit_free 4135-4160 (BL_HOM), unit_calc_pos 3106-3176
//  - pc.cpp: pc_setpos 7142-7157 (the homunculus moves with its master), pc_dead 9849-9850 (auto vapor)
//    hom_mutate 653-695; clif_send_homdata's SP_INTIMATE skill tree recalculation (clif.cpp:1941-1945);
//    hom_vaporize / pc_setpos / unit_free skill_blockhomun_clear (homunculus.cpp:279-281, pc.cpp:7149-7151, unit.cpp:4154)
// The skill tree, skill points use, the skill list and the cooldowns are Units/HomunSkillTree.cs; the skills the
// homunculus casts are Skills/HomunSkills.cs.
// The status changes apply through ApplyStatusChanges (status_calc_bl_main's BL_HOM branches); the MH_* skills, spheres
// and SC_STYLE_CHANGE are Skills/HomunSSkills.cs.
// Left out: status_change_clear on vaporize / death (SC_HOMUN_TIME is Units/HomunTime.cs),
// hom_shuffle / hom_reset_stats, skill_unit_move after evolution / mutation (HOMSET_NO_INSTANT_LAND_SKILL),
// autofeed configuration packets, feeding logs, the char server round trips (the server
// does the create, load and rename at once; the row id comes with the next save), and the character name
// rules of the char server for a rename (only the map server's own checks run).
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class HomunculusPort
{
    // _sp (map.hpp:499-505) and e_hom_state2 (homunculus.hpp:81-85)
    public const ushort SpBaseExp = 1, SpHp = 5, SpSp = 7;
    public const byte StateAck = 0, StateIntimate = 1, StateHungry = 2;
    /// <summary>EF_HO_UP (script.hpp e_special_effects).</summary>
    public const int EfHoUp = 568;
    // emotion_type (clif.hpp:263-300)
    public const byte EtDelight = 2, EtSweat = 4, EtFret = 6, EtKek = 16, EtProfuselySweat = 19, EtScratch = 20, EtOk = 33, EtCry = 28;
    // homun_setting (homunculus.hpp:163-170)
    private const int HomSetCopySpeed = 0x08, HomSetDisplayLuk = 0x10, HomSetSameMatk = 0x20;
    private const int BlHom = 0x8; // map.hpp BL_HOM

    private static readonly BattleConfig NoConfig = BattleConfig.FromValues(new Dictionary<string, int>());
    private static BattleConfig Conf(GameData? d) => d?.Battle ?? NoConfig;
    private static int HomSetting(BattleConfig bc) => bc.Get("hom_setting", 0x3D);

    // ---- status ----

    /// <summary>
    /// status_calc_homunculus_ with status_calc_misc (Renewal). first is SCO_FIRST: the speed is copied from the
    /// master then (HOMSET_COPY_SPEED). HP and SP stay; they are capped to the new maxima like status_calc_bl does.
    /// </summary>
    public static void Calc(Homunculus hd, BattleConfig bc, bool first)
    {
        var db = hd.Db;
        var s = new StatusData
        {
            Str = hd.Str10 / 10, Agi = hd.Agi10 / 10, Vit = hd.Vit10 / 10, Dex = hd.Dex10 / 10, Int = hd.Int10 / 10, Luk = hd.Luk10 / 10,
        };
        hd.StatWeight = hd.HomLevel / 10; // APPLY_HOMUN_LEVEL_STATWEIGHT (HOMUN_LEVEL_STATWEIGHT_VALUE 0)
        var sv = hd.StatWeight;
        s.DefEle = db.Element;
        s.EleLv = 1;
        s.Race = db.Race;
        s.Size = hd.Class == db.EvoClass ? db.EvoSize : db.BaseSize;
        s.Rhw.Range = 1 + s.Size;
        if (first) hd.BaseSpeed = (HomSetting(bc) & HomSetCopySpeed) != 0 ? hd.Owner.Speed : 150;
        s.Speed = hd.BaseSpeed;
        // Renewal ASPD
        var amotion = db.BaseAspd;
        amotion = amotion - amotion * (s.Dex + sv) / 1000 - (s.Agi + sv) * amotion / 250;
        s.Def = s.Mdef = 0;
        s.Amotion = Math.Clamp(amotion, 100, 8000); // MAX_ASPD_NOPC / AMOTION_DIVIDER_NOPC, MIN_ASPD
        s.Adelay = s.Amotion;
        s.MaxHp = hd.BaseMaxHp;
        s.MaxSp = hd.BaseMaxSp;
        HomunSkillTree.Calc(hd); // hom_calc_skilltree (status.cpp:5105)
        HomunSkillTree.ApplyStatusBonuses(hd, s); // status.cpp:5107-5121
        CalcMisc(s, sv, hd.HomLevel, bc);
        s.Dmotion = Math.Clamp(800 - s.Agi * 4, 400, 800); // status_calc_bl_main SCB_DSPD for BL_HOM
        hd.Status = s;
        ApplyStatusChanges(hd, bc);
        hd.Speed = hd.Status.Speed;
        if (hd.Hp > hd.Status.MaxHp) hd.Hp = hd.Status.MaxHp;
        if (hd.Sp > hd.Status.MaxSp) hd.Sp = hd.Status.MaxSp;
    }

    /// <summary>status_calc_bl_ after a status change (StatusChange.Recalc): the base again, then the changes; clif_hominfo
    /// when something the client shows changed (status.cpp:6693-6698).</summary>
    public static void Recalc(Homunculus hd, GameData data)
    {
        var before = hd.Status;
        Calc(hd, data.Battle, first: false);
        var s = hd.Status;
        if (hd.Owner.Map is not null && (before.MaxHp != s.MaxHp || before.MaxSp != s.MaxSp || before.Batk != s.Batk
                || before.Rhw.Atk2 != s.Rhw.Atk2 || before.MatkMax != s.MatkMax || before.Hit != s.Hit || before.Cri != s.Cri
                || before.Def != s.Def || before.Mdef != s.Mdef || before.Flee != s.Flee || before.Amotion != s.Amotion
                || before.Speed != s.Speed || before.Def2 != s.Def2 || before.Mdef2 != s.Mdef2 || before.Vit != s.Vit))
            SendInfo(hd.Owner, hd, 0, data.Battle);
    }

    /// <summary>
    /// status_calc_bl_main SCB_SPEED for a player with an active homunculus (RENEWAL): HOMSET_COPY_SPEED takes the master's
    /// new speed, then the homunculus's own speed changes apply on top (status.cpp:6086-6094).
    /// </summary>
    public static void MasterSpeedChanged(Homunculus hd, GameData data)
    {
        if ((HomSetting(data.Battle) & HomSetCopySpeed) == 0) return;
        var speed = StatusChangeCalc.Speed(hd.Sc, hd.Owner.Speed);
        if (speed == hd.Status.Speed) return;
        hd.Status.Speed = speed;
        hd.Speed = speed;
    }

    /// <summary>
    /// status_calc_bl_main for BL_HOM (RENEWAL): the status changes on top of the base status, with the homunculus's own
    /// derived formulas for DEF, MDEF, ASPD and DSPD. Only the statuses the server ports count (StatusChangeCalc).
    /// </summary>
    // Ported from rathena src/map/status.cpp:5862-6470 (the BL_HOM branches), status_calc_def 7780-7781 and 7832-7833,
    // status_calc_vit 6937-6938 (SC_DEFENCE: players only) (commit 1c33058), GPL-3.0
    private static void ApplyStatusChanges(Homunculus hd, BattleConfig bc)
    {
        var sc = hd.Sc;
        var s = hd.Status;
        var b = new StatusData
        {
            Str = s.Str, Agi = s.Agi, Vit = s.Vit, Int = s.Int, Dex = s.Dex, Luk = s.Luk, Batk = s.Batk, Hit = s.Hit, Flee = s.Flee,
            Flee2 = s.Flee2, Cri = s.Cri, Def2 = s.Def2, Mdef2 = s.Mdef2, MaxHp = s.MaxHp, Speed = s.Speed,
        };
        // SCB_SPEED (status.cpp:6108-6119): the master's speed with HOMSET_COPY_SPEED, then the homunculus's changes
        var speedBase = (HomSetting(bc) & HomSetCopySpeed) != 0 && hd.Owner.Map is not null ? hd.Owner.Speed : b.Speed;
        s.Speed = StatusChangeCalc.Speed(sc, speedBase);
        StatusChangeCalc.Stats(sc, s);
        if (sc.Get(Skills.HomunBasicSkills.ScDefence) is { } defence) s.Vit -= defence.Val2; // the VIT bonus is BL_PC only
        var lv = hd.HomLevel;
        var sv = hd.StatWeight;
        // SCB_BATK: the difference of the base attack, then status_calc_batk
        if (b.Batk != 0)
        {
            s.Batk = BaseAtk(s, sv, lv, bc) + (b.Batk - BaseAtk(b, sv, lv, bc));
            s.Batk = StatusChangeCalc.Batk(sc, s.Batk);
            s.Batk = Skills.HomunSSkills.Batk(sc, s.Batk); // SC_ANGRIFFS_MODUS, SC_PYROCLASTIC (status.cpp:7310-7313)
        }
        // SCB_WATK (RENEWAL: status->watk): ATK of the weapon the homunculus does not have; Angriffs Modus is a rate of it
        // SCB_HIT / SCB_FLEE: the stat deltas (RENEWAL: luk/3 and luk/5)
        s.Hit = b.Hit + (s.Dex - b.Dex) + (s.Luk / 3 - b.Luk / 3);
        s.Flee = b.Flee + (s.Agi - b.Agi) + (s.Luk / 5 - b.Luk / 5);
        // SCB_DEF2 / SCB_MDEF2 (RENEWAL deltas)
        s.Def2 = b.Def2 + (int)((float)s.Vit / 2 - (float)b.Vit / 2 + ((float)s.Agi / 5 - (float)b.Agi / 5));
        s.Mdef2 = b.Mdef2 + (s.Int - b.Int) + (int)((float)s.Dex / 5 - (float)b.Dex / 5 + ((float)s.Vit / 5 - (float)b.Vit / 5));
        // status_calc_def for BL_HOM: SC_DEFENCE adds its value to DEF (status.cpp:7780-7781)
        if (sc.Get(Skills.HomunBasicSkills.ScDefence) is { } d2) s.Def += d2.Val2;
        s.Def = Skills.HomunSSkills.HomDef(sc, s.Def); // SC_OVERED_BOOST on BL_HOM (status.cpp:7832-7833)
        StatusChangeCalc.Derived(sc, s, isPc: false, s.Vit); // the MH_* statuses too (Skills/HomunSSkills.Derived)
        // SCB_DEF / SCB_MDEF for BL_HOM: the VIT / INT fifth (status.cpp:6024-6027, 6044-6047)
        s.Def += s.Vit / 5 - b.Vit / 5;
        s.Mdef += s.Int / 5 - b.Int / 5;
        // SCB_CRI / SCB_FLEE2 (RENEWAL: 3 * luk)
        if (b.Cri != 0) s.Cri = StatusChangeCalc.Critical(sc, b.Cri + 3 * (s.Luk - b.Luk));
        if (b.Flee2 != 0) s.Flee2 = b.Flee2 + (s.Luk - b.Luk);
        // SCB_MAXHP / SCB_MAXSP: status_calc_maxhp / maxsp on the base (the rates of the status changes)
        var hpRate = 100 + StatusChangeCalc.MaxHpRate(sc);
        if (hpRate != 100) s.MaxHp = (int)Math.Clamp((long)b.MaxHp * hpRate / 100, 1, int.MaxValue);
        // SCB_MATK (RENEWAL): status_base_matk_min / max from the new stats, HOMSET_SAME_MATK, SC_MAGICPOWER, pseudo-buff MATK
        int homInt = s.Int + sv, homDex = s.Dex + sv, homLuk = s.Luk + sv;
        int matkMin = homInt + lv + (homInt + homDex) / 5, matkMax = homInt + lv + (homLuk + homInt + homDex) / 3;
        if ((HomSetting(bc) & HomSetSameMatk) != 0 || sc.Has(Skills.WarlockSc.RecognizedSpell)) matkMin = Math.Max(matkMin, matkMax); // status.cpp:6259-6261
        Skills.HighWizardSkills.MagicPowerMatk(sc, ref matkMin, ref matkMax);
        s.MatkMin = StatusChangeCalc.PseudoBuffMatk(sc, matkMin);
        s.MatkMax = StatusChangeCalc.PseudoBuffMatk(sc, matkMax);
        // SCB_ASPD for BL_HOM (RENEWAL_ASPD, status.cpp:6373-6385)
        if (hd.Db is { } db)
        {
            var amotion = db.BaseAspd;
            amotion = amotion - amotion * (s.Dex + sv) / 1000 - (s.Agi + sv) * amotion / 250;
            amotion = (amotion * StatusChangeCalc.AspdFixed(sc) + StatusChangeCalc.AspdBonus(sc)) / -100 + amotion;
            amotion = Skills.HomunSSkills.FixAspd(sc, amotion); // status_calc_fix_aspd: SC_OVERED_BOOST (status.cpp:8380-8381)
            s.Amotion = Math.Clamp(amotion, 100, 8000);
            s.Adelay = s.Amotion;
        }
        // SCB_DSPD for BL_HOM
        s.Dmotion = Math.Clamp(800 - s.Agi * 4, 400, 800);
    }

    /// <summary>status_base_atk for BL_HOM in Renewal (2 * level + STR with the stat weight).</summary>
    private static int BaseAtk(StatusData s, int sv, int level, BattleConfig bc) =>
        (BlHom & bc.Get("enable_baseatk_renewal", 0xFFFF)) != 0 ? Math.Clamp(2 * level + s.Str + sv, 0, ushort.MaxValue) : 0;

    /// <summary>status_calc_misc for BL_HOM in Renewal; homX is the stat plus the level stat weight.</summary>
    private static void CalcMisc(StatusData s, int sv, int level, BattleConfig bc)
    {
        int homStr = s.Str + sv, homAgi = s.Agi + sv, homVit = s.Vit + sv, homInt = s.Int + sv, homDex = s.Dex + sv, homLuk = s.Luk + sv;
        s.Batk = s.Hit = s.Flee = s.Def2 = s.Mdef2 = s.Cri = s.Flee2 = s.Patk = s.Smatk = s.Hplus = s.Crate = 0;
        s.Res = s.Mres = 0;
        s.Def2 = Math.Clamp(homVit + homAgi / 2, 0, short.MaxValue);
        s.Mdef2 = Math.Clamp((homVit + homInt) / 2, 0, short.MaxValue);
        s.Def = Math.Clamp(s.Def + homVit + level / 2, 0, short.MaxValue);
        s.Mdef = Math.Clamp((int)(((float)homVit + level) / 4 + (float)homInt / 2), 0, short.MaxValue);
        s.Hit = Math.Clamp(level + s.Dex + 150, 1, short.MaxValue);
        s.Flee = Math.Clamp(level + homAgi, 1, short.MaxValue);
        s.Rhw.Atk2 = (homLuk + homStr + homDex) / 3; // status_base_atk_max
        s.Rhw.Atk = (homStr + homDex) / 5;           // status_base_atk_min
        s.MatkMin = homInt + level + (homInt + homDex) / 5;
        s.MatkMax = homInt + level + (homLuk + homInt + homDex) / 3;
        if ((BlHom & bc.Get("enable_critical", 0x1)) != 0)
            s.Cri = Math.Clamp(s.Cri + level / 10 + 10 + s.Luk * 3, 1, short.MaxValue);
        else s.Cri = 0;
        if ((BlHom & bc.Get("enable_perfect_flee", 0x1 | 0x4)) != 0)
            s.Flee2 = Math.Clamp(s.Flee2 + s.Luk + 10, 0, short.MaxValue);
        else s.Flee2 = 0;
        if ((BlHom & bc.Get("enable_baseatk_renewal", 0xFFFF)) != 0)
            s.Batk += Math.Clamp(2 * level + homStr, 0, ushort.MaxValue); // status_base_atk, BL_HOM
        if (s.Cri != 0)
        {
            var rate = bc.Get("critical_rate", 100);
            if (rate != 100) s.Cri = Math.Clamp(s.Cri * rate / 100, 1, short.MaxValue);
            if (s.Cri == 0 && rate != 0) s.Cri = 10;
        }
    }

    // ---- levels, exp, evolution ----

    private static bool AtMaxLevel(Homunculus hd, BattleConfig bc)
    {
        var m = HomunculusDb.MapId(hd.Class);
        return ((m & HomunculusDb.HomReg) != 0 && hd.HomLevel >= bc.Get("homunculus_max_level", 99))
            || ((m & HomunculusDb.HomS) != 0 && hd.HomLevel >= bc.Get("homunculus_S_max_level", 275));
    }

    /// <summary>hom_levelup: one level, random stat growth (tenths, decimals of the stats dropped). False when it cannot.</summary>
    public static bool LevelUp(MapInstance? map, Homunculus hd, GameData data, IRandom rnd)
    {
        var bc = Conf(data);
        var mClass = HomunculusDb.MapId(hd.Class);
        if (mClass == -1) return false;
        HomStats? min = null, max = null;
        if ((mClass & HomunculusDb.HomS) != 0 && hd.HomLevel < bc.Get("homunculus_S_growth_level", 99))
        {
            if (data.Homunculi.Search(hd.PrevClass) is not { } prev) return false;
            max = prev.GrowthMax;
            min = prev.GrowthMin;
        }
        if (((mClass & HomunculusDb.HomReg) != 0 && hd.HomLevel >= bc.Get("homunculus_max_level", 99))
            || ((mClass & HomunculusDb.HomS) != 0 && hd.HomLevel >= bc.Get("homunculus_S_max_level", 275))
            || hd.ExpNext == 0 || hd.Exp < hd.ExpNext)
            return false;
        hd.HomLevel++;
        if (hd.HomLevel % 3 == 0) hd.SkillPoints++; // 1 skill point each 3 levels
        hd.Exp -= hd.ExpNext;
        hd.ExpNext = data.Homunculi.NextExp(hd.HomLevel);
        max ??= hd.Db.GrowthMax;
        min ??= hd.Db.GrowthMin;
        var growthHp = rnd.Between(min.Hp, max.Hp);
        var growthSp = rnd.Between(min.Sp, max.Sp);
        var growthStr = rnd.Between(min.Str, max.Str);
        var growthAgi = rnd.Between(min.Agi, max.Agi);
        var growthVit = rnd.Between(min.Vit, max.Vit);
        var growthDex = rnd.Between(min.Dex, max.Dex);
        var growthInt = rnd.Between(min.Int, max.Int);
        var growthLuk = rnd.Between(min.Luk, max.Luk);
        // Aegis discards the decimals in the stat growth values
        growthStr -= growthStr % 10;
        growthAgi -= growthAgi % 10;
        growthVit -= growthVit % 10;
        growthDex -= growthDex % 10;
        growthInt -= growthInt % 10;
        growthLuk -= growthLuk % 10;
        hd.BaseMaxHp += growthHp;
        hd.BaseMaxSp += growthSp;
        hd.Str10 += growthStr;
        hd.Agi10 += growthAgi;
        hd.Vit10 += growthVit;
        hd.Dex10 += growthDex;
        hd.Int10 += growthInt;
        hd.Luk10 += growthLuk;
        hd.StatWeight = hd.HomLevel / 10;
        Calc(hd, bc, first: false);
        SendInfo(hd.Owner, hd, 0, bc);
        UpdateStatus(hd.Owner, SpBaseExp);
        SendSkillList(hd);
        if (bc.Get("homunculus_show_growth", 1) != 0)
        {
            var text = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Growth: hp:{growthHp} sp:{growthSp} str({growthStr / 10.0:0.00}) agi({growthAgi / 10.0:0.00}) vit({growthVit / 10.0:0.00}) int({growthInt / 10.0:0.00}) dex({growthDex / 10.0:0.00}) luk({growthLuk / 10.0:0.00}) ");
            // clif_messagecolor(master, COLOR_LIGHT_GREEN, SELF): ZC_NPC_CHAT from the master, RGB 0x00FF00 as BGR
            hd.Owner.Send(new ZcNpcChat { Gid = (uint)hd.Owner.Id, Color = 0x00FF00, Message = Encoding.Latin1.GetBytes(text + "\0") });
        }
        return true;
    }

    /// <summary>hom_gainexp: add exp and level up while it is above exp_next; full heal after a level up.</summary>
    public static void GainExp(MapInstance? map, Homunculus hd, long exp, GameData data, IRandom rnd)
    {
        if (hd.Vaporize != HomState.Active) return;
        if (HomunculusDb.MapId(hd.Class) == -1) return;
        var bc = Conf(data);
        if (hd.ExpNext == 0 || AtMaxLevel(hd, bc))
        {
            hd.Exp = 0;
            return;
        }
        hd.Exp += exp;
        if (hd.Exp < hd.ExpNext)
        {
            UpdateStatus(hd.Owner, SpBaseExp);
            return;
        }
        while (hd.Exp > hd.ExpNext)
            if (!LevelUp(map, hd, data, rnd)) break;
        if (hd.ExpNext == 0) hd.Exp = 0;
        if (map is not null && hd.Map == map) map.SendArea(hd.X, hd.Y, new ZcNotifyEffect2 { Aid = (uint)hd.Id, EffectId = EfHoUp });
        Calc(hd, bc, first: false);
        PercentHeal(hd, 100, 100);
    }

    /// <summary>hom_evolution: to the evolved class with the evolution bonuses; intimacy drops to homunculus_evo_intimacy_reset.</summary>
    public static bool Evolution(MapInstance? map, Homunculus hd, GameData data, IRandom rnd)
    {
        var bc = Conf(data);
        if (hd.Db.EvoClass == 0 || hd.Class == hd.Db.EvoClass)
        {
            Emotion(map, hd, EtScratch);
            return false;
        }
        if (!ChangeClass(hd, hd.Db.EvoClass, data)) return false;
        var max = hd.Db.EvoMax;
        var min = hd.Db.EvoMin;
        hd.BaseMaxHp += rnd.Between(min.Hp, max.Hp);
        hd.BaseMaxSp += rnd.Between(min.Sp, max.Sp);
        hd.Str10 += 10 * rnd.Between(min.Str, max.Str);
        hd.Agi10 += 10 * rnd.Between(min.Agi, max.Agi);
        hd.Vit10 += 10 * rnd.Between(min.Vit, max.Vit);
        hd.Int10 += 10 * rnd.Between(min.Int, max.Int);
        hd.Dex10 += 10 * rnd.Between(min.Dex, max.Dex);
        hd.Luk10 += 10 * rnd.Between(min.Luk, max.Luk);
        hd.Intimacy = bc.Get("homunculus_evo_intimacy_reset", 1000);
        if (map is not null && hd.Map == map) // clif_class_change(AREA)
            map.SendArea(hd.X, hd.Y, new ZcNpcspriteChange { Gid = (uint)hd.Id, Type = 0, ClassId = (uint)hd.Class });
        Calc(hd, bc, first: true);
        SendInfo(hd.Owner, hd, 0, bc);
        return true;
    }

    // Ported from rathena src/map/homunculus.cpp:653-695 (hom_mutate) (commit 1c33058), GPL-3.0
    /// <summary>
    /// hom_mutate: an evolved homunculus becomes the S class homunId (homunculus_mutate); scratches for a class that is
    /// not evolved / not S. Left out: skill_unit_move of the land skills (HOMSET_NO_INSTANT_LAND_SKILL).
    /// </summary>
    public static bool Mutate(MapInstance? map, Homunculus hd, int homunId, GameData data)
    {
        int mClass = HomunculusDb.MapId(hd.Class), mId = HomunculusDb.MapId(homunId);
        if (mClass == -1 || mId == -1 || (mClass & HomunculusDb.HomEvo) == 0 || (mId & HomunculusDb.HomS) == 0)
        {
            Emotion(map, hd, EtScratch);
            return false;
        }
        var prevClass = hd.Class;
        if (!ChangeClass(hd, homunId, data)) return false; // Can't evolve homunc
        if (map is not null && hd.Map == map) // clif_class_change(AREA)
            map.SendArea(hd.X, hd.Y, new ZcNpcspriteChange { Gid = (uint)hd.Id, Type = 0, ClassId = (uint)hd.Class });
        hd.PrevClass = prevClass;
        var bc = Conf(data);
        Calc(hd, bc, first: true);
        if (map is not null) Skills.HomunSSkills.EnsureEleanorStyle(map, hd); // status.cpp:5150-5153 (SCO_FIRST)
        SendInfo(hd.Owner, hd, 0, bc);
        return true;
    }

    private static bool ChangeClass(Homunculus hd, int cls, GameData data)
    {
        if (data.Homunculi.Search(cls) is not { } db) return false;
        hd.Db = db;
        hd.Class = cls;
        return true;
    }

    public static int IncreaseIntimacy(Homunculus hd, int value, BattleConfig bc)
    {
        var rate = bc.Get("homunculus_friendly_rate", 100);
        if (rate != 100) value = value * rate / 100;
        hd.Intimacy = hd.Intimacy + value <= 100000 ? hd.Intimacy + value : 100000;
        return hd.Intimacy;
    }

    public static int DecreaseIntimacy(Homunculus hd, int value)
    {
        hd.Intimacy = hd.Intimacy >= value ? hd.Intimacy - value : 0;
        return hd.Intimacy;
    }

    /// <summary>status_percent_heal for a homunculus (then hom_heal's updates).</summary>
    public static void PercentHeal(Homunculus hd, int hpRate, int spRate)
    {
        var hp = (int)((long)hd.MaxHp * hpRate / 100) - hd.Hp;
        var sp = (int)((long)hd.MaxSp * spRate / 100) - hd.Sp;
        if (hp > 0) hd.Hp += hp;
        if (sp > 0) hd.Sp += sp;
        Heal(hd, hp > 0, sp > 0);
    }

    /// <summary>hom_heal: tell the master about new HP/SP.</summary>
    public static void Heal(Homunculus hd, bool hp, bool sp)
    {
        if (hp) UpdateStatus(hd.Owner, SpHp);
        if (sp) UpdateStatus(hd.Owner, SpSp);
    }

    // ---- natural regeneration ----

    /// <summary>status_calc_regen for BL_HOM: HP and SP a tick, with the HAMI_SKIN and HLIF_BRAIN bonuses.</summary>
    // Ported from rathena src/map/status.cpp:5276-5293, 5346-5355 (commit 1c33058), GPL-3.0
    public static (int Hp, int Sp) RegenValues(Homunculus hd)
    {
        var st = hd.Status;
        var hp = Math.Clamp(st.Vit / 5 + Math.Max(1, st.MaxHp / 200), 1, short.MaxValue);
        var sp = 1 + st.Int / 6 + st.MaxSp / 100;
        if (st.Int >= 120) sp += (st.Int - 120) / 2 + 4;
        sp = Math.Clamp(sp, 1, short.MaxValue);
        if (HomunSkillTree.Check(hd, HomunSkillTree.HAMI_SKIN) is var skin and > 0) hp = Math.Clamp(hp * (100 + 5 * skin) / 100, 1, short.MaxValue);
        if (HomunSkillTree.Check(hd, HomunSkillTree.HLIF_BRAIN) is var brain and > 0) sp = Math.Clamp(sp * (100 + 3 * brain) / 100, 1, short.MaxValue);
        return (Skills.ThirdJobExtras.RegenHp(hd.Sc, hp), sp); // SC_GT_REVITALIZE (5450-5453)
    }

    /// <summary>
    /// status_natural_heal for a homunculus: HP every 2 s and SP every 4 s (a third and a half of the players' intervals),
    /// none while dead, hidden or walking. prev = natural_heal_prev_tick.
    /// </summary>
    // Ported from rathena src/map/status.cpp:15444-15607 (commit 1c33058), GPL-3.0
    public static void NaturalHeal(MapInstance map, Homunculus hd, long prev)
    {
        if (hd.Map != map || map.Data is not { } data) return;
        if (hd.RegenHpTick == 0) hd.RegenHpTick = hd.RegenSpTick = prev; // hom_alloc (homunculus.cpp:1084-1085)
        var (flagHp, flagSp, rateHp, rateSp) = MercenaryPort.RegenRates(hd, data.StatusChanges);
        if (!hd.IsActive || hd.IsDead || StatusChange.IsHiding(hd)) flagHp = flagSp = false;
        if (hd.IsWalking && !hd.Sc.Has(Skills.SuraSc.GtRevitalize)) flagHp = flagSp = false; // regen.state.walk
        var (hp, sp) = RegenValues(hd);
        if (!flagHp) hd.RegenHpTick = prev;
        else if (hd.RegenHpTick + (int)(data.Battle.Get("natural_healhp_interval", 6000) / (rateHp / 100.0)) / 3 - Status.NaturalHeal.Interval / 2 <= prev)
        {
            hd.RegenHpTick = prev;
            if (hd.Hp < hd.MaxHp)
            {
                hd.Hp = Math.Min(hd.MaxHp, hd.Hp + hp);
                Heal(hd, true, false);
            }
        }
        if (!flagSp) hd.RegenSpTick = prev;
        else if (hd.RegenSpTick + (int)(data.Battle.Get("natural_healsp_interval", 8000) / (rateSp / 100.0)) / 2 - Status.NaturalHeal.Interval / 2 <= prev)
        {
            hd.RegenSpTick = prev;
            if (hd.Sp < hd.MaxSp)
            {
                hd.Sp = Math.Min(hd.MaxSp, hd.Sp + sp);
                Heal(hd, false, true);
            }
        }
    }

    // ---- feeding and hunger ----

    /// <summary>hom_menu (CZ_COMMAND_MER): 0 information, 1 feed, 2 delete.</summary>
    public static void Menu(MapInstance map, Player sd, int type, GameData data)
    {
        if (sd.Homun is not { } hd || !hd.IsActive) return;
        switch (type)
        {
            case 1: Food(map, sd, hd, data); break;
            case 2: Delete(map, hd); break;
        }
    }

    /// <summary>hom_food: eat one food item; intimacy goes up or down with the hunger level.</summary>
    public static bool Food(MapInstance map, Player sd, Homunculus hd, GameData data)
    {
        if (hd.Vaporize != HomState.Active) return false;
        var foodId = hd.Db.FoodId;
        var item = sd.Inventory.FirstOrDefault(i => i.NameId == foodId && i.Amount > 0);
        if (item is null)
        {
            sd.Send(new ZcFeedMer { Result = 0, ItemId = (uint)foodId });
            return false;
        }
        InventoryOps.Delete(sd, data, item.Index, 1);
        var bc = Conf(data);
        byte emotion;
        if (hd.Hunger >= 91) { DecreaseIntimacy(hd, 50); emotion = EtKek; }
        else if (hd.Hunger >= 76) { DecreaseIntimacy(hd, 5); emotion = EtProfuselySweat; }
        else if (hd.Hunger >= 26) { IncreaseIntimacy(hd, 75, bc); emotion = EtDelight; }
        else if (hd.Hunger >= 11) { IncreaseIntimacy(hd, 100, bc); emotion = EtDelight; }
        else { IncreaseIntimacy(hd, 50, bc); emotion = EtDelight; }
        hd.Hunger = Math.Min(hd.Hunger + 10, 100);
        Emotion(map, hd, emotion);
        SendData(hd, StateHungry);
        SendData(hd, StateIntimate);
        sd.Send(new ZcFeedMer { Result = 1, ItemId = (uint)foodId });
        if (hd.Intimacy == 0) Delete(map, hd); // too much food
        return true;
    }

    private static int HungerDelay(Homunculus hd, BattleConfig bc)
    {
        var rate = bc.Get("homunculus_starving_rate", 10);
        return rate > 0 && hd.Hunger <= rate ? bc.Get("homunculus_starving_delay", 20000) : hd.Db.HungryDelay;
    }

    /// <summary>hom_hungry: the hunger timer. One point less each HungryDelay; at 0 intimacy drops by 100.</summary>
    private static void Hungry(MapInstance map, Homunculus hd, GameData data)
    {
        hd.HungryTimer = null;
        hd.HungryDue = null;
        var sd = hd.Owner;
        if (sd.Homun != hd) return;
        var bc = Conf(data);
        hd.Hunger--;
        if (hd.Hunger <= 10) Emotion(map, hd, EtFret);
        else if (hd.Hunger == 25) Emotion(map, hd, EtScratch);
        else if (hd.Hunger == 75) Emotion(map, hd, EtOk);
        if (bc.Get("feature.homunculus_autofeed", 1) != 0 && hd.Autofeed && hd.Hunger <= bc.Get("feature.homunculus_autofeed_rate", 30))
            Food(map, sd, hd, data);
        if (sd.Homun != hd) return; // eaten too much and deleted
        if (hd.Hunger < 0)
        {
            hd.Hunger = 0;
            if (DecreaseIntimacy(hd, 100) == 0) // the homunculus leaves
            {
                Delete(map, hd);
                return;
            }
            SendData(hd, StateIntimate);
        }
        SendData(hd, StateHungry);
        StartHungryTimer(map, hd, data, map.Now + HungerDelay(hd, bc));
    }

    private static void StartHungryTimer(MapInstance map, Homunculus hd, GameData data, long due)
    {
        hd.HungryTimer?.Cancel();
        hd.HungryDue = due;
        hd.HungryTimer = map.Actor.AddTimer(due, _ => Hungry(map, hd, data));
    }

    /// <summary>hom_init_timers: start the hunger timer unless one runs.</summary>
    public static void InitTimers(MapInstance map, Homunculus hd, GameData data)
    {
        if (hd.HungryTimer is null) StartHungryTimer(map, hd, data, hd.HungryDue ?? map.Now + HungerDelay(hd, Conf(data)));
        hd.MasterTeleportTimer?.Cancel();
        hd.MasterTeleportTimer = null;
    }

    /// <summary>hom_hungry_timer_delete.</summary>
    public static void StopHungryTimer(Homunculus hd)
    {
        hd.HungryTimer?.Cancel();
        hd.HungryTimer = null;
        hd.HungryDue = null;
    }

    // ---- life cycle ----

    /// <summary>
    /// hom_create_request + hom_recv_data(created): a new homunculus of this class for a player without one.
    /// Level 1, hunger 32, intimacy 2100 (21), the base stats, healed full; spawned when the player is on a map.
    /// </summary>
    public static Homunculus? Create(MapInstance? map, Player sd, int cls, GameData data, int unitId)
    {
        if (sd.Homun is not null) return null;
        if (data.Homunculi.Search(cls) is not { } db) return null;
        var b = db.Base;
        var hd = new Homunculus(unitId, sd, db)
        {
            HomName = db.Name.Length > 23 ? db.Name[..23] : db.Name, Class = cls, HomLevel = 1, Hunger = 32, Intimacy = 2100,
            BaseMaxHp = b.Hp, BaseMaxSp = b.Sp, Str10 = b.Str * 10, Agi10 = b.Agi * 10, Vit10 = b.Vit * 10, Int10 = b.Int * 10,
            Dex10 = b.Dex * 10, Luk10 = b.Luk * 10,
        };
        hd.Hp = 10;
        Alloc(sd, hd, data);
        PercentHeal(hd, 100, 100); // created: status_percent_heal(hd, 100, 100)
        if (map is not null && sd.Map == map && sd.OnMap) SpawnNew(map, sd, hd, data);
        return hd;
    }

    /// <summary>
    /// hom_alloc for a loaded or created homunculus: attach it to the player, exp_next, status (SCO_FIRST) and a
    /// position next to the master (unit_calc_pos). The caller sets the saved fields first.
    /// </summary>
    public static void Alloc(Player sd, Homunculus hd, GameData data)
    {
        sd.Homun = hd;
        hd.Data = data;
        hd.ExpNext = data.Homunculi.NextExp(hd.HomLevel);
        hd.Dir = sd.Dir;
        hd.X = sd.X;
        hd.Y = sd.Y;
        Calc(hd, Conf(data), first: true);
    }

    /// <summary>hom_recv_data's spawn: on the map, the info packets and the hunger timer.</summary>
    private static void SpawnNew(MapInstance map, Player sd, Homunculus hd, GameData data)
    {
        if (hd.Hp <= 0 || hd.Vaporize != HomState.Active || hd.Map is not null) return;
        (hd.X, hd.Y) = CalcPos(map, sd.X, sd.Y, (int)sd.Dir);
        AddToMap(map, hd, data);
        Skills.HomunSSkills.EnsureEleanorStyle(map, hd); // status.cpp:5150-5153
        SendSpawnInfo(sd, hd, data);
        InitTimers(map, hd, data);
        HomunTime.Start(map, sd, data); // homunculus.cpp:1223-1225
    }

    private static void AddToMap(MapInstance map, Companion c, GameData? data)
    {
        if (!map.Cells.InBounds(c.X, c.Y)) (c.X, c.Y) = (c.Owner.X, c.Owner.Y);
        c.IsDead = c.Hp <= 0;
        map.Add(c, spawned: true);
        CompanionAi.Start(map, c, data);
    }

    /// <summary>The packets hom_call / hom_recv_data / clif_parse_LoadEndAck send after the spawn.</summary>
    private static void SendSpawnInfo(Player sd, Homunculus hd, GameData data)
    {
        var bc = Conf(data);
        SendData(hd, StateAck);
        // For some reason, official servers send the homunculus info twice, then update the HP/SP again.
        SendInfo(sd, hd, 1, bc);
        SendInfo(sd, hd, 0, bc);
        UpdateStatus(sd, SpHp);
        UpdateStatus(sd, SpSp);
        SendSkillList(hd);
    }

    /// <summary>hom_call (AM_CALLHOMUN): create one of the eight base classes, or bring a vaporized one back.</summary>
    public static bool Call(MapInstance map, Player sd, GameData data, Func<int> newId, IRandom rnd)
    {
        if (sd.Homun is not { } hd)
            return Create(map, sd, HomunculusDb.ClassBase + rnd.Between(0, 7), data, newId()) is not null;
        if (hd.Vaporize == HomState.Active) return false; // can't use this if the homunculus wasn't vaporized
        if (hd.Vaporize == HomState.Morph) return false;
        InitTimers(map, hd, data);
        hd.Vaporize = HomState.Active;
        if (hd.Map is null)
        {
            hd.X = sd.X;
            hd.Y = sd.Y;
            AddToMap(map, hd, data);
            Skills.HomunSSkills.EnsureEleanorStyle(map, hd); // status.cpp:5150-5153
            SendSpawnInfo(sd, hd, data);
            if ((HomSetting(Conf(data)) & HomSetCopySpeed) != 0) hd.Status.Speed = hd.Speed = sd.Speed; // status_calc_bl(SCB_SPEED)
        }
        else WarpToMaster(map, hd);
        HomunTime.Start(map, sd, data); // homunculus.cpp:1161-1163
        return true;
    }

    /// <summary>hom_vaporize: flag Rest (AM_REST) needs 80 % HP; the homunculus leaves the map and stops getting hungry.</summary>
    public static bool Vaporize(MapInstance? map, Player sd, HomState flag, GameData? data)
    {
        if (sd.Homun is not { } hd || hd.Vaporize != HomState.Active) return false;
        if (hd.IsDead || hd.Hp <= 0) return false;
        if (flag == HomState.Rest && (hd.MaxHp == 0 ? 0 : (long)hd.Hp * 100 / hd.MaxHp) < 80) return false;
        StopHungryTimer(hd);
        hd.Vaporize = flag != HomState.Active ? flag : HomState.Rest;
        if (Conf(data).Get("hom_delay_reset_vaporize", 0) != 0) HomunSkillTree.BlockClear(hd); // homunculus.cpp:279-281
        SendInfo(sd, hd, 0, Conf(data));
        HomunTime.End(map, sd); // homunculus.cpp:285-287
        RemoveFromMap(hd, VanishType.OutOfSight);
        return true;
    }

    /// <summary>hom_delete: intimacy 0 and gone for good (deleted from the database at the next save).</summary>
    public static void Delete(MapInstance? map, Homunculus hd)
    {
        hd.Intimacy = 0;
        hd.Hp = 0;
        SendInfo(hd.Owner, hd, 0, Conf(map?.Data));
        HomunTime.End(map, hd.Owner); // unit.cpp:4145-4151
        RemoveFromMap(hd, VanishType.OutOfSight);
        Free(hd);
    }

    /// <summary>hom_dead, then unit_remove_map(CLR_DEAD) from status_damage. The homunculus stays with its master.</summary>
    public static void Dead(MapInstance map, Homunculus hd)
    {
        StopHungryTimer(hd);
        hd.Hp = 0;
        hd.IsDead = true;
        UpdateStatus(hd.Owner, SpHp);
        HomunTime.End(map, hd.Owner); // homunculus.cpp:245-247
        Combat.StopAttack(map, hd);
        RemoveFromMap(hd, VanishType.Dead);
    }

    /// <summary>hom_ressurect (AM_RESURRECTHOMUN): a dead homunculus comes back at (x, y) with per % HP.</summary>
    public static bool Ressurect(MapInstance map, Player sd, int per, int x, int y, GameData data)
    {
        if (sd.Homun is not { } hd) return false;
        if (hd.Vaporize == HomState.Rest) return false; // vaporized homunculi need to be called
        if (hd.Hp > 0) return false; // already alive
        InitTimers(map, hd, data);
        if (hd.Map is null)
        {
            hd.X = x;
            hd.Y = y;
            hd.Hp = 0;
            AddToMap(map, hd, data);
        }
        // status_revive(hd, per, 0) -> hom_revive
        hd.IsDead = false;
        hd.Hp = Math.Max(1, (int)((long)hd.MaxHp * per / 100));
        map.SendArea(hd.X, hd.Y, new ZcResurrection { Gid = (uint)hd.Id, Type = 0 });
        Skills.HomunSSkills.EnsureEleanorStyle(map, hd); // hom_revive (homunculus.cpp:1353-1355)
        Revive(sd, hd, data);
        HomunTime.Start(map, sd, data); // homunculus.cpp:1326-1328
        return true;
    }

    /// <summary>hom_revive: the packets after the revival.</summary>
    private static void Revive(Player sd, Homunculus hd, GameData data) => SendSpawnInfo(sd, hd, data);

    /// <summary>hom_change_name + hom_change_name_ack: one rename unless hom_rename allows more.</summary>
    public static bool ChangeName(MapInstance map, Player sd, byte[] name, GameData data)
    {
        var bc = Conf(data);
        if (sd.Homun is not { } hd || !hd.IsActive) return false;
        if (hd.RenameFlag && bc.Get("hom_rename", 0) == 0) return false;
        var len = Array.IndexOf(name, (byte)0);
        if (len < 0) len = Math.Min(name.Length, 24);
        for (var i = 0; i < len; i++)
            if ((name[i] & 0xe0) == 0 || name[i] == 0x7f) return false;
        var text = NormalizeName(Encoding.Latin1.GetString(name, 0, Math.Min(len, 23)));
        if (text.Length == 0)
        {
            sd.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes("You cannot use this name\0") }); // msg 280
            return false;
        }
        hd.HomName = text;
        hd.RenameFlag = true;
        SendInfo(sd, hd, 1, bc);
        if (hd.Map == map) map.SendArea(hd.X, hd.Y, hd.NamePacket()); // clif_name_area
        SendInfo(sd, hd, 0, bc);
        return true;
    }

    /// <summary>normalize_name (strlib.cpp): trims and folds runs of spaces.</summary>
    private static string NormalizeName(string s) => System.Text.RegularExpressions.Regex.Replace(s.Trim(' '), " {2,}", " ");

    // ---- moving with the master ----

    /// <summary>unit_remove_map_pc: the homunculus leaves the map with its master; the hunger timer waits.</summary>
    public static void OwnerLeftMap(MapInstance map, Player sd)
    {
        if (sd.Homun is not { } hd || hd.Map != map) return;
        hd.HungryTimer?.Cancel();
        hd.HungryTimer = null; // HungryDue stays: the timer goes on on the next map
        if (Conf(map.Data).Get("hom_delay_reset_warp", 0) != 0) HomunSkillTree.BlockClear(hd); // pc.cpp:7149-7151
        RemoveFromMap(hd, VanishType.Teleport);
    }

    /// <summary>pc_setpos + clif_parse_LoadEndAck: an active homunculus appears on the master's cell; timers on login.</summary>
    public static void OwnerEntered(MapInstance map, Player sd, GameData data, bool connectNew)
    {
        if (sd.Homun is not { } hd) return;
        if (!hd.IsActive) return;
        if (hd.Map is null)
        {
            hd.X = sd.X;
            hd.Y = sd.Y;
            hd.Dir = sd.Dir;
            AddToMap(map, hd, data);
            Skills.HomunSSkills.EnsureEleanorStyle(map, hd); // status.cpp:5150-5153
            SendSpawnInfo(sd, hd, data);
            if ((HomSetting(Conf(data)) & HomSetCopySpeed) != 0) hd.Status.Speed = hd.Speed = sd.Speed;
        }
        if (connectNew || hd.HungryDue is not null) InitTimers(map, hd, data);
    }

    /// <summary>pc_dead: an active homunculus with homunculus_auto_vapor % HP or more is vaporized.</summary>
    public static void OwnerDied(MapInstance map, Player sd, GameData? data)
    {
        var bc = Conf(data);
        var autoVapor = bc.Get("homunculus_auto_vapor", 80);
        if (sd.Homun is { IsActive: true } hd && autoVapor != 0 && (hd.MaxHp == 0 ? 0 : (long)hd.Hp * 100 / hd.MaxHp) >= autoVapor)
            Vaporize(map, sd, HomState.Active, data);
    }

    /// <summary>unit_warp to the master's cell on the same map.</summary>
    public static void WarpToMaster(MapInstance map, Companion c)
    {
        if (c.Map != map) return;
        var sd = c.Owner;
        Combat.StopAttack(map, c);
        map.Remove(c, VanishType.Teleport);
        c.X = sd.X;
        c.Y = sd.Y;
        map.Add(c, spawned: false);
    }

    /// <summary>unit_remove_map for a homunculus or mercenary (stop walking, attacking and the AI, then off the map).</summary>
    internal static void RemoveFromMap(Companion c, VanishType how)
    {
        CompanionAi.Stop(c);
        c.MasterTeleportTimer?.Cancel();
        c.MasterTeleportTimer = null;
        if (c.Map is not { } map) return;
        Combat.StopAttack(map, c);
        c.TargetTo = 0;
        c.CanActTick = c.CanMoveTick; // "It appears HOM do reset the can-act tick."
        map.Remove(c, how);
    }

    /// <summary>unit_free for a homunculus with no intimacy left: the master no longer has one.</summary>
    private static void Free(Homunculus hd)
    {
        StopHungryTimer(hd);
        HomunSkillTree.BlockClear(hd); // unit.cpp:4154
        if (hd.Owner.Homun == hd) hd.Owner.Homun = null;
    }

    // ---- unit_calc_pos ----

    /// <summary>unit_calc_pos: two cells behind the master, else one, else a random direction, else the master's cell.</summary>
    public static (int X, int Y) CalcPos(MapInstance map, int tx, int ty, int dir)
    {
        if (dir is < 0 or >= 8) return (tx, ty);
        bool CanReach(int x, int y) => (x == tx && y == ty) || (map.Cells.InBounds(x, y) && PathSearchPort.Search(map.Cells, tx, ty, x, y) is not null);
        var dx = -PathSearchPort.DirX[dir] * 2;
        var dy = -PathSearchPort.DirY[dir] * 2;
        int px = tx + dx, py = ty + dy;
        if (CanReach(px, py)) return (px, py);
        px += dx > 0 ? -1 : dx < 0 ? 1 : 0;
        py += dy > 0 ? -1 : dy < 0 ? 1 : 0;
        if (CanReach(px, py)) return (px, py);
        for (var i = 0; i < 12; i++)
        {
            var k = map.Random.Between(0, 7);
            dx = -PathSearchPort.DirX[k] * 2;
            dy = -PathSearchPort.DirY[k] * 2;
            px = tx + dx;
            py = ty + dy;
            if (CanReach(px, py)) return (px, py);
            px += dx > 0 ? -1 : dx < 0 ? 1 : 0;
            py += dy > 0 ? -1 : dy < 0 ? 1 : 0;
            if (CanReach(px, py)) return (px, py);
        }
        // rathena: x = tx; y = tx ("Exactly Master Position", sic); unreachable cells fall back to (tx, ty)
        return CanReach(tx, tx) ? (tx, tx) : (tx, ty);
    }

    // ---- packets ----

    /// <summary>clif_hominfo: ZC_PROPERTY_HOMUN to the master. flag 1 sends amotion 0.</summary>
    public static void SendInfo(Player sd, Homunculus hd, int flag, BattleConfig bc)
    {
        var s = hd.Status;
        var p = new ZcPropertyHomun
        {
            Name = Companion.NameField(hd.HomName),
            Flags = (byte)((bc.Get("hom_rename", 0) == 0 && hd.RenameFlag ? 0x1 : 0) | (hd.Vaporize == HomState.Rest ? 0x2 : 0) | (hd.Hp > 0 ? 0x4 : 0)),
            Level = (ushort)hd.HomLevel,
            Hunger = (ushort)hd.Hunger,
            Intimacy = (ushort)(hd.Intimacy / 100),
            Atk2 = (ushort)Math.Clamp(s.Rhw.Atk2 + s.Batk, 0, short.MaxValue),
            Matk = (ushort)Math.Min(s.MatkMax, short.MaxValue),
            Hit = (ushort)s.Hit,
            Crit = (ushort)((HomSetting(bc) & HomSetDisplayLuk) != 0 ? s.Luk / 3 + 1 : s.Cri / 10),
            Def = (ushort)(s.Def + s.Def2),
            Mdef = (ushort)(s.Mdef + s.Mdef2),
            Flee = (ushort)s.Flee,
            Amotion = (ushort)(flag != 0 ? 0 : s.Amotion),
            Hp = (uint)Math.Max(0, hd.Hp),
            MaxHp = (uint)s.MaxHp,
            Sp = (uint)Math.Max(0, hd.Sp),
            MaxSp = (uint)s.MaxSp,
            Exp = hd.Exp,
            ExpNext = AtMaxLevel(hd, bc) ? 0 : hd.ExpNext,
            SkillPoints = (ushort)hd.SkillPoints,
            Range = (ushort)s.Rhw.Range,
        };
        sd.Send(p);
    }

    /// <summary>clif_send_homdata: ZC_CHANGESTATE_MER (0 ack, 1 intimacy / 100, 2 hunger) to the master.</summary>
    public static void SendData(Homunculus hd, byte state)
    {
        var param = state switch
        {
            StateAck => 0,
            StateIntimate => hd.Intimacy / 100,
            StateHungry => hd.Hunger,
            _ => -1,
        };
        if (param < 0) return;
        // clif.cpp:1941-1945: an evolved homunculus at Loyal (intimacy 91100+) recalculates its skill tree
        if (state == StateIntimate && hd.Class == hd.Db.EvoClass && hd.Intimacy >= 91100) HomunSkillTree.Calc(hd);
        hd.Owner.Send(new ZcChangestateMer { Type = 0, State = state, Gid = (uint)hd.Id, Data = (uint)param });
    }

    /// <summary>clif_homunculus_updatestatus: ZC_HO_PAR_CHANGE for exp, HP or SP (active homunculus only).</summary>
    public static void UpdateStatus(Player sd, ushort type)
    {
        if (sd.Homun is not { IsActive: true } hd) return;
        ulong value = type switch
        {
            SpBaseExp => (ulong)Math.Max(0, hd.Exp),
            SpHp => (ulong)Math.Max(0, hd.Hp),
            SpSp => (ulong)Math.Max(0, hd.Sp),
            _ => 0,
        };
        sd.Send(new ZcHoParChange { Type = type, Value = value });
    }

    /// <summary>clif_homskillinfoblock (Units/HomunSkillTree.cs).</summary>
    public static void SendSkillList(Homunculus hd) => HomunSkillTree.SendList(hd);

    private static void Emotion(MapInstance? map, Unit u, byte type)
    {
        if (map is not null && u.Map == map) map.SendArea(u.X, u.Y, new ZcEmotion { Gid = u.Id, Type = type });
    }
}
