// Natural HP / SP regeneration of players. Ported from rathena src/map/status.cpp:5264-5345 (status_calc_regen, the
// player part), 5377-5440 (status_calc_regen_rate, the player part), 15444-15664 (status_natural_heal,
// status_natural_heal_timer), src/map/pc.cpp:2152-2153 (the regen ticks start at login) and 3026-3050
// (pc_updateweightstatus: regen.state.overweight at natural_heal_weight_rate, kept by Status/WeightStatus.cs)
// (commit 1c33058), GPL-3.0.
//
// SC_TENSIONRELAX is decided when the regen rates are calculated (status_calc_regen_rate, status.cpp:5429-5436, run by
// status_calc_bl_main with SCB_REGEN, 6513-6514, and by skill_sit, skill.cpp:10796, 10821): an overweight flag is
// cleared there (1x HP regen), otherwise the HP and skill HP rates get +200; the end of the status sets the flag back
// while SC_WEIGHT50 / SC_WEIGHT90 is on (13810-13812). Only that part of the rates is kept (RegenState.RelaxHp); the
// other rates depend on the statuses alone and are worked out on each tick.
// rathena runs one timer for the whole server every NATURAL_HEAL_INTERVAL; here every map runs its own
// on its actor (same interval, its own previous tick). The regen values are worked out on each tick instead of
// being kept from status_calc_pc. The ticks start when the player is first seen by the timer (rathena: at login).
// The RENEWAL Monk SC_EXTREMITYFIST SP block (5418-5427) and Fury SP tick (15584-15588), the sitting regen (ssregen,
// MO_SPIRITSRECOVERY, 15489-15518) and the halved interval when sitting or in the guild's own castle (15533-15540).
// TK_HPTIME / TK_SPTIME rest (sd->state.rest from skill_sit, Skills/RogueSkills.SkillSit) and the RENEWAL Nibelungen
// HP / SP regen rate (5496-5502) are in.
// bHPLossRate / bSPLossRate / bHPRegenRate / bRegenPercent* (pc_bleeding, pc_regen), SC_REGENERATION and SC_GT_REVITALIZE
// (SuraSkills) are in. Elementals and mercenaries regenerate through
// ElementalPort.NaturalHeal and MercenaryPort.NaturalHeal on the same timer.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Status;

/// <summary>regen_data ticks of a player (regen.tick.hp / .sp and sregen.tick.hp / .sp).</summary>
public sealed class RegenState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, RegenState> States = new();

    public static RegenState Of(Player p) => States.GetValue(p, _ => new RegenState());

    public bool Started;
    public long TickHp, TickSp;
    public long SkillTickHp, SkillTickSp;
    public long SitTickHp, SitTickSp; // ssregen.tick
    /// <summary>regen.state.overweight: set by pc_updateweightstatus (Status/WeightStatus.cs), cleared by SC_TENSIONRELAX in
    /// CalcRegenRate and set again when SC_TENSIONRELAX ends (NaturalHeal.TensionRelaxEnded).</summary>
    public bool Overweight;
    /// <summary>The +200 of SC_TENSIONRELAX in regen.rate.hp and sregen.rate.hp at the last CalcRegenRate.</summary>
    public bool RelaxHp;
}

public static class NaturalHeal
{
    public const int Interval = 500; // map.hpp NATURAL_HEAL_INTERVAL

    [Flags]
    public enum Rgn { None = 0, Hp = 1, Sp = 2, Shp = 4, Ssp = 8 }

    private sealed class MapTicks { public long Prev; }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapInstance, MapTicks> Ticks = new();

    /// <summary>Adds the natural heal interval timer to the map's actor (status.cpp:16500).</summary>
    public static void Start(MapInstance map)
    {
        map.Actor.CheckAccess();
        Ticks.GetValue(map, _ => new MapTicks()).Prev = map.Now;
        map.Actor.AddTimer(map.Now + Interval, tick => Timer(map, tick), Interval);
    }

