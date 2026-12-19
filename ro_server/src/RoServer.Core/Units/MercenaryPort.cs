// Mercenary rules. Ported from rathena (commit 1c33058), GPL-3.0:
//  - mercenary.cpp: mercenary_create 56-78, mercenary_get_lifetime 85-92, mercenary_get_faith 119-139,
//    mercenary_set_faith 145-172, mercenary_get_calls 178-198, mercenary_set_calls 204-229,
//    merc_contract_end 270-285, mercenary_delete 291-322, mercenary_contract_stop 327-332,
//    merc_contract_init 338-343, mercenary_recv_data 351-423, mercenary_heal 430-437, mercenary_dead 444-447,
//    mercenary_kills 462-476
//  - status.cpp: status_calc_mercenary_ 5020-5041, status_calc_misc 2600-2763 (BL_MER, Renewal),
//    status_base_atk 2424-2490 (default branch), status_base_atk_min/max and matk_min/max 2522-2591
//  - clif.cpp: clif_mercenary_updatestatus 18214-18278, clif_mercenary_info 18282-18320,
//    clif_mercenary_skillblock 18322-18355, clif_parse_mercenary_action 18364-18372,
//    clif_parse_LoadEndAck 10883-10890 (spawn after a map change)
//  - unit.cpp: unit_remove_map_ 4017-4026 and unit_free 4166-4185 (BL_MER)
//  - pc.cpp: pc_dead 9852-9853 (the mercenary runs away when the master dies)
//  - mob.cpp: mob_dead 3587-3589 (kill count for the master's or the mercenary's kills)
//  - status.cpp: status_calc_bl_ for BL_MER (the hit / flee / def2 / speed parts like a monster's, 6415-6427 the ASPD of
//    mercenaries and monsters), status_calc_aspd_rate 8406-8530, status_calc_fix_aspd 8376-8395
//  - status.cpp: natural regen for BL_MER: status_calc_regen 5356-5362, status_calc_regen_rate 5377-5465,
//    status_natural_heal 15444-15600 (on the map's natural heal timer, Status/NaturalHeal.cs)
// The skills are in Skills/MercenarySkills.cs.
// mercenary_killbonus is in Skills/MercenarySkills.KillBonus; its SC_MERC_* bonuses are applied in ApplyStatusChanges.
// rathena runs status_calc_misc again on the already
// computed base status on every SCO_NONE recalculation (so Attack shrinks by 80 % each time); here the
// status is always computed from the database entry.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class MercenaryPort
{
    // _sp (map.hpp:499-527)
    public const ushort SpHp = 5, SpMaxHp = 6, SpSp = 7, SpMaxSp = 8, SpAtk1 = 41, SpMatk1 = 43, SpDef1 = 45, SpMdef1 = 47,
        SpHit = 49, SpCritical = 52, SpAspd = 53, SpMercFlee = 165, SpMercKills = 189, SpMercFaith = 190;
    // clif.hpp e_clif_messages
    public const ushort MsiMerFinish = 1266, MsiMerDie = 1267;
    private const int BlMer = 0x10; // map.hpp BL_MER

    private static readonly BattleConfig NoConfig = BattleConfig.FromValues(new Dictionary<string, int>());
    private static BattleConfig Conf(GameData? d) => d?.Battle ?? NoConfig;

    /// <summary>status_calc_mercenary_ + status_calc_misc (Renewal) from the database entry.</summary>
    public static void Calc(Mercenary md, BattleConfig bc, bool first)
    {
        var db = md.Db;
        var s = new StatusData
        {
            Str = db.Str, Agi = db.Agi, Vit = db.Vit, Int = db.Int, Dex = db.Dex, Luk = db.Luk,
            Def = db.Def, Mdef = db.Mdef, MaxHp = db.MaxHp, MaxSp = db.MaxSp, Size = db.Size, Race = db.Race,
            DefEle = db.Element, EleLv = db.ElementLevel, Adelay = db.Adelay, Amotion = db.Amotion, Dmotion = db.Dmotion,
        };
        s.Rhw.Atk = db.Atk;
        s.Rhw.Atk2 = db.Atk2;
        s.Rhw.Range = db.Range;
        s.Speed = first ? md.Owner.Speed : md.BaseSpeed; // status_get_speed(master) on SCO_FIRST
        md.BaseSpeed = s.Speed;
        var level = db.Level;
        // status_calc_misc, non-player reset
        s.Batk = s.Hit = s.Flee = s.Def2 = s.Mdef2 = s.Cri = s.Flee2 = s.Patk = s.Smatk = s.Hplus = s.Crate = 0;
        s.Res = s.Mres = 0;
        s.Hit = Math.Clamp(level + s.Dex + 150, 1, short.MaxValue);   // + 2 * con (0)
        s.Flee = Math.Clamp(level + s.Agi + 100, 1, short.MaxValue);  // BL_MER: no luk part
        s.Def2 = Math.Clamp((int)(s.Vit + (float)level / 10 + (float)s.Vit / 5), 0, short.MaxValue);
        s.Mdef2 = Math.Clamp((int)((float)level / 10 + (float)s.Int / 5), 0, short.MaxValue);
        var atk = s.Rhw.Atk;
        s.Rhw.Atk2 = atk * 120 / 100; // status_base_atk_max
        s.Rhw.Atk = atk * 80 / 100;   // status_base_atk_min
        s.MatkMin = s.Int + level + s.Rhw.Matk * 70 / 100;
        s.MatkMax = s.Int + level + s.Rhw.Matk * 130 / 100;
        if ((BlMer & bc.Get("enable_critical", 0x1)) != 0)
            s.Cri = Math.Clamp(s.Cri + level / 10 + 10 + s.Luk * 3, 1, short.MaxValue);
        else s.Cri = 0;
        if ((BlMer & bc.Get("enable_perfect_flee", 0x1 | 0x4)) != 0)
            s.Flee2 = Math.Clamp(s.Flee2 + s.Luk + 10, 0, short.MaxValue);
        else s.Flee2 = 0;
        if ((BlMer & bc.Get("enable_baseatk_renewal", 0xFFFF)) != 0)
            s.Batk += Math.Clamp(s.Str + level, 0, ushort.MaxValue); // status_base_atk, default branch
        if (s.Cri != 0)
        {
            var rate = bc.Get("critical_rate", 100);
            if (rate != 100) s.Cri = Math.Clamp(s.Cri * rate / 100, 1, short.MaxValue);
            if (s.Cri == 0 && rate != 0) s.Cri = 10;
        }
        md.Status = s;
        md.Speed = s.Speed;
        ApplyStatusChanges(md, bc);
        if (md.Hp > s.MaxHp) md.Hp = s.MaxHp;
        if (md.Sp > s.MaxSp) md.Sp = s.MaxSp;
    }

    /// <summary>status_calc_bl_ after a status change (StatusChange.Recalc): the database status, then the changes.</summary>
    public static void Recalc(Mercenary md, GameData data) => Calc(md, data.Battle, first: false);

    // Ported from rathena src/map/status.cpp status_calc_bl_ (the non-player branches) and 8406-8470 (commit 1c33058), GPL-3.0
    private static void ApplyStatusChanges(Mercenary md, BattleConfig bc)
    {
        var sc = md.Sc;
        if (sc.Empty) return;
        var s = md.Status;
        var b = new StatusData
        {
            Str = s.Str, Agi = s.Agi, Vit = s.Vit, Int = s.Int, Dex = s.Dex, Luk = s.Luk, Hit = s.Hit, Flee = s.Flee, Def2 = s.Def2,
            Amotion = s.Amotion, Adelay = s.Adelay, Speed = s.Speed,
        };
        StatusChangeCalc.Stats(sc, s);
        s.Hit = b.Hit + (s.Dex - b.Dex) + (s.Luk / 3 - b.Luk / 3);
        s.Flee = b.Flee + (s.Agi - b.Agi) + (s.Luk / 5 - b.Luk / 5);
        s.Def2 = b.Def2 + (int)((float)s.Vit / 2 - (float)b.Vit / 2 + ((float)s.Agi / 5 - (float)b.Agi / 5));
        StatusChangeCalc.Derived(sc, s, isPc: false, s.Vit);
        s.Speed = StatusChangeCalc.Speed(sc, b.Speed);
        md.Speed = s.Speed;
        // SC_MERC_*: the kill bonus (status_calc_watk 7354-7355, status_calc_hit 7563-7564, status_calc_flee 7653-7654,
        // status_get_hpbonus / status_get_spbonus rates 3208-3209, 3375-3376 through status_calc_maxhp / maxsp)
        if (sc.Get(MercenarySkills.ScMercAtkUp) is { } atkUp) { s.Rhw.Atk += atkUp.Val2; s.Rhw.Atk2 += atkUp.Val2; }
        if (sc.Get(MercenarySkills.ScMercHitUp) is { } hitUp) s.Hit = Math.Clamp(s.Hit + hitUp.Val2, 1, short.MaxValue);
        if (sc.Get(MercenarySkills.ScMercFleeUp) is { } fleeUp) s.Flee = Math.Clamp(s.Flee + fleeUp.Val2, 1, short.MaxValue);
        if (sc.Get(MercenarySkills.ScMercHpUp) is { } hpUp) s.MaxHp = Math.Max(1, (int)((long)s.MaxHp * (100 + hpUp.Val2) / 100));
        if (sc.Get(MercenarySkills.ScMercSpUp) is { } spUp) s.MaxSp = Math.Max(0, (int)((long)s.MaxSp * (100 + spUp.Val2) / 100));
        // status_calc_bl_ for mercenaries and mobs: amotion * aspd_rate / 1000, status_calc_fix_aspd, capped to
        // MAX_ASPD_NOPC..MIN_ASPD; adelay is never increased through aspd_rate and not below amotion (status.cpp:6415-6427)
        var db = (md.Map ?? md.Owner.Map)?.Data?.StatusChanges;
        var rate = AspdRate(md, db, 1000);
        var amotion = FixAspd(sc, db, b.Amotion * rate / 1000);
        s.Amotion = Math.Clamp(amotion, 100, 8000);
        s.Adelay = Math.Clamp(b.Adelay * Math.Min(rate, 1000) / 1000, s.Amotion, 8000);
    }

    /// <summary>status_calc_aspd_rate (aspd_rate 1000 = 100 %; lower is faster).</summary>
    // Ported from rathena src/map/status.cpp:8406-8530 (commit 1c33058), GPL-3.0
    internal static int AspdRate(Unit bl, StatusDb? db, int aspdRate)
    {
        var sc = bl.Sc;
        if (sc.Empty) return Math.Clamp(aspdRate, 0, short.MaxValue);
        StatusChangeEntry? Get(string name) => db is not null && db.IdOf(name) is >= 0 and var id ? sc.Get(id) : null;
        var max = 0;
        void Max(StatusChangeEntry? e, int v) { if (e is not null && max < v) max = v; }
        if (Get("SC_STAR_COMFORT") is { } star) max = star.Val2;
        Max(sc.Get(Sc.TwoHandQuicken), sc.Get(Sc.TwoHandQuicken)?.Val2 ?? 0);
        Max(sc.Get(Sc.OneHand), sc.Get(Sc.OneHand)?.Val2 ?? 0);
        Max(Get("SC_MERC_QUICKEN"), Get("SC_MERC_QUICKEN")?.Val2 ?? 0);
        Max(sc.Get(Sc.Adrenaline2), sc.Get(Sc.Adrenaline2)?.Val3 ?? 0);
        Max(sc.Get(Sc.Adrenaline), sc.Get(Sc.Adrenaline)?.Val3 ?? 0);
        Max(sc.Get(Sc.SpearQuicken), sc.Get(Sc.SpearQuicken)?.Val2 ?? 0);
        Max(Get("SC_GATLINGFEVER"), Get("SC_GATLINGFEVER")?.Val2 ?? 0);
        Max(Get("SC_FLEET"), Get("SC_FLEET")?.Val2 ?? 0);
        Max(Get("SC_INVINCIBLE"), Get("SC_INVINCIBLE")?.Val4 ?? 0);
        Max(Get("SC_ASSNCROS"), Get("SC_ASSNCROS")?.Val2 ?? 0); // not a player: no weapon check
        aspdRate -= max;
        if (Get("SC_BERSERK") is not null) aspdRate -= 300;
        else if (Get("SC_MADNESSCANCEL") is not null) aspdRate -= 200;
        if ((Get("SC_ASPDPOTION3") ?? Get("SC_ASPDPOTION2") ?? Get("SC_ASPDPOTION1") ?? Get("SC_ASPDPOTION0")) is { } pot) aspdRate -= pot.Val2;
        if (Get("SC_ENSEMBLEFATIGUE") is { } ef) aspdRate += ef.Val2; // RENEWAL; SC_DONTFORGETME only for players
        if (Get("SC_STEELBODY") is not null) aspdRate += 250;
        if (sc.Get(Sc.Defender) is { } def) aspdRate += def.Val4;
        if (Get("SC_GOSPEL") is { Val4: 0x020000 }) aspdRate += 250; // BCT_ENEMY
        if (Get("SC_JOINTBEAT") is { } jb)
        {
            if ((jb.Val2 & 0x02) != 0) aspdRate += 250; // BREAK_WRIST
            if ((jb.Val2 & 0x04) != 0) aspdRate += 100; // BREAK_KNEE
        }
        if (Get("SC_FREEZING") is not null) aspdRate += 300;
        if (Get("SC_HALLUCINATIONWALK_POSTDELAY") is not null) aspdRate += 500;
        if (Get("SC_PARALYSE") is { Val3: 1 }) aspdRate += 100;
        if (Get("SC__BODYPAINT") is { } bp) aspdRate += 50 * bp.Val1;
        if (Get("SC__INVISIBILITY") is { } inv) aspdRate += inv.Val2 * 10;
        if (Get("SC__GROOMY") is { } gr) aspdRate += gr.Val2 * 10;
        if (Get("SC_SWINGDANCE") is { } sw) aspdRate -= sw.Val3 * 10;
        if (Get("SC_DANCEWITHWUG") is { } dw) aspdRate -= dw.Val3 * 10;
        if (Get("SC_GLOOMYDAY") is { } gd) aspdRate += gd.Val3 * 10;
        if (Get("SC_GT_CHANGE") is { } gt) aspdRate -= gt.Val3 * 10;
        if (Get("SC_MELON_BOMB") is { } mb) aspdRate += mb.Val3 * 10;
        if (Get("SC_INCASPDRATE") is { } ir) aspdRate -= ir.Val1 * 10;
        if (Get("SC_GOLDENE_FERSE") is { } gf) aspdRate -= gf.Val3 * 10;
        if (Get("SC_WIND_INSIGNIA") is { Val1: 2 }) aspdRate -= 100;
        if (Get("SC_STARSTANCE") is { } ss) aspdRate -= 10 * ss.Val2;
        return Math.Clamp(aspdRate, 0, short.MaxValue);
    }

    /// <summary>status_calc_fix_aspd: flat amotion changes after aspd_rate.</summary>
    // Ported from rathena src/map/status.cpp:8376-8395 (commit 1c33058), GPL-3.0
    internal static int FixAspd(StatusChanges sc, StatusDb? db, int aspd)
    {
        if (sc.Empty) return Math.Clamp(aspd, 1, 8000);
        StatusChangeEntry? Get(string name) => db is not null && db.IdOf(name) is >= 0 and var id ? sc.Get(id) : null;
        if (Get("SC_OVERED_BOOST") is { } ob) return Math.Clamp(2000 - ob.Val3 * 10, 1, 8000); // AMOTION_ZERO_ASPD, AMOTION_INTERVAL
        if (Get("SC_GUST_OPTION") is not null || Get("SC_BLAST_OPTION") is not null || Get("SC_WILD_STORM_OPTION") is not null) aspd -= 50;
        if (Get("SC_FIGHTINGSPIRIT") is { } fs) aspd -= fs.Val2;
        if (Get("SC_SOULSHADOW") is { } sh) aspd -= 10 * sh.Val2;
        if (Get("SC_HEAT_BARREL") is { } hb) aspd -= hb.Val1 * 10;
        if (Get("SC_SINCERE_FAITH") is { } sf) aspd -= 10 * sf.Val2;
        return Math.Clamp(aspd, 1, 8000);
    }

    // ---- natural regen (status_calc_regen / status_calc_regen_rate / status_natural_heal for BL_MER) ----

    /// <summary>status_calc_regen for BL_MER (status.cpp:5356-5362): HP and SP a tick.</summary>
    public static (int Hp, int Sp) RegenValues(Mercenary md)
    {
        var st = md.Status;
        var hp = (int)((st.MaxHp * st.Vit / 10000.0 + 1.0) * 6.0);
        var sp = (int)(st.MaxSp * (st.Int + 10.0) / 750.0 + 1.0);
        hp = Math.Clamp(hp, 1, short.MaxValue);
        hp = Skills.ThirdJobExtras.RegenHp(md.Sc, hp); // SC_GT_REVITALIZE (status_calc_regen_rate, status.cpp:5450-5453)
        return (Math.Clamp(hp, 1, short.MaxValue), Math.Clamp(sp, 1, short.MaxValue));
    }

    /// <summary>status_calc_regen_rate (status.cpp:5377-5465): the no-regen statuses, Tension Relax, Magnificat and
    /// SC_REGENERATION.</summary>
    private static (bool Hp, bool Sp, int RateHp, int RateSp) RegenRates(Mercenary md, StatusDb db)
    {
        bool hp = true, sp = true;
        int rateHp = 100, rateSp = 100;
        var sc = md.Sc;
        if (sc.Empty) return (hp, sp, rateHp, rateSp);
        StatusChangeEntry? Get(string name) => db.IdOf(name) is >= 0 and var id ? sc.Get(id) : null;
        if ((sc.Has(Sc.Poison) && !sc.Has(Sc.SlowPoison)) || (sc.Has(Sc.DPoison) && !sc.Has(Sc.SlowPoison)) || Get("SC_BERSERK") is not null
            || sc.Has(Sc.TrickDead) || sc.Has(Sc.Bleeding) || Get("SC_MAGICMUSHROOM") is { Val3: 1 }
            || Get("SC_SATURDAYNIGHTFEVER") is not null || Get("SC_REBOUND") is not null || Get("SC_NORECOVER_STATE") is not null)
            hp = sp = false;
        if (Get("SC_DANCING") is not null || sc.Has(Sc.MaximizePower) || Get("SC_OBLIVIONCURSE") is { Val3: 1 }) sp = false;
        if (Get("SC_TENSIONRELAX") is not null) rateHp += 200;
        if (sc.Has(Sc.Magnificat)) rateSp += 100;
        if (Get("SC_REGENERATION") is { } rg)
        {
            if (rg.Val4 == 0)
            {
                rateHp += rg.Val2 * 100;
                rateSp += rg.Val3 * 100;
            }
            else
            {
                if ((rg.Val4 & 1) != 0) hp = false; // RGN_HP
                if ((rg.Val4 & 2) != 0) sp = false; // RGN_SP
            }
        }
        return (hp, sp, rateHp, rateSp);
    }

    /// <summary>
    /// status_natural_heal for a mercenary (status.cpp:15444-15600): none while dead or hidden; a mercenary keeps both
    /// regens while walking. The HP interval is 4/3 and the SP interval 3/4 of natural_healhp_interval /
    /// natural_healsp_interval over the rate, less half a heal tick. prev = natural_heal_prev_tick.
    /// </summary>
    public static void NaturalHeal(MapInstance map, Mercenary md, long prev)
    {
        if (md.Map != map || map.Data is not { } data) return;
        var (flagHp, flagSp, rateHp, rateSp) = RegenRates(md, data.StatusChanges);
        if (md.IsDead || StatusChange.IsHiding(md)) flagHp = flagSp = false;
        var (hp, sp) = RegenValues(md);
        var bc = data.Battle;
        var st = md.Status;
        if (flagHp)
        {
            var rate = (int)(bc.Get("natural_healhp_interval", 6000) / (rateHp / 100.0));
            rate = rate * 4 / 3 - NaturalHealIntervalHalf; // Mercenary HP regen fix (8 seconds instead of 6 seconds)
            if (md.RegenHpTick + rate <= prev)
            {
                md.RegenHpTick = prev;
                if (md.Hp < st.MaxHp)
                {
                    md.Hp = Math.Min(st.MaxHp, md.Hp + hp);
                    Heal(md, true, false, map.Now);
                }
            }
        }
        else md.RegenHpTick = prev;
        if (flagSp)
        {
            var rate = (int)(bc.Get("natural_healsp_interval", 8000) / (rateSp / 100.0));
            rate = rate * 3 / 4 - NaturalHealIntervalHalf; // Mercenary SP regen fix (6 seconds instead of 8 seconds)
            if (md.RegenSpTick + rate <= prev)
            {
                md.RegenSpTick = prev;
                if (md.Sp < st.MaxSp)
                {
                    md.Sp = Math.Min(st.MaxSp, md.Sp + sp);
                    Heal(md, false, true, map.Now);
                }
            }
        }
        else md.RegenSpTick = prev;
    }

    private const int NaturalHealIntervalHalf = Status.NaturalHeal.Interval / 2;

    // ---- faith and calls ----

    public static int Faith(Mercenary md) => md.Guild switch
    {
        MercGuild.Archer => md.Owner.MercOwner.ArchFaith,
        MercGuild.Spear => md.Owner.MercOwner.SpearFaith,
        MercGuild.Sword => md.Owner.MercOwner.SwordFaith,
        _ => 0,
    };

    public static int Calls(Mercenary md) => md.Guild switch
    {
        MercGuild.Archer => md.Owner.MercOwner.ArchCalls,
        MercGuild.Spear => md.Owner.MercOwner.SpearCalls,
        MercGuild.Sword => md.Owner.MercOwner.SwordCalls,
        _ => 0,
    };

    /// <summary>mercenary_set_faith: add value (capped to 0..SHRT_MAX) and tell the client.</summary>
    public static void AddFaith(Mercenary md, int value, long now)
    {
        var o = md.Owner.MercOwner;
        switch (md.Guild)
        {
            case MercGuild.Archer: o.ArchFaith = Math.Clamp(o.ArchFaith + value, 0, short.MaxValue); break;
            case MercGuild.Spear: o.SpearFaith = Math.Clamp(o.SpearFaith + value, 0, short.MaxValue); break;
            case MercGuild.Sword: o.SwordFaith = Math.Clamp(o.SwordFaith + value, 0, short.MaxValue); break;
            default: return;
        }
        UpdateStatus(md.Owner, SpMercFaith, null, now);
    }

    /// <summary>mercenary_set_calls.</summary>
    public static void AddCalls(Mercenary md, int value)
    {
        var o = md.Owner.MercOwner;
        switch (md.Guild)
        {
            case MercGuild.Archer: o.ArchCalls = (int)Math.Clamp((long)o.ArchCalls + value, 0, int.MaxValue); break;
            case MercGuild.Spear: o.SpearCalls = (int)Math.Clamp((long)o.SpearCalls + value, 0, int.MaxValue); break;
            case MercGuild.Sword: o.SwordCalls = (int)Math.Clamp((long)o.SwordCalls + value, 0, int.MaxValue); break;
        }
    }

    // ---- life cycle ----

    /// <summary>
    /// mercenary_create + mercenary_recv_data: a mercenary of this class for lifetimeMs, full HP/SP, next to the
    /// master. Null for an unknown class. One more call for its guild; the contract timer starts at once.
    /// </summary>
    public static Mercenary? Create(MapInstance? map, Player sd, int cls, long lifetimeMs, GameData data, int unitId, long now)
    {
        if (data.Mercenaries.Get(cls) is not { } db) return null;
        var md = new Mercenary(unitId, sd, db) { LifeTime = lifetimeMs };
        md.Hp = db.MaxHp;
        md.Sp = db.MaxSp;
        Attach(map, sd, md, data, newContract: true, now);
        return md;
    }

    /// <summary>The loaded or new mercenary joins its master (mercenary_recv_data), spawned when the master is on a map.</summary>
    public static void Attach(MapInstance? map, Player sd, Mercenary md, GameData data, bool newContract, long now)
    {
        md.Dir = sd.Dir;
        md.X = sd.X;
        md.Y = sd.Y;
        Calc(md, Conf(data), first: true);
        sd.Merc = md;
        md.ContractDue = null; // merc_contract_init runs when it is on a map (Spawn)
        if (newContract) AddCalls(md, 1);
        if (map is not null && sd.Map == map && sd.OnMap)
        {
            (md.X, md.Y) = HomunculusPort.CalcPos(map, sd.X, sd.Y, (int)sd.Dir);
            Spawn(map, sd, md, data);
        }
    }

    private static void Spawn(MapInstance map, Player sd, Mercenary md, GameData data)
    {
        if (!map.Cells.InBounds(md.X, md.Y)) (md.X, md.Y) = (sd.X, sd.Y);
        md.IsDead = false;
        md.RegenHpTick = md.RegenSpTick = map.Now; // mercenary_data_received: ticks before map_addiddb (mercenary.cpp:390-392)
        map.Add(md, spawned: true);
        CompanionAi.Start(map, md, data);
        StartContractTimer(map, md, data);
        SendInfo(sd, md, map.Now, map.Random);
        sd.Send(MercenarySkills.SkillBlock(md, data)); // clif_mercenary_skillblock
        foreach (var (skill, ms) in md.SavedCooldowns) // mercenary_recv_data: apply the saved cooldowns (mercenary.cpp:416-419)
            MercenarySkills.BlockStart(md, skill, (int)Math.Min(ms, int.MaxValue), map.Now);
        md.SavedCooldowns.Clear();
    }

    private static void StartContractTimer(MapInstance map, Mercenary md, GameData data)
    {
        md.ContractTimer?.Cancel();
        var due = md.ContractDue ?? map.Now + md.LifeTime;
        md.ContractDue = due;
        md.ContractTimer = map.Actor.AddTimer(due, _ =>
        {
            md.ContractTimer = null;
            if (md.Owner.Merc != md) return;
            ContractEnd(map, md, data);
        });
    }

    /// <summary>merc_contract_end: the contract time is over (+1 faith, MSI_MER_FINISH).</summary>
    private static void ContractEnd(MapInstance map, Mercenary md, GameData data) => Delete(map, md, 0, data);

    /// <summary>
    /// mercenary_delete. reply 0: contract over (+1 faith, MSI_MER_FINISH); 1: killed (-1 faith, MSI_MER_DIE);
    /// 2: dismissed by the master; 3: ran away (master died). The mercenary is gone for good.
    /// </summary>
    public static void Delete(MapInstance? map, Mercenary md, int reply, GameData? data)
    {
        var sd = md.Owner;
        var now = map?.Now ?? md.ContractDue ?? 0;
        md.LifeTime = 0;
        ContractStop(md);
        switch (reply)
        {
            case 0:
                AddFaith(md, 1, now);
                sd.Send(new ZcMsg { MsgId = MsiMerFinish });
                break;
            case 1:
                AddFaith(md, -1, now);
                sd.Send(new ZcMsg { MsgId = MsiMerDie });
                break;
        }
        HomunculusPort.RemoveFromMap(md, VanishType.OutOfSight);
        if (sd.Merc == md) sd.Merc = null; // unit_free: lifetime 0, deleted
    }

    /// <summary>mercenary_contract_stop.</summary>
    public static void ContractStop(Mercenary md)
    {
        md.ContractTimer?.Cancel();
        md.ContractTimer = null;
        md.ContractDue = null;
    }

    /// <summary>mercenary_dead: killed, then deleted.</summary>
    public static void Dead(MapInstance map, Mercenary md, GameData? data)
    {
        md.Hp = 0;
        md.IsDead = true;
        Delete(map, md, 1, data);
    }

    /// <summary>mercenary_kills: one more kill; every 50 kills +1 faith and a kill bonus status (mercenary_killbonus).</summary>
    public static void Kills(Mercenary md, long now)
    {
        if (md.KillCount <= int.MaxValue - 1) md.KillCount++;
        if (md.KillCount % 50 == 0)
        {
            AddFaith(md, 1, now);
            if (md.Map is { } map) MercenarySkills.KillBonus(map, md);
        }
        UpdateStatus(md.Owner, SpMercKills, null, now);
    }

    /// <summary>mercenary_heal: tell the master about new HP/SP.</summary>
    public static void Heal(Mercenary md, bool hp, bool sp, long now)
    {
        if (hp) UpdateStatus(md.Owner, SpHp, null, now);
        if (sp) UpdateStatus(md.Owner, SpSp, null, now);
    }

    /// <summary>clif_parse_mercenary_action (CZ_MER_COMMAND): 2 dismisses the mercenary.</summary>
    public static void Command(MapInstance map, Player sd, int option, GameData data)
    {
        if (sd.Merc is not { } md) return;
        if (option == 2) Delete(map, md, 2, data);
    }

    // ---- moving with the master ----

    /// <summary>unit_remove_map_pc: the mercenary leaves the map with its master; the contract clock keeps running.</summary>
    public static void OwnerLeftMap(MapInstance map, Player sd)
    {
        if (sd.Merc is not { } md || md.Map != map) return;
        md.ContractTimer?.Cancel();
        md.ContractTimer = null;
        md.LifeTime = md.Lifetime(map.Now); // the time left; the clock goes on when it is on a map again
        md.ContractDue = null;
        HomunculusPort.RemoveFromMap(md, VanishType.Teleport);
    }

    /// <summary>pc_setpos + clif_parse_LoadEndAck: the mercenary appears on the master's cell.</summary>
    public static void OwnerEntered(MapInstance map, Player sd, GameData data)
    {
        if (sd.Merc is not { } md || md.Map is not null) return;
        md.X = sd.X;
        md.Y = sd.Y;
        md.Dir = sd.Dir;
        md.ContractDue ??= map.Now + md.LifeTime;
        if (md.LifeTime <= 0 || md.ContractDue <= map.Now)
        {
            Delete(map, md, 0, data);
            return;
        }
        Spawn(map, sd, md, data);
        md.Status.Speed = md.Speed = md.BaseSpeed = sd.Speed; // status_calc_bl(SCB_SPEED): mercenaries copy their master's speed
    }

    /// <summary>pc_dead: "Your mercenary soldier has ran away."</summary>
    public static void OwnerDied(MapInstance map, Player sd, GameData? data)
    {
        if (sd.Merc is { } md) Delete(map, md, 3, data);
    }

    // ---- packets ----

    /// <summary>clif_mercenary_info: ZC_MER_INIT. The expire time is a client tick in seconds (client_tick(time + left / 1000)).</summary>
    public static void SendInfo(Player sd, Mercenary md, long now, IRandom rnd)
    {
        var s = md.Status;
        var atk = rnd.Next(s.Rhw.Atk2 - s.Rhw.Atk + 1) + s.Batk + s.Rhw.Atk; // shown as a random value between ATK and ATK2
        sd.Send(new ZcMerInit
        {
            Id = (uint)md.Id,
            Atk = (ushort)Math.Clamp(atk, 0, short.MaxValue),
            Matk = (ushort)Math.Min(s.MatkMax, ushort.MaxValue),
            Hit = (ushort)s.Hit,
            Crit = (ushort)(s.Cri / 10),
            Def = (ushort)s.Def,
            Mdef = (ushort)s.Mdef,
            Flee = (ushort)s.Flee,
            Aspd = (ushort)s.Amotion,
            Name = Companion.NameField(md.Db.Name),
            Level = (ushort)md.Db.Level,
            Hp = (uint)Math.Max(0, md.Hp),
            MaxHp = (uint)s.MaxHp,
            Sp = (uint)Math.Max(0, md.Sp),
            MaxSp = (uint)s.MaxSp,
            ExpireTime = (uint)(WallClock.Of(sd).UnixSeconds() + md.Lifetime(now) / 1000),
            Faith = (ushort)Faith(md),
            Calls = (uint)Calls(md),
            Kills = (uint)md.KillCount,
            Range = (ushort)s.Rhw.Range,
        });
    }

    /// <summary>clif_mercenary_updatestatus: ZC_MER_PAR_CHANGE.</summary>
    public static void UpdateStatus(Player sd, ushort type, IRandom? rnd, long now)
    {
        if (sd.Merc is not { } md) return;
        var s = md.Status;
        int value;
        switch (type)
        {
            case SpAtk1:
                value = Math.Clamp((rnd?.Next(s.Rhw.Atk2 - s.Rhw.Atk + 1) ?? 0) + s.Batk + s.Rhw.Atk, 0, short.MaxValue);
                break;
            case SpMatk1: value = Math.Min(s.MatkMax, ushort.MaxValue); break;
            case SpHit: value = s.Hit; break;
            case SpCritical: value = s.Cri / 10; break;
            case SpDef1: value = s.Def; break;
            case SpMdef1: value = s.Mdef; break;
            case SpMercFlee: value = s.Flee; break;
            case SpAspd: value = s.Amotion; break;
            case SpHp: value = md.Hp; break;
            case SpMaxHp: value = s.MaxHp; break;
            case SpSp: value = md.Sp; break;
            case SpMaxSp: value = s.MaxSp; break;
            case SpMercKills: value = md.KillCount; break;
            case SpMercFaith: value = Faith(md); break;
            default: value = 0; break;
        }
        sd.Send(new ZcMerParChange { Type = type, Value = (uint)value });
    }
}