    /// <summary>status_natural_heal_timer.</summary>
    public static void Timer(MapInstance map, long tick)
    {
        var t = Ticks.GetValue(map, _ => new MapTicks { Prev = tick - Interval });
        var diff = tick - t.Prev;
        t.Prev = tick;
        if (map.Data is not { } data) return;
        foreach (var u in map.ForMap(mobs: false)) // map.Players, without its own copy
        {
            if (u is not Player p) continue;
            if (p.OnMap) Heal(map, data, p, tick, diff);
            if (p.Elem is { } ed && ed.Map == map) ElementalPort.NaturalHeal(map, ed, tick); // map_foreachregen: BL_ELEM too
            if (p.Homun is { } hom && hom.Map == map) HomunculusPort.NaturalHeal(map, hom, tick); // BL_HOM
            if (p.Merc is { } mer && mer.Map == map) MercenaryPort.NaturalHeal(map, mer, tick); // and BL_MER
        }
    }

    /// <summary>status_calc_regen for a player: (hp, sp, skill hp, skill sp) per tick.</summary>
    public static (int Hp, int Sp, int SkillHp, int SkillSp) Values(Player p)
    {
        var st = p.Status;
        var bonus = st.Bonus;
        var val = st.Vit / 5 + Math.Max(1, st.MaxHp / 200);
        if (bonus.HpRecovRate != 100) val = val * bonus.HpRecovRate / 100;
        var hp = Math.Clamp(val, 0, short.MaxValue);
        hp = Math.Clamp(Skills.ThirdJobExtras.RegenHp(p.Sc, hp), 0, short.MaxValue); // SC_GT_REVITALIZE (status.cpp:5450-5453)
        val = 1 + st.Int / 6 + st.MaxSp / 100;
        if (st.Int >= 120) val += (st.Int - 120) / 2 + 4;
        if (bonus.SpRecovRate != 100) val = val * bonus.SpRecovRate / 100;
        var sp = Math.Clamp(val, 0, short.MaxValue);
        int skill;
        if ((skill = SkillTree.Check(p, HpMeditatio)) > 0) sp = Math.Clamp(sp * (100 + 3 * skill) / 100, 1, short.MaxValue);
        // Only players have skill/sitting skill regen for now.
        val = 0;
        if ((skill = SkillTree.Check(p, SkillIds.SM_RECOVERY)) > 0) val += skill * 5 + skill * st.MaxHp / 500;
        var shp = Math.Clamp(val, 0, short.MaxValue);
        val = 0;
        if ((skill = SkillTree.Check(p, SkillIds.MG_SRECOVERY)) > 0) val += skill * 3 + skill * st.MaxSp / 500;
        if ((skill = SkillTree.Check(p, NjNinpou)) > 0) val += skill * 3 + skill * st.MaxSp / 500;
        if ((skill = SkillTree.Check(p, WmLesson)) > 0) val += 3 + 3 * skill;
        if (p.Sc.Get(Skills.ArchBishopSc.Ancilla) is { } ancilla) val += ancilla.Val2 / 100; // status.cpp:5317-5319 (30 / 100 = 0)
        var ssp = Math.Clamp(val, 0, short.MaxValue);
        return (hp, sp, shp, ssp);
    }

    /// <summary>regen->ssregen of a player: the regen only while sitting (status.cpp:5323-5341), with the Taekwon rest.</summary>
    public static (int Hp, int Sp) SitValues(Player p)
    {
        var st = p.Status;
        int hp = 0, sp = 0, skill;
        if ((skill = SkillTree.Check(p, MoSpiritsRecovery)) > 0) hp += skill * 4 + skill * st.MaxHp / 500;
        var rest = p.SkillState.Rest;
        if ((skill = SkillTree.Check(p, TkHpTime)) > 0 && rest) hp += skill * 30 + skill * st.MaxHp / 500;
        if ((skill = SkillTree.Check(p, TkSpTime)) > 0 && rest)
        {
            sp += skill * 3 + skill * st.MaxSp / 500;
            if ((skill = SkillTree.Check(p, SlKaina)) > 0) sp += (30 + 10 * skill) * sp / 100; // Power up Enjoyable Rest
        }
        if ((skill = SkillTree.Check(p, MoSpiritsRecovery)) > 0) sp += skill * 2 + skill * st.MaxSp / 500;
        return (Math.Clamp(hp, 0, short.MaxValue), Math.Clamp(sp, 0, short.MaxValue));
    }

    private const int TkHpTime = 422, TkSpTime = 423, SlKaina = 466; // skill.hpp e_skill

    /// <summary>
    /// regen.state.gc: in a castle its guild owns (pc.cpp:7126-7132). rathena sets it when the player arrives; here it is
    /// checked on each tick.
    /// </summary>
    private static bool InOwnCastle(MapInstance map, Player p)
    {
        if (p.Character.GuildId is not > 0 || map.World is not { } w || !w.MapFlags.On(map.Name, MapFlags.GvgCastle)) return false;
        return w.Data.Castles.ByMap(map.Name) is { } info && w.Guilds.FindCastle(info.Id) is { } gc && gc.GuildId == p.Character.GuildId;
    }

    private const int MoSpiritsRecovery = 260;
    private const int HpMeditatio = 363, NjNinpou = 533, WmLesson = 2412; // skill.hpp e_skill
    private const int SpiritSc = 184, SlMonk = 447; // SC_SPIRIT, SL_MONK

    /// <summary>status_calc_regen_rate for a player: the flags and the HP / SP rates in percent.</summary>
    public static (Rgn Flag, int RateHp, int RateSp) Rates(Player p, Data.StatusDb db, (int Hp, int Sp, int SkillHp, int SkillSp) v)
    {
        var flag = Rgn.Hp | Rgn.Sp;
        if (v.SkillHp != 0) flag |= Rgn.Shp;
        if (v.SkillSp != 0) flag |= Rgn.Ssp;
        int rateHp = 100, rateSp = 100;
        var sc = p.Sc;
        bool Has(string name) => db.IdOf(name) is >= 0 and var id && sc.Has(id);
        // No HP or SP regen
        if ((sc.Has(Sc.Poison) && !sc.Has(Sc.SlowPoison)) || (sc.Has(Sc.DPoison) && !sc.Has(Sc.SlowPoison)) || Has("BERSERK")
            || sc.Has(Sc.TrickDead) || sc.Has(Sc.Bleeding) || (db.IdOf("MAGICMUSHROOM") is >= 0 and var mm && sc.Get(mm) is { Val3: 1 })
            || Has("SATURDAYNIGHTFEVER") || Has("REBOUND") || Has("NORECOVER_STATE"))
            flag = Rgn.None;
        // No natural SP regen
        if (Has("DANCING") || sc.Has(Sc.MaximizePower) || (db.IdOf("OBLIVIONCURSE") is >= 0 and var oc && sc.Get(oc) is { Val3: 1 }))
            flag &= ~Rgn.Sp;
        if (RegenState.Of(p).RelaxHp) rateHp += 200; // SC_TENSIONRELAX, decided by CalcRegenRate
        if (sc.Get(Skills.LordKnightSc.Regeneration) is { } regen) // SC_REGENERATION (status.cpp:5442-5449)
        {
            if (regen.Val4 == 0) { rateHp += regen.Val2 * 100; rateSp += regen.Val3 * 100; }
            else flag &= ~(Rgn)regen.Val4; // Remove regen as specified by val4
        }
        if (sc.Has(Sc.Magnificat)) rateSp += 100;
        rateHp += ThirdJobHooks2.RegenHp(sc); // SC_SIRCLEOFNATURE (status.cpp:5504-5505)
        rateSp += ThirdJobHooks2.RegenSp(sc); // SC_SONGOFMANA (status.cpp:5506-5507)
        // RENEWAL Ring of Nibelungen (status.cpp:5496-5502): one of the regens doubled
        var nbl = BardSkills.Nibelungen(sc);
        if (nbl == BardSkills.RingNblHpRegen) rateHp += 100;
        else if (nbl == BardSkills.RingNblSpRegen) rateSp += 100;
        return (flag, rateHp, rateSp);
    }

    /// <summary>
    /// The SC_TENSIONRELAX part of status_calc_regen_rate (status.cpp:5429-5436): with the status on, an overweight flag is
    /// cleared (1x HP regen) or else the HP and skill HP rates get +200. Run where rathena runs status_calc_regen_rate:
    /// status_calc_bl_main with SCB_REGEN (StatusNotify.Recalc) and skill_sit's rest changes (Skills/RogueSkills.SkillSit).
    /// </summary>
    public static void CalcRegenRate(Player p, Data.StatusDb db)
    {
        var r = RegenState.Of(p);
        r.RelaxHp = false;
        if (db.IdOf("TENSIONRELAX") is not (>= 0 and var relax) || !p.Sc.Has(relax)) return;
        if (r.Overweight) r.Overweight = false; // 1x HP regen
        else r.RelaxHp = true;
    }

    /// <summary>status_change_end SC_TENSIONRELAX (status.cpp:13810-13812): add the overweight flag back.</summary>
    public static void TensionRelaxEnded(Player p)
    {
        if (p.Sc.Has(Sc.Weight50) || p.Sc.Has(Sc.Weight90)) RegenState.Of(p).Overweight = true;
    }

    /// <summary>status_natural_heal for one player; prev is natural_heal_prev_tick, diff natural_heal_diff_tick.</summary>
    public static Rgn Heal(MapInstance map, GameData data, Player p, long prev, long diff)
    {
        var r = RegenState.Of(p);
        if (!r.Started)
        {
            r.Started = true;
            r.TickHp = r.TickSp = prev; // pc_setnewpc: regen.tick.hp / .sp = tick
        }
        var bc = data.Battle;
        var st = p.Status;
        var c = p.Character;
        var v = Values(p);
        var sit = SitValues(p); // regen->ssregen
        // regen.state.overweight, kept by pc_updateweightstatus (Status/WeightStatus.cs) and CalcRegenRate
        var overweight = r.Overweight;
        var (flag, rateHp, rateSp) = Rates(p, data.StatusChanges, (v.Hp, v.Sp, v.SkillHp | sit.Hp, v.SkillSp | sit.Sp));
        // RENEWAL: a Monk's Asura Strike state stops natural SP regen unless soul linked (status.cpp:5422-5425)
        var monk = p.Sc.Get(SpiritSc) is not { Val2: SlMonk } && data.Jobs.IsJob(data.Jobs.Get(c.Class)?.MapId ?? 0, Data.JobDb.SecondMask, "MONK");
        if (monk && p.Sc.Has(MonkSc.ExtremityFist)) flag &= ~Rgn.Sp;
        var block = st.Bonus.RegenBlock;
        if ((flag & Rgn.Hp) != 0 && (block & 1) != 0) flag &= ~(Rgn.Hp | Rgn.Shp);
        if ((flag & Rgn.Sp) != 0 && (block & 2) != 0) flag &= ~(Rgn.Sp | Rgn.Ssp);
        // Only skill-based regen is disabled at max HP/SP
        if ((flag & Rgn.Shp) != 0 && c.Hp >= c.MaxHp) flag &= ~Rgn.Shp;
        if ((flag & Rgn.Ssp) != 0 && c.Sp >= c.MaxSp) flag &= ~Rgn.Ssp;
        if (flag != 0 && (p.IsDead || (StatusChange.Option(p) & (OptionHide | OptionCloak | OptionChasewalk)) != 0
                          || (data.StatusChanges.IdOf("_INVISIBILITY") is >= 0 and var inv && p.Sc.Has(inv))))
            flag = Rgn.None;
        RegenBonuses(map, p, diff); // pc_bleeding, pc_regen (status.cpp:15482-15487)
        var skillInterval = bc.Get("natural_heal_skill_interval", 10000);
        var sitting = Sitting.IsSitting(p);
        if ((flag & (Rgn.Shp | Rgn.Ssp)) != 0 && sitting)
        {
            // Apply sitting regen bonus (status.cpp:15489-15518); ssregen rates stay 100
            if ((flag & Rgn.Shp) != 0)
            {
                var rate = diff;
                if (overweight) rate /= 2; // Half as fast when overweight.
                r.SitTickHp += rate;
                while (r.SitTickHp >= skillInterval)
                {
                    r.SitTickHp -= skillInterval;
                    if (SkillHeal(map, p, sit.Hp, 0) < sit.Hp) { flag &= ~Rgn.Shp; break; } // Full
                }
            }
            if ((flag & Rgn.Ssp) != 0)
            {
                var rate = diff;
                if (overweight) rate /= 2;
                r.SitTickSp += rate;
                while (r.SitTickSp >= skillInterval)
                {
                    r.SitTickSp -= skillInterval;
                    if (SkillHeal(map, p, 0, sit.Sp) < sit.Sp) { flag &= ~Rgn.Ssp; break; } // Full
                }
            }
        }
        if (flag != 0 && overweight) flag = Rgn.None;
        if (p.IsWalking)
        {
            flag &= ~(Rgn.Shp | Rgn.Ssp);
            flag &= ~Rgn.Hp; // players do not recover HP while walking (no regen.state.walk)
        }
        var multi = 1;
        if ((flag & (Rgn.Hp | Rgn.Sp)) != 0)
        {
            if (sitting) multi += 1; // This causes the interval to be halved
            if (InOwnCastle(map, p)) multi += 1; // regen.state.gc
        }

        // Natural Hp regen
        if ((flag & Rgn.Hp) != 0)
        {
            // Interval to next recovery tick
            var rate = (int)(bc.Get("natural_healhp_interval", 6000) / (rateHp / 100.0 * multi));
            // Our timer system isn't 100% accurate so make sure we use the closest interval
            rate -= Interval / 2;
            if (r.TickHp + rate <= prev)
            {
                r.TickHp = prev;
                if (c.Hp >= c.MaxHp) flag &= ~(Rgn.Hp | Rgn.Shp);
                else if (PlayerCommands.Heal(map, p, v.Hp, 0, 1) < v.Hp) flag &= ~Rgn.Shp; // Full
            }
        }
        else r.TickHp = prev;

        // Natural SP regen
        if ((flag & Rgn.Sp) != 0)
        {
            var rate = (int)(bc.Get("natural_healsp_interval", 8000) / (rateSp / 100.0 * multi));
            if (monk && p.Sc.Has(MonkSc.ExplosionSpirits)) rate *= 2; // RENEWAL: Tick is doubled in Fury state
            rate -= Interval / 2;
            if (r.TickSp + rate <= prev)
            {
                r.TickSp = prev;
                if (c.Sp >= c.MaxSp) flag &= ~(Rgn.Sp | Rgn.Ssp);
                else if (PlayerCommands.Heal(map, p, 0, v.Sp, 1) < v.Sp) flag &= ~Rgn.Ssp; // Full
            }
        }
        else r.TickSp = prev;

        // Skill regen
        if ((flag & Rgn.Shp) != 0)
        {
            r.SkillTickHp += r.RelaxHp ? diff * 3 : diff; // sregen->rate.hp (300 with SC_TENSIONRELAX, status.cpp:5433-5434)
            while (r.SkillTickHp >= skillInterval)
            {
                r.SkillTickHp -= skillInterval;
                if (SkillHeal(map, p, v.SkillHp, 0) < v.SkillHp) break; // Full
            }
        }
        if ((flag & Rgn.Ssp) != 0)
        {
            r.SkillTickSp += diff;
            while (r.SkillTickSp >= skillInterval)
            {
                r.SkillTickSp -= skillInterval;
                if (SkillHeal(map, p, 0, v.SkillSp) < v.SkillSp) break; // Full
            }
        }
        return flag;
    }

    /// <summary>
    /// status_heal(bl, hp, sp, 0, 3) -> pc_heal type 3 (pc.cpp:10663-10690): clif_heal shows the amount and
    /// clif_update_hp updates the party / battleground bars; no ZC_PAR_CHANGE.
    /// </summary>
    /// <summary>
    /// pc_bleeding (bHPLossRate, bSPLossRate; HP loss never kills) and pc_regen (bHPRegenRate, bSPRegenRate,
    /// bRegenPercentHP, bRegenPercentSP), each entry ticking every Rate ms of natural heal time.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:12915-12985 (commit 1c33058), GPL-3.0
    public static void RegenBonuses(MapInstance map, Player p, long diff)
    {
        var b = StatusCalcPort.BonusOf(p);
        if (b.HpLoss.Count == 0 && b.SpLoss.Count == 0 && b.HpRegen.Count == 0 && b.SpRegen.Count == 0
            && b.PercentHpRegen.Count == 0 && b.PercentSpRegen.Count == 0) return;
        var c = p.Character;
        static int Ticks(RegenBonus it, long diff, int per)
        {
            var sum = 0;
            it.Tick += diff;
            while (it.Tick >= it.Rate)
            {
                sum += per;
                it.Tick -= it.Rate;
            }
            return sum;
        }
        if (!p.IsDead && (b.HpLoss.Count > 0 || b.SpLoss.Count > 0))
        {
            int hp = 0, sp = 0;
            foreach (var it in b.HpLoss)
            {
                hp += Ticks(it, diff, it.Value);
                if (hp >= c.Hp) hp = c.Hp - 1; // script drains cannot kill you
            }
            foreach (var it in b.SpLoss) sp += Ticks(it, diff, it.Value);
            if (hp > 0 || sp > 0) PlayerCommands.Heal(map, p, -hp, -sp, 1); // status_zap
        }
        if (b.HpRegen.Count > 0 || b.SpRegen.Count > 0 || b.PercentHpRegen.Count > 0 || b.PercentSpRegen.Count > 0)
        {
            int hp = 0, sp = 0;
            foreach (var it in b.HpRegen) hp += Ticks(it, diff, it.Value);
            foreach (var it in b.SpRegen) sp += Ticks(it, diff, it.Value);
            foreach (var it in b.PercentHpRegen) hp += Ticks(it, diff, c.MaxHp * it.Value / 100);
            foreach (var it in b.PercentSpRegen) sp += Ticks(it, diff, c.MaxSp * it.Value / 100);
            if (hp > 0 || sp > 0) PlayerCommands.Heal(map, p, hp, sp, 0); // status_heal(sd, hp, sp, 0)
        }
    }

    private static int SkillHeal(MapInstance map, Player p, int hp, int sp)
    {
        var c = p.Character;
        if (p.IsDead || c.Hp == 0) return 0;
        if (hp > c.MaxHp - c.Hp) hp = c.MaxHp - c.Hp;
        if (sp > c.MaxSp - c.Sp) sp = c.MaxSp - c.Sp;
        hp = Math.Max(hp, 0);
        sp = Math.Max(sp, 0);
        if (hp == 0 && sp == 0) return 0;
        c.Hp += hp;
        c.Sp += sp;
        if (hp > 0)
        {
            p.Send(new ZcRecovery { Type = Sp.Hp, Amount = hp });
            if (c.PartyId is > 0 && map.Social is { } social) social.Parties.OnHpChanged(p); // clif_update_hp
            if (Battle.Battlegrounds.BgIdOf(p) != 0) map.World?.Battlegrounds.SendHp(p);
        }
        if (sp > 0) p.Send(new ZcRecovery { Type = Sp.Sp_, Amount = sp });
        return hp + sp;
    }
}
