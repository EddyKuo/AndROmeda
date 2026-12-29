// Status changes on any unit (rathena status_change / status_change_entry). Ported from rathena
// src/map/status.cpp (commit 1c33058), GPL-3.0:
//   status_get_sc_def 9620-9990 (Renewal branches), status_change_start 10152-12930 (the generic
//   checks, the hardcoded cures 10700-10760, the val setup of the statuses below 10840-11680, the
//   opt1/opt2/option update and the timer), status_change_end 13430-13760 (the generic part),
//   status_change_clear 13366-13428 (death), status_change_timer 14131-14290 for HIDING, SIGHT,
//   RUWACH, POISON and STONE, status_get_sc_interval 9570-9590; clif_status_change
//   (src/map/clif.cpp:6471-6560) and clif_changeoption (clif.cpp:4360-4400).
// Statuses whose start values and effects are ported: Stone and StoneWait (Stone Curse: the wait,
// then SC_STONE; status.cpp:10250, 14116), Freeze, Stun, Poison, Curse, Blind (icon only), Provoke, Endure,
// Concentrate, Hiding, Angelus, Blessing, Signum Crucis, Increase/Decrease AGI, Trick Dead, Sight,
// Ruwach. Others start with the database data (icon, opt, states) and their raw values only.
// SCSTART_LOADED (statuses saved over logout, Status/ScData.cs): no resistance, no val setup, the interval statuses
// restart their timer from the saved tick (status.cpp:13026-13051), DisplayPc statuses send no icon.
// status_change_isDisabledOnMap (status_disabled.txt) since rules47a: Status/StatusDisabled.cs.
// sc_display (the statuses shown to late viewers, clif_efst_status_change_sub) since view49: Status/ScDisplay.cs.
// Left out:
// SC_GRAVITYCONTROL / Madogear / Spirit links, devotion copies,
// EndOnEnd, opt1/opt2 in the unit's appear packets, Sight/Ruwach
// revealing traps, dead_sit view data for Trick Dead.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Status;

/// <summary>sc_type values (status.hpp) the server code names; StatusChangeTests checks them against rathena.</summary>
public static class Sc
{
    public const int AllRiding = 592; // SC_ALL_RIDING: the Reins of Mount
    public const int None = -1, Stone = 0, Freeze = 1, Stun = 2, Sleep = 3, Poison = 4, Curse = 5, Silence = 6, Confusion = 7, Blind = 8,
        Bleeding = 9, DPoison = 10, StoneWait = 11, Provoke = 20, Endure = 21, TwoHandQuicken = 22, Concentrate = 23, Hiding = 24, Cloaking = 25,
        EncPoison = 26, PoisonReact = 27, Quagmire = 28, Angelus = 29, Blessing = 30, SignumCrucis = 31, IncreaseAgi = 32, DecreaseAgi = 33,
        SlowPoison = 34, Impositio = 35, Suffragium = 36, Aspersio = 37, Benedictio = 38, Kyrie = 39, Magnificat = 40, Gloria = 41,
        Aeterna = 42, Adrenaline = 43, WeaponPerfection = 44, OverThrust = 45, MaximizePower = 46, TrickDead = 47, Splasher = 78,
        Adrenaline2 = 145, MaxOverThrust = 156, AutoGuard = 76, ReflectShield = 77, Providence = 79, Defender = 80,
        SpearQuicken = 86, Shrink = 159,
        AutoBerserk = 85, AutoCounter = 87, Sight = 88, SafetyWall = 89, Ruwach = 90, OneHand = 150, SightBlaster = 160, Ankle = 65, Stop = 182, Pneuma = 268, Burning = 310,
        NoChat = 106, // SC_NOCHAT: the manner system's mute (Status/Manner.cs)
        Jailed = 249, // SC_JAILED: pc_jail, the macro detector's jail (Status/Jail.cs)
        BossMapInfo = 259, // SC_BOSSMAPINFO: the Convex Mirror (Status/BossMapInfo.cs)
        Autotrade = 269, // SC_AUTOTRADE: @autotrade with at_timeout (Items/Autotrade.cs)
        PushCart = 518, // SC_PUSH_CART: the cart (Items/Cart.cs keeps it in step with CartState)
        Weight50 = 53, Weight90 = 54, // SC_WEIGHT50 / SC_WEIGHT90: started and ended only by Status/WeightStatus.cs
        SubWeaponProperty = 885; // SC_SUB_WEAPONPROPERTY: val1 element, val2 % of weapon ATK added in that element
}

/// <summary>SCSTART_* (status.hpp e_status_change_start_flags).</summary>
[Flags]
public enum ScStart { None = 0, NoAvoid = 0x01, NoTickDef = 0x02, Loaded = 0x04, NoRateDef = 0x08, NoIcon = 0x10 }

public sealed class StatusChangeEntry
{
    public int Type { get; init; }
    public int Val1, Val2, Val3, Val4;
    /// <summary>When the status ends (map clock); long.MaxValue for INFINITE_TICK.</summary>
    public long EndTick { get; internal set; }
    public int Total { get; internal set; }
    internal TimerHandle? Timer;
    /// <summary>What <see cref="Timer"/> runs (StatusChange.TimerInterval / TimerEnd / TimerRefreshEnd), to arm it again on
    /// another map's actor with the same due time (Units/MobWarp.cs).</summary>
    internal int TimerKind;
}

/// <summary>status_change: the active entries plus opt1/opt2/opt3/option and the cant.* counters.</summary>
public sealed class StatusChanges
{
    private readonly Dictionary<int, StatusChangeEntry> _entries = new();
    public StatusChangeEntry? Get(int type) => _entries.GetValueOrDefault(type);
    public bool Has(int type) => _entries.ContainsKey(type);
    public bool Empty => _entries.Count == 0;
    public IEnumerable<StatusChangeEntry> All => _entries.Values;
    public int Opt1 { get; internal set; }
    public int Opt2 { get; internal set; }
    public int Opt3 { get; internal set; }
    /// <summary>OPTION_* for units without a CharacterRow (monsters); players keep theirs in Character.Option.</summary>
    public int Option { get; internal set; }
    public int CantMove { get; internal set; }
    public int CantCast { get; internal set; }
    public int CantAttack { get; internal set; }
    public int CantPickup { get; internal set; }
    public int CantDrop { get; internal set; }
    /// <summary>
    /// sc->lastEffect: a RemoveOnDamaged status with an opt1 that a hit just ended, still counted by the Fail lists for
    /// the rest of that attack (status.cpp:1574-1578); <see cref="LastEffectUntil"/> stands for status_clear_lastEffect_timer.
    /// </summary>
    public int LastEffect { get; internal set; } = Sc.None;
    /// <summary>When sc->lastEffect is cleared (the +10 ms status_clear_lastEffect_timer, status.cpp:15670-15680).</summary>
    public long LastEffectUntil { get; internal set; }

    /// <summary>sd->sc_display / nd->sc_display (Status/ScDisplay.cs): kept for players and NPCs only.</summary>
    internal List<ScDisplayEntry> Display { get; } = [];

    internal void Set(StatusChangeEntry e) => _entries[e.Type] = e;
    internal bool Remove(int type) => _entries.Remove(type);
}

public static class StatusChange
{
    public const long Infinite = long.MaxValue;

    public static StatusChanges Of(Unit u) => u.Sc;
    public static int Option(Unit u) => u is Player p ? p.Character.Option : u.Sc.Option;

    private static void SetOption(Unit u, int option)
    {
        if (u is Player p) p.Character.Option = option;
        else u.Sc.Option = option;
    }

    /// <summary>pc_ishiding / status_isinvisible: hidden or cloaked.</summary>
    /// <summary>
    /// status_calc_state for one plain state of status.yml (sc.cant.chat, sc.cant.equip, sc.cant.unequip, status.cpp:5697-5793):
    /// true when any status on the unit lists it. The *Cond variants are not checked here.
    /// </summary>
    public static bool HasState(World.GameData data, Unit u, string state) =>
        !u.Sc.Empty && u.Sc.All.Any(e => data.StatusChanges.Get(e.Type)?.States.Contains(state) == true);

    public static bool IsHiding(Unit u) => (Option(u) & (OptionHide | OptionCloak)) != 0;

    /// <summary>
    /// OPTION_HIDE alone: what status_check_skilluse's flag 2 (area and ground hits, hide_flag = OPTION_HIDE) and
    /// skill_unit_onplace look at (status.cpp:2230-2231, skill.cpp:6392). Cloaking does not protect there.
    /// </summary>
    public static bool HasOptionHide(Unit u) => (Option(u) & OptionHide) != 0;

    // Ported from rathena src/map/battle.cpp battle_check_undead (commit 1c33058), GPL-3.0
    /// <summary>battle_check_undead with undead_detect_type 0 (element only).</summary>
    public static bool IsUndead(int race, int defEle, BattleConfig bc) => bc.Get("undead_detect_type", 0) switch
    {
        0 => defEle == EleUndead,
        1 => race == RcUndead,
        _ => defEle == EleUndead || race == RcUndead,
    };

    private static int Level(Unit u) => u switch { Player p => p.Character.BaseLevel, Mob m => m.Level, _ => 1 };

    /// <summary>status_get_sc_def (Renewal): the resisted duration, or 0 when the status does not start.</summary>
    // Ported from rathena src/map/status.cpp:9620-9990 (commit 1c33058), GPL-3.0

    public static long ScDef(MapInstance map, Unit? src, Unit bl, int type, int rate, long tick, ScStart flag, StatusChangeData? scdb)
    {
        if (src is null) return tick != 0 ? tick : 1;
        var status = Combat.StatusOf(bl);
        var bc = map.Data!.Battle;
        int scDef = 0, tickDef = -1, scDef2 = 0, tickDef2 = 0;
        var levelAdv = (int)Math.Pow(Math.Max(0, Level(src) - Level(bl)), 2) / 5 * 100;
        switch (type)
        {
            case Sc.Poison or Sc.DPoison: scDef = status.Vit * 100 - levelAdv; tickDef2 = -2000; break;
            case Sc.Stun: scDef = status.Vit * 100 - levelAdv; tickDef2 = -500; break;
            case Sc.Silence: scDef = status.Int * 100 - levelAdv; tickDef2 = -2000; break;
            case Sc.Bleeding: scDef = status.Agi * 100 - levelAdv; tickDef2 = -12000; break;
            case Sc.Sleep: scDef = status.Agi * 100 - levelAdv; tickDef2 = -2000; break;
            case Sc.StoneWait or Sc.Freeze: scDef = status.Mdef * 100 - levelAdv; tickDef2 = -3000; break;
            case Sc.Curse:
                if (status.Luk == 0) return 0;
                scDef = status.Luk * 100 - levelAdv; tickDef2 = -2000; break;
            case Sc.Blind: scDef = status.Int * 100 - levelAdv; tickDef2 = -2000; break;
            case Sc.Confusion: scDef = status.Luk * 100 - levelAdv; tickDef2 = -2000; break; // RENEWAL (status.cpp:9765-9774)
            case Sc.DecreaseAgi:
                if (bl is Player) tick /= 2;
                scDef2 = status.Mdef * 100;
                break;
            case Skills.LordKnightSc.JointBeat: // status.cpp:9780-9782
                tickDef2 = Skills.LordKnightSkills.JointBeatTickDef2(status);
                break;
            case Skills.ThirdJobGapSc.Netherworld: // status.cpp:9786-9789
                tickDef2 = Skills.ThirdJobGapSkills.NetherworldTickDef2(bl);
                break;
            case Skills.MinstrelSc.VoiceOfSiren or Skills.MinstrelSc.DeepSleep: // status.cpp:9783-9785, 9848-9851
                tickDef2 = Skills.MinstrelSkills.TickDef2(bl, type, status);
                break;
            // The third-job debuffs (status.cpp:9790-9857). status_get_base_status and sd->status stand in as the current
            // stats, except sd->status.str, which is the character's own STR.
            case Skills.WarlockSc.MarshOfAbyss: tickDef2 = (status.Int + status.Luk) * 50; break;
            case Skills.WarlockSc.Stasis: tickDef2 = (status.Vit + status.Dex) * 50; break;
            case Skills.WarlockSc.WhiteImprison:
                if (src == bl) break; // 100 % on the caster
                scDef = status.Str * 20 + Level(bl) * 20 + status.Luk * 10;
                tickDef2 = -2000;
                break;
            case Skills.RuneKnightSc.Fear: scDef = status.Int * 20 + Level(bl) * 20 + status.Luk * 10; tickDef2 = -4000; break;
            case Skills.RangerSc.Burning: scDef = status.Agi * 20 + Level(bl) * 20 + status.Luk * 10; tickDef2 = -2000; break;
            case Skills.RangerSc.Freezing: tickDef2 = (status.Vit + status.Dex) * 50; break;
            case Skills.GuillotineCrossSkills.ScOblivionCurse: // 100% - (100 - 0.8 x INT)
                scDef = Math.Max(status.Int * 80, 500); // minimum of 5% resist
                tickDef = 0;
                tickDef2 = (status.Vit + status.Luk) * 500;
                break;
            case Skills.GuillotineCrossSkills.ScToxin or Skills.GuillotineCrossSkills.ScParalyse or Skills.GuillotineCrossSkills.ScVenomBleed
                or Skills.GuillotineCrossSkills.ScMagicMushroom or Skills.GuillotineCrossSkills.ScDeathHurt
                or Skills.GuillotineCrossSkills.ScPyrexia or Skills.GuillotineCrossSkills.ScLeechesEnd:
                tickDef2 = (status.Vit + status.Luk) * 500;
                break;
            case Skills.RangerSc.Bite: scDef2 = status.Agi * 25; break; // {(base chance) - (target AGI / 4)}
            case Skills.RangerSc.ElectricShocker: tickDef2 = (status.Vit + status.Agi) * 70; break;
            case Skills.SorcererSc.Crystalize: tickDef2 = status.Vit * 100; break;
            case Skills.SorcererSc.VacuumExtreme: tickDef2 = (bl is Player vp ? vp.Character.Str : status.Str) * 50; break;
            case Skills.KagerouOboroSc.Kyougaku: tickDef2 = 30 * status.Int; break;
            case Skills.HomunSSkills.ScParalysis: tickDef2 = (status.Vit + status.Luk) * 50; break;
            case Skills.RebellionSc.BTrap: tickDef = (bl is Player bp ? bp.Character.Str : status.Str) * 50; break;
            case ScNoRecoverState: tickDef2 = status.Luk * 100; break;
            default:
                if (!(map.Random.Next(10000) < rate)) return 0;
                return tick != 0 ? tick : 1;
        }
        scDef += Skills.PaladinSkills.ScResistScDef(bl.Sc, type); // SC_SCRESIST, else SC_SIEGFRIED (status.cpp:9900-9904, RENEWAL)
        if (bl is Player)
        {
            var r = bc.Get("pc_status_def_rate", 100);
            if (r != 100) { scDef = scDef * r / 100; scDef2 = scDef2 * r / 100; tickDef = tickDef * r / 100; tickDef2 = tickDef2 * r / 100; }
            scDef = Math.Clamp(scDef, 0, bc.Get("pc_max_status_def", 100) * 100);
            scDef2 = Math.Clamp(scDef2, 0, bc.Get("pc_max_status_def", 100) * 100);
        }
        else
        {
            var r = bc.Get("mob_status_def_rate", 100);
            if (r != 100) { scDef = scDef * r / 100; scDef2 = scDef2 * r / 100; tickDef = tickDef * r / 100; tickDef2 = tickDef2 * r / 100; }
            scDef = Math.Clamp(scDef, 0, bc.Get("mob_max_status_def", 100) * 100);
            scDef2 = Math.Clamp(scDef2, 0, bc.Get("mob_max_status_def", 100) * 100);
        }
        if (tickDef == -1) tickDef = scDef;
        if ((flag & ScStart.NoRateDef) == 0)
        {
            rate -= rate * scDef / 10000;
            rate -= scDef2;
            if (bl is Player rp) // item resistance, bonus2 bResEff (status.cpp:9933-9939)
                foreach (var it in StatusCalcPort.BonusOf(rp).ResEff)
                    if (it.Id == type) rate -= rate * it.Val / 10000;
            if (rate > 0 && rate % 10 != 0) rate += 10 - rate % 10;
        }
        rate = Math.Max(rate, scdb?.MinRate ?? 0);
        if (rate < 10000 && (rate <= 0 || !(map.Random.Next(10000) < rate))) return 0;
        if ((flag & ScStart.NoTickDef) != 0) return Math.Max(tick, scdb?.MinDuration ?? 0);
        tick -= tick * tickDef / 10000;
        if (bl is Player tp) // RENEWAL: item resistance also shortens the duration (status.cpp:9959-9966)
            foreach (var it in StatusCalcPort.BonusOf(tp).ResEff)
                if (it.Id == type) tick -= tick * it.Val / 10000;
        tick -= tickDef2;
        return Math.Max(tick, scdb?.MinDuration ?? 0);
    }

    /// <summary>sc_start4 / status_change_start. Returns whether the status was started (or a cure applied).</summary>
    // Ported from rathena src/map/status.cpp:10152-12930 (commit 1c33058), GPL-3.0
    public static bool Start(MapInstance map, Unit? src, Unit bl, int type, int rate, int val1, int val2, int val3, int val4,
        long duration, ScStart flag = ScStart.None)
    {
        var data = map.Data;
        if (data?.StatusChanges.Get(type) is not { } scdb) return false;
        var sc = bl.Sc;
        if (bl.IsDead || bl is Skills.SkillUnitBl) return false; // status_get_sc is null for BL_SKILL
        if (StatusDisabled.OnMap(map, type)) return false; // status_change_isDisabledOnMap (status.cpp:10176-10177)
        var status = Combat.StatusOf(bl);
        var mode = bl is Mob mob ? (uint)mob.Mode : 0u;
        if ((mode & (uint)MobMode.StatusImmune) != 0 && (flag & ScStart.NoAvoid) == 0 && scdb.Flags.Contains("BossResist")) return false;
        if ((mode & (uint)MobMode.Mvp) != 0 && (flag & ScStart.NoAvoid) == 0 && scdb.Flags.Contains("MvpResist")) return false;
        if (scdb.EndReturn.Count > 0)
        {
            var removed = false;
            foreach (var t in scdb.EndReturn)
                if (sc.Has(t)) { End(map, bl, t); removed = true; }
            if (removed) return true;
        }
        foreach (var t in scdb.Fail)
            if (sc.Has(t) || (sc.LastEffect == t && map.Now < sc.LastEffectUntil)) return false; // status.cpp:10220-10224
        if ((flag & (ScStart.NoAvoid | ScStart.Loaded)) == 0)
        {
            duration = ScDef(map, src, bl, type, rate, duration, flag, scdb);
            if (duration == 0) return false;
        }
        var tick = duration == -1 ? Infinite : duration; // INFINITE_TICK (-1, a Duration of -1 in skill_db) is long.MaxValue here
        switch (type)
        {
            case Sc.Stone or Sc.StoneWait or Sc.Freeze:
                if ((flag & ScStart.NoAvoid) == 0)
                {
                    if (data.Battle.Get("undead_detect_type", 0) == 0 && status.Race == RcUndead) return false;
                    if (IsUndead(status.Race, status.DefEle, data.Battle)) return false;
                }
                break;
            case Sc.Kyrie when bl is Mob: // status.cpp:10332-10336
                return false;
            case >= Skills.MercenarySkills.ScMercFleeUp and <= Skills.MercenarySkills.ScMercHitUp when bl is not Mercenary: // status.cpp:10456-10462
                return false; // Stats only for Mercenaries
            case Sc.Adrenaline or Sc.Adrenaline2: // status.cpp:10337-10344
                if (bl is Player ap && data.Skills.Get(type == Sc.Adrenaline ? Skills.SkillIds.BS_ADRENALINE : Skills.SkillIds.BS_ADRENALINE2) is { } ask
                    && !Skills.UnitSkill.WeaponOk(ap, ask.Require.Weapon)) return false;
                break;
            case >= 203 and <= 208: // SC_STRFOOD .. SC_LUKFOOD: not over a stronger food of the Cash Shop (status.cpp:10464-10487)
                if (sc.Get(CashFood(type)) is { } cash && cash.Val1 > val1) return false;
                break;
            case >= 303 and <= 308: // SC_FOOD_STR_CASH .. SC_FOOD_LUK_CASH: not over a stronger normal food (10488-10511)
                if (sc.Get(CashFood(type)) is { } food && food.Val1 > val1) return false;
                break;
            case Sc.Cloaking: // status.cpp:10345-10352: no cloaking with no wall and a low skill level
                if (bl is Player cp && Skills.SkillTree.Check(cp, Skills.SkillIds.AS_CLOAKING) < 3 && !Skills.AssassinSkills.CheckCloaking(map, bl, null))
                    return false;
                break;
        }
        if (Skills.SkillStatusHooks.Check(map, src, bl, type, ref val2, tick, flag) is { } hooked) return hooked; // strips, Close Confine
        if (!Skills.GuildActiveSkills.CanStart(bl, type, val4)) return false; // the master's guild aura (status.cpp:10788-10794)
        // Hardcoded cures (10700-10760)
        switch (type)
        {
            case Sc.Blessing:
                if (bl is Player)
                {
                    if (sc.Has(Sc.Curse)) { End(map, bl, Sc.Curse); return true; }
                    if (sc.Has(Sc.Stone)) { End(map, bl, Sc.Stone); return true; }
                }
                break;
            case Sc.Impositio: // replace a higher level effect with a lower one (status.cpp:10731-10734)
                if (sc.Get(Sc.Impositio) is { } imp && imp.Val1 > val1) End(map, bl, Sc.Impositio);
                break;
            case Sc.Endure: // bNoWalkDelay is an endless Endure already (status.cpp:10735-10737)
                if (bl is Player ep && StatusCalcPort.BonusOf(ep).NoWalkDelay) return true;
                break;
            case Skills.SageSc.Deluge: // status.cpp:10723-10726: Deluge washes off the blindness of a Blinding Mist
                if (sc.Has(Skills.ProfessorSc.FogWall) && sc.Has(Sc.Blind)) End(map, bl, Sc.Blind);
                break;
        }
        // status.cpp:10759-10764: a self cast is not replaced by the weaker party share
        if (type is Sc.Adrenaline or Sc.Adrenaline2 or Sc.WeaponPerfection or Sc.OverThrust && sc.Get(type) is { } own && own.Val2 > val2)
            return false;
        if (sc.Opt1 != 0 && scdb.Opt1 != 0) // Check for OPT1 stacking (status.cpp:10667-10675): a new one ends stone, freeze, stun or sleep
            foreach (var t in sc.All.Where(x => data.StatusChanges.Get(x.Type) is { Opt1: not 0 }).Select(x => x.Type).ToList()) End(map, bl, t);
        foreach (var t in scdb.EndOnStart)
            if (sc.Has(t)) End(map, bl, t);

        // Refreshing an active status (status.cpp 10900-10990 for these types: replace when not weaker)
        if (sc.Get(type) is { } old)
        {
            if (type is Sc.Stone or Sc.Freeze or Sc.Stun or Sc.Sleep or Sc.Poison or Sc.Curse or Sc.Silence or Sc.Blind or Sc.Bleeding)
                return false; // statuses that cannot be stacked or overwritten
            if (Skills.MercenarySkills.IsKillBonus(type) && old.Val1 > val1) val1 = old.Val1; // keeps the level, renews the time (status.cpp:10751-10757)
            // a stronger one runs; the guild auras break out of status.cpp:10788-10794 before that default (10800-10804)
            if (type == Sc.Jailed) (val2, val3, val4) = (old.Val2, old.Val3, old.Val4); // When a player is already jailed, do not edit the jail data (status.cpp:10779-10784)
            else if (type == Skills.PaladinSc.Gospel && old.Val4 == Skills.SkillFlag.BctSelf) return false; // Must not override a casting gospel char. (10765-10768)
            else if (type == Sc.Endure && old.Val4 != 0 && val4 == 0) return true; // Don't let you override infinite endure. (10772-10774)
            else if (old.Val1 > val1 && type is not (Sc.Hiding or Sc.TrickDead) && !Skills.GuildActiveSkills.IsAuraSc(type)
                && type is not (Skills.SorcererSc.PropertyWalk or Skills.MechanicSc.ShapeShift) // 10785-10787
                && !scdb.Flags.Contains("OverlapIgnoreLevel")) return true; // a weaker potion, Devotion, combo ... renews (10800-10802)
            if (type is Sc.Hiding or Sc.TrickDead or Sc.Sight or Sc.Ruwach) { End(map, bl, type); return true; } // toggles
            End(map, bl, type, silent: true, refresh: true);
        }

        var tickTime = 0;
        // val setup (status.cpp:10840-11680); not when loading saved statuses (status.cpp:10812, ScData.cs)
        if ((flag & ScStart.Loaded) != 0)
        {
            switch (type) // Special considerations when loading SC data (status.cpp:13026-13051)
            {
                case Sc.Stone or Sc.StoneWait or Sc.Poison or Sc.DPoison or Sc.Bleeding or Sc.Burning:
                    tickTime = (int)Math.Min(tick, int.MaxValue); // the saved tick is the time to the next interval
                    tick = tickTime + Math.Max(val4, 0);
                    break;
                case Sc.NoChat or Sc.Jailed: // the saved tick runs into status_change_timer's SC_NOCHAT / SC_JAILED step
                    tickTime = (int)Math.Min(tick, int.MaxValue);
                    break;
            }
        }
        else switch (type)
        {
            case Sc.DecreaseAgi or Sc.IncreaseAgi: val2 = 2 + val1; break;
            case Sc.Endure:
                val2 = 7; // hit count
                if (val4 != 0) tick = Infinite;
                break;
            case Sc.SignumCrucis: val2 = 10 + 4 * val1; tick = Infinite; break;
            // Permanent effects (status.cpp:10815-10833): SC_AETERNA 42, SC_BROKENARMOR 50, SC_BROKENWEAPON 51,
            // SC_WEIGHT50 53, SC_WEIGHT90 54, SC_READYSTORM 138, SC_READYDOWN 139, SC_READYTURN 140,
            // SC_READYCOUNTER 141, SC_DODGE 142, SC_MODECHANGE 177, SC_PUSH_CART, SC_SPRITEMABLE 630,
            // SC_CLAN_INFO 658, SC_DAILYSENDMAILCNT 672, SC_SOULATTACK 769 (status.hpp enum sc_type). The
            // TK_READY* stances have no Duration in skill_db, so without this they ended at once.
            case Sc.Aeterna or 50 or 51 or Sc.Weight50 or Sc.Weight90 or 138 or 139 or 140 or 141 or 142 or 177 or Sc.PushCart
                or 630 or 658 or 672 or 769:
                tick = Infinite;
                break;
            case Sc.Stone or Sc.Poison or Sc.DPoison or Sc.Bleeding or Sc.Burning:
                if (type == Sc.DPoison) LoseToDeadlyPoison(map, bl);
                tickTime = Interval(type);
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
                break;
            case Sc.Hiding:
                val2 = (int)(tick / 1000);
                tickTime = 1000;
                val3 = 0;
                val4 = val1 + 3;
                break;
            case Sc.Sight or Sc.Ruwach:
                val2 = (int)(tick / 20);
                tickTime = 20;
                break;
            case Sc.SightBlaster: // status.cpp:11285-11291: val2 brings the skill id
                val3 = data.Skills.Get(val2)?.GetSplash(val1) ?? 0;
                val2 = (int)(tick / 20);
                tickTime = 20;
                break;
            case Sc.Blessing:
                val2 = bl is Player || (!IsUndead(status.Race, status.DefEle, data.Battle) && status.Race != RcDemon) ? val1 : 0;
                break;
            case Sc.TrickDead: tick = Infinite; break;
            case >= StatusChangeCalc.AspdPotion0 and <= StatusChangeCalc.AspdPotion0 + 3: // status.cpp:11131-11136
                val2 = 50 * (2 + type - StatusChangeCalc.AspdPotion0);
                break;
            case ScIncHealRate: // status.cpp:11794-11797
                if (val1 < 1) val1 = 1;
                break;
            case Sc.NoChat: Manner.Started(map, bl, ref val1, ref tick, ref tickTime); break; // status.cpp:11138-11147
            case Sc.BossMapInfo: // status.cpp:11234-11250: no boss_monster on the map fails the status
                if (!BossMapInfo.Started(map, bl, ref val1, ref val4, tick, ref tickTime)) return false;
                break;
            case Sc.Jailed: // status.cpp:11704-11720; the 60 s step runs into status_change_timer (Jail.Tick)
                Jail.Started(map, bl, ref val2, ref val3, ref val4);
                tickTime = (int)Math.Min(tick, int.MaxValue);
                break;
            case Sc.Concentrate:
                val2 = 2 + val1;
                if (bl is Player pc) { val3 = pc.Status.Bonus.ParamBonus[1]; val4 = pc.Status.Bonus.ParamBonus[4]; }
                else val3 = val4 = 0;
                break;
            case Sc.Angelus: val2 = 5 * val1; break;
            case Sc.Kyrie: // status.cpp:10914-10922
                val2 = (int)Math.Min((long)Combat.StatusOf(bl).MaxHp * (val1 * 2 + 10) / 100, int.MaxValue); // HP to absorb
                if (val4 != 0) { val2 += val4 * 2; val3 = 6 + val1; } // Praefatio: party size in val4
                else val3 = val1 / 2 + 5; // hits
                break;
            case Sc.Impositio: // status.cpp:11623-11625
                val2 = 5 * val1; // WATK/MATK increase
                break;
            case Sc.Suffragium: // status.cpp:11787-11792 (RENEWAL)
                val2 = 5 + val1 * 5; // cast time decrease
                break;
            case Sc.Quagmire: // status.cpp:11643-11645
                val2 = (bl is Player ? 5 : 10) * val1; // AGI / DEX decrease
                break;
            case Sc.OneHand or Sc.TwoHandQuicken: // status.cpp:11050-11055
                val2 = 300;
                if (val1 > 10) val2 += 20 * (val1 - 10); // for boss casted skills
                break;
            case Skills.MercenarySkills.ScMercQuicken: // status.cpp:11056-11058
                val2 = 300;
                break;
            case >= Skills.MercenarySkills.ScMercFleeUp and <= Skills.MercenarySkills.ScMercHitUp: // status.cpp:11809-11816
                val2 = Skills.MercenarySkills.KillBonusVal2(type, val1);
                break;
            case Sc.MaximizePower or Sc.Cloaking: // status.cpp:10882-10892, 11266-11276
                if (bl is Player or Companion)
                {
                    tickTime = val2 = (int)(tick > 0 ? tick : 10000); // SP consumption interval
                    tick = Infinite; // the duration sent to the client is infinite
                }
                else
                {
                    if (type == Sc.Cloaking) val1 = 10; // no walk penalties
                    tick = 10000; // the duration is fixed to 10 seconds
                }
                // Cloaking: 1 a wall is near, 2 normal attacks do not end it, 4 skills do not end it (status.cpp:11277-11283)
                if (type == Sc.Cloaking) val4 |= data.Battle.Get(bl is Player ? "player_cloak_check_type" : "monster_cloak_check_type", bl is Player ? 1 : 4) & 7;
                break;
            case Sc.PoisonReact: // status.cpp:10906-10910
                val2 = val1 / 2; // number of Envenom autocasts
                val3 = 50; // chance to autocast Envenom on hit / poison chance of the attack after a block
                val4 = 0; // 0: poison block mode; 1: damage boost mode
                break;
            case Sc.EncPoison: val2 = 250 + 50 * val1; break; // poisoning chance in 1/10000 (status.cpp:10934-10936)
            case Sc.MaxOverThrust: val2 = 20 * val1; break;
            case Sc.OverThrust or Sc.Adrenaline2 or Sc.Adrenaline or Sc.WeaponPerfection: // status.cpp:11588-11608
                if (type == Sc.OverThrust)
                    val3 = val2 != 0 ? 5 * val1 : val1 > 4 ? 15 : val1 > 2 ? 10 : 5; // RENEWAL power increase; val2: cast on self
                else if (type is Sc.Adrenaline2 or Sc.Adrenaline)
                    val3 = val2 != 0 ? 300 : 200; // ASPD increase
                if (src is Player ssd && Skills.SkillTree.Check(ssd, Skills.SkillIds.BS_HILTBINDING) > 0)
                    tick += tick / 10; // Hilt Binding: the duration is 10% longer
                break;
            case Sc.AutoGuard when (flag & ScStart.NoAvoid) == 0: // status.cpp:11293-11300 (Devotion sharing: Skills/Devotion.Share)
                val2 = 0;
                for (var i = 0; i < val1; i++)
                {
                    var t = 5 - i / 2;
                    val2 += t < 0 ? 1 : t;
                }
                break;
            case Sc.Defender when (flag & ScStart.NoAvoid) == 0: // status.cpp:11315-11320
                val2 = 5 + 15 * val1; // damage reduction
                val3 = 0;
                val4 = 250 - 50 * val1; // ASPD adjustment
                break;
            case Sc.ReflectShield: val2 = 10 + val1 * 3; break; // % damage reflected (status.cpp:10952-10954)
            case Sc.Providence: val2 = val1 * 5; break; // race / element resist (status.cpp:10949-10950)
            case Sc.Splasher: // val2 skill, val3 caster, val4 the countdown (status.cpp:14528-14541)
                tickTime = (int)tick;
                break;
            case Sc.Provoke:
                if (src is not null && src is not Player && val1 == 10) { val2 = 0; val3 = 100; }
                else { val2 = 2 + 3 * val1; val3 = 5 + 5 * val1; }
                break;
            default:
                Skills.SkillStatusHooks.Start(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime); // second-job statuses
                break;
        }

        ScDisplay.Started(data, bl, scdb, val1, val2, val3); // status_display_add (status.cpp:13090-13107)

        var e = new StatusChangeEntry { Type = type, Val1 = val1, Val2 = val2, Val3 = val3, Val4 = val4 };
        var now = map.Now;
        e.Total = tick == Infinite ? -1 : (int)Math.Min(tick, int.MaxValue);
        e.EndTick = tick == Infinite ? Infinite : now + tick;
        sc.Set(e);
        if (type is Sc.Endure or Sc.ReflectShield or Sc.AutoGuard or Sc.Defender) // passed on to the devoted (Skills/Devotion.cs)
            Skills.Devotion.Share(map, src, bl, type, val1, val2, val3, val4, tick, flag);

        // States and opt (status.cpp:12400-12700)
        if (scdb.States.Contains("NoMove")) sc.CantMove++;
        if (scdb.States.Contains("NoCast") || NoCastCond(e)) sc.CantCast++;
        if (scdb.States.Contains("NoAttack")) sc.CantAttack++;
        if (scdb.States.Contains("NoPickItem")) sc.CantPickup++;
        if (scdb.States.Contains("NoDropItem")) sc.CantDrop++;
        var optChanged = false;
        if (scdb.Opt1 != 0) { sc.Opt1 = scdb.Opt1; optChanged = true; }
        if (scdb.Opt2 != 0) { sc.Opt2 |= scdb.Opt2; optChanged = true; }
        if (scdb.Opt3 != 0) sc.Opt3 |= scdb.Opt3;
        sc.Opt3 |= Skills.ClownSkills.ExtraOpt3(e); // SC_DANCING of CG_MOONLIT: OPT3_MOONLIT (status.cpp:13158-13162)
        if (scdb.Options != 0) { SetOption(bl, Option(bl) | scdb.Options); optChanged = true; }
        _ = optChanged;
        // status.cpp:13165: the option packet goes out only for SendOption / OnTouch / UnitMove / NonPlayer / SendLook
        if (SendsOption(scdb)) ChangeOption(map, bl);

        // status.cpp:13183: a loaded status shown on the character (DisplayPc) gets no icon here, and a DisplayNpc one never
        // does (the condition reads (LOADED && DisplayPc) || DisplayNpc); clif_spawn shows those through sc_display
        if ((flag & ScStart.NoIcon) == 0 && !((flag & ScStart.Loaded) != 0 && scdb.Flags.Contains("DisplayPc") || scdb.Flags.Contains("DisplayNpc")))
            Icon(map, bl, scdb.Icon, true, tick == Infinite ? -1 : tick, // status.cpp:13191: the values only with SendVal1..3
                scdb.Flags.Contains("SendVal1") ? val1 : 1, scdb.Flags.Contains("SendVal2") ? val2 : 0, scdb.Flags.Contains("SendVal3") ? val3 : 0);

        // Stopping actions (status.cpp:12750-12800): NoMove statuses stop walking, Hiding/TrickDead drop targets.
        if (scdb.States.Contains("NoMove") && bl.IsWalking) Combat.StopWalking(map, bl, StopFlag.FixPos);
        if (type is Sc.Hiding or Sc.TrickDead or Sc.Stone or Sc.Freeze or Sc.Stun)
        {
            Combat.StopAttack(map, bl);
            if (type is Sc.Hiding or Sc.TrickDead) DropTargeters(map, bl);
        }
        // SC_WEIGHT90 has StopAttacking (db/re/status.yml, status.cpp:13113-13115); a player that is not on a map yet has
        // no attack to stop
        if (type == Sc.Weight90 && bl is Player { OnMap: true }) Combat.StopAttack(map, bl);

        // SC_WEIGHT50 / SC_WEIGHT90 have no CalcFlags, so status_calc_bl_ does not run for them (status.cpp:13218); they
        // also start from inside a calculation (StatusNotify.Recalc, the max weight)
        if (!WeightStatus.IsWeightStatus(type)) Recalc(map, bl, CalcsRegen(scdb));
        Skills.SkillStatusHooks.AfterStart(map, bl, e); // status.cpp:13247-13253 (SC_BERSERK)
        if (type == Sc.BossMapInfo) BossMapInfo.Announce(map, bl, e); // status.cpp:13263-13286
        if (type == StatusCalcPort.ScItemScript && bl is Player) Icon(map, bl, val2, true, tick, 0, 0, 0); // Shows Buff Icons (status.cpp:13331-13334)
        Skills.MercenarySkills.KillBonusStarted(map, bl, type); // status.cpp:13288-13293

        if (tickTime > 0) Arm(map, bl, e, now + tickTime, TimerInterval);
        else if (tick != Infinite) Arm(map, bl, e, now + tick, TimerEnd);
        if (bl is Mob bmd) map.BossMarksRefresh(bmd); // ro_server's map-wide boss marks: hidden or shown again at once
        return true;
    }

    /// <summary>Deadly Poison takes 10 % (a player) or 15 % of the HP at once as long as it doesn't bring life below 25 %.</summary>
    // Ported from rathena src/map/status.cpp:11151-11159 (commit 1c33058), GPL-3.0
    private static void LoseToDeadlyPoison(MapInstance map, Unit bl)
    {
        var (hp, max) = (Combat.Hp(bl), Combat.MaxHp(bl));
        if (hp <= max / 4) return;
        var diff = (long)max * (bl is Player ? 10 : 15) / 100;
        if (hp - diff < max / 4) diff = hp - max / 4;
        Combat.StatusDamage(map, null, bl, diff, 0); // status_zap
    }

    internal const int ScIncHealRate = 267; // SC_INCHEALRATE (status.hpp)

    /// <summary>SC_STRFOOD (203) .. SC_LUKFOOD to SC_FOOD_STR_CASH (303) .. and back; in the cash ones DEX comes before INT.</summary>
    private static int CashFood(int type) => type switch
    {
        206 => 307, 207 => 306, // SC_INTFOOD, SC_DEXFOOD
        307 => 206, 306 => 207,
        < 300 => type + 100,
        _ => type - 100,
    };

    /// <summary>The kinds of status timers: status_change_timer's interval step, the end of the duration, the end after Refresh.</summary>
    internal const int TimerNone = 0, TimerInterval = 1, TimerEnd = 2, TimerRefreshEnd = 3;

    /// <summary>add_timer(due, status_change_timer, bl->id, type) on this map's actor for the kind of timer.</summary>
    internal static void Arm(MapInstance map, Unit bl, StatusChangeEntry e, long due, int kind)
    {
        e.TimerKind = kind;
        e.Timer = kind switch
        {
            TimerInterval => map.Actor.AddTimer(due, t => OnOwnMap(map, bl, e, m => Timer(m, bl, e, t))),
            TimerEnd => map.Actor.AddTimer(due, _ => OnOwnMap(map, bl, e, m => TimedEnd(m, bl, e))),
            TimerRefreshEnd => map.Actor.AddTimer(due, _ => OnOwnMap(map, bl, e, m =>
            {
                if (bl.Sc.Get(e.Type) == e) End(m, bl, e.Type);
            })),
            _ => null,
        };
    }

    /// <summary>
    /// Runs a status timer of <paramref name="bl"/> on the map the unit is on now. A player's timers stay on the actor of
    /// the map they were started on; after a warp (or a status started on the map being left, such as the deserter
    /// status of Battle/Battlegrounds.MapChanged) the job goes on to the player's current map, so the status ends there:
    /// its icon goes to the player and their new area, and the player is only touched by the actor that owns them (code
    /// review round 5, R5-1). rathena has one timer list for the whole map server. Monsters move their timers when they
    /// warp (Units/MobWarp.cs); a player off every map (logged out) keeps the old map. A homunculus, mercenary or
    /// elemental leaves the map with its master and comes back on the master's next map (unit_remove_map_pc,
    /// clif_parse_LoadEndAck): its timers follow it there the same way, to its own map or, while it is off every map
    /// between the two, to its master's (code review round 5, the open question after R5-8).
    /// </summary>
    private static void OnOwnMap(MapInstance map, Unit bl, StatusChangeEntry e, Action<MapInstance> run)
    {
        var current = bl switch
        {
            Player p => p.Map ?? p.PendingMap,
            Companion c => c.Map ?? c.Owner.Map ?? c.Owner.PendingMap,
            _ => null,
        };
        if (current is { } now && now != map)
        {
            var timer = e.Timer; // a Refresh or a new start meanwhile replaces it: this run is then dropped
            now.Actor.Post(() =>
            {
                if (e.Timer == timer && bl.Sc.Get(e.Type) == e) OnOwnMap(now, bl, e, run);
            });
            return;
        }
        run(map);
    }

    /// <summary>The duration ran out (status_change_timer's default case: status_change_end with the timer).</summary>
    private static void TimedEnd(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        var type = e.Type;
        if (bl.Sc.Get(type) != e) return;
        End(map, bl, type, timed: true);
        if (type == Sc.Autotrade && bl is Player atp) Items.Autotrade.TimedOut(atp); // status.cpp:13780-13788
        Skills.ThirdJobHooks.TimedOut(map, bl, e, map.Now); // status_change_end with a timer (tid != INVALID_TIMER)
        Skills.HomunBasicSkills.TimedOut(bl, e); // SC_CHANGE (status.cpp:13773-13778)
        // status.cpp:14116: Stone Curse turns into Stone when the wait runs out naturally
        if (type == Sc.StoneWait) Start(map, bl, bl, Sc.Stone, 10000, e.Val1, e.Val2, 0, 0, e.Val3, ScStart.NoAvoid);
    }

    /// <summary>delete_timer + add_timer on a running status: it now ends duration ms from now.</summary>
    public static void Refresh(MapInstance map, Unit bl, StatusChangeEntry e, long duration)
    {
        e.Timer?.Cancel();
        var type = e.Type;
        var now = map.Now;
        e.Total = (int)Math.Min(duration, int.MaxValue);
        e.EndTick = now + duration;
        Arm(map, bl, e, now + duration, TimerRefreshEnd);
    }

    /// <summary>sc_start2(src, bl, SC_STONEWAIT, rate, val1, val2, duration, delay): the delay is the wait, duration - delay the petrification.</summary>
    // Ported from rathena src/map/status.cpp:10250-10255 (commit 1c33058), GPL-3.0
    public static bool StartStoneWait(MapInstance map, Unit src, Unit bl, int rate, int val1, int val2, long duration, int delay) =>
        Start(map, src, bl, Sc.StoneWait, 100 * rate, val1, val2, (int)Math.Max(1, duration - delay), 0, delay);

    /// <summary>status_change_start with val1 only (rate on the 1-10000 scale).</summary>
    public static bool Start(MapInstance map, Unit? src, Unit bl, int type, int rate, int val1, long duration, ScStart flag = ScStart.None) =>
        Start(map, src, bl, type, rate, val1, 0, 0, 0, duration, flag);

    /// <summary>sc_start: rate in percent (1-100), val1 only.</summary>
    public static bool ScStart1(MapInstance map, Unit? src, Unit bl, int type, int rate, int val1, long duration) =>
        Start(map, src, bl, type, 100 * rate, val1, 0, 0, 0, duration);

    /// <summary>sc_start2: rate in percent.</summary>
    public static bool ScStart2(MapInstance map, Unit? src, Unit bl, int type, int rate, int val1, int val2, long duration) =>
        Start(map, src, bl, type, 100 * rate, val1, val2, 0, 0, duration);

    /// <summary>sc_start4: rate in percent.</summary>
    public static bool ScStart4(MapInstance map, Unit? src, Unit bl, int type, int rate, int val1, int val2, int val3, int val4, long duration) =>
        Start(map, src, bl, type, 100 * rate, val1, val2, val3, val4, duration);

    // Ported from rathena src/map/status.cpp:9570-9590 (commit 1c33058), GPL-3.0
    private static int Interval(int type) => type switch
    {
        Sc.Poison or Sc.DPoison => 1000,
        Sc.BossMapInfo => 1000, // status.cpp:9580-9581
        Sc.Burning => 3000,
        Sc.Stone => 5000,
        Sc.Bleeding => 10000,
        _ => 0,
    };

    /// <summary>Monsters stop chasing a unit that hides (status.cpp:12780, map_foreachinmap(status_change_timer_sub)).</summary>
    private static void DropTargeters(MapInstance map, Unit bl)
    {
        foreach (var u in map.Units.ToList())
            if (u is Mob m && (m.TargetId == bl.Id || m.Target == bl.Id))
            {
                Combat.Unattackable(map, m);
                Combat.StopAttack(map, m);
            }
    }

    /// <summary>status_change_end. silent: no icon removal (used when a status is replaced).</summary>
    // Ported from rathena src/map/status.cpp:13430-13760 (commit 1c33058), GPL-3.0
    /// <param name="refresh">The status is started again at once (status_change_start on an active one): rathena
    /// overwrites the entry and never runs status_change_end, so its end cases are skipped (an active SC_HOMUN_TIME
    /// started again by @makehomun vaporized the new homunculus).</param>
    /// <param name="timed">Ended by its own timer (status_change_end with tid != INVALID_TIMER).</param>
    public static bool End(MapInstance map, Unit bl, int type, bool silent = false, bool refresh = false, bool timed = false)
    {
        var sc = bl.Sc;
        if (sc.Get(type) is not { } e) return false;
        e.Timer?.Cancel();
        e.Timer = null;
        sc.Remove(type);
        if (!refresh && type == Sc.NoChat) Manner.Ended(map, bl, timed); // status.cpp:13658-13664
        if (!refresh && type == Sc.Jailed) Jail.Ended(map, bl, e); // status.cpp:13769-13772
        if (!refresh && type == StatusCalcPort.ScItemScript && bl is Player) Icon(map, bl, e.Val2, false, 0, 0, 0, 0); // Removes Buff Icons (13935-13938)
        if (!refresh) Skills.SkillStatusHooks.Ended(map, bl, e); // the per-status end cases of status_change_end (status.cpp:13470-13760)
        var scdb = map.Data?.StatusChanges.Get(type);
        // status_display_remove (status.cpp:13511-13512); a status started again keeps its place (status_display_add)
        if (!refresh && scdb is not null && ScDisplay.Shown(scdb)) ScDisplay.Remove(bl, type);
        if (scdb is not null)
        {
            if (scdb.States.Contains("NoMove")) sc.CantMove = Math.Max(0, sc.CantMove - 1);
            if (scdb.States.Contains("NoCast") || NoCastCond(e)) sc.CantCast = Math.Max(0, sc.CantCast - 1);
            if (scdb.States.Contains("NoAttack")) sc.CantAttack = Math.Max(0, sc.CantAttack - 1);
            if (scdb.States.Contains("NoPickItem")) sc.CantPickup = Math.Max(0, sc.CantPickup - 1);
            if (scdb.States.Contains("NoDropItem")) sc.CantDrop = Math.Max(0, sc.CantDrop - 1);
            var optChanged = false;
            if (scdb.Opt1 != 0 && sc.Opt1 == scdb.Opt1) { sc.Opt1 = 0; optChanged = true; }
            if (scdb.Opt2 != 0) { sc.Opt2 &= ~scdb.Opt2; optChanged = true; }
            if (scdb.Opt3 != 0) sc.Opt3 &= ~scdb.Opt3;
            sc.Opt3 &= ~Skills.ClownSkills.ExtraOpt3(e); // status.cpp:14044-14048
            if (scdb.Options != 0) { SetOption(bl, Option(bl) & ~scdb.Options); optChanged = true; }
            _ = optChanged;
            // status.cpp:14083-14088: the icon goes off first, then the option (NonPlayer: clif_changeoption2)
            if (!silent) Icon(map, bl, scdb.Icon, false, 0, 0, 0, 0);
            if (scdb.Flags.Contains("NonPlayer")) ChangeOption2(map, bl);
            else if (SendsOption(scdb)) ChangeOption(map, bl);
        }
        if (!WeightStatus.IsWeightStatus(type)) Recalc(map, bl, CalcsRegen(scdb)); // no CalcFlags (status.cpp:14099)
        if (bl is Mob bmd) map.BossMarksRefresh(bmd); // ro_server's map-wide boss marks: shown again at once
        return true;
    }

    /// <summary>
    /// The status part of status_damage for an active (not passive) hit: RemoveOnDamaged statuses end, Endure counts the
    /// hits of non-players, and a cancelable cast is interrupted (unit_skillcastcancel(target, 2)).
    /// </summary>
    // Ported from rathena src/map/status.cpp:1559-1612 (commit 1c33058), GPL-3.0
    // Left out: Wink Charm / Voice of Siren / Deep Sleep special cases, GvG / battleground maps for Endure, SC_DANCING,
    // SC_CLOAKINGEXCEED, SC_KAGEMUSYA.
    public static void OnDamaged(MapInstance map, Unit? src, Unit target)
    {
        var sc = target.Sc;
        foreach (var e in sc.All.ToList())
            if (map.Data?.StatusChanges.Get(e.Type) is { } scdb && scdb.Flags.Contains("RemoveOnDamaged"))
            {
                // status.cpp:1574-1578: still counted by the Fail lists of the same attack (e.g. a Stone that just broke)
                if (sc.Opt1 > 0 && map.Now >= sc.LastEffectUntil) { sc.LastEffect = e.Type; sc.LastEffectUntil = map.Now + 10; }
                End(map, target, e.Type);
            }
        if (sc.Get(Sc.Endure) is { } endure && endure.Val4 == 0 && src is not null and not Player && --endure.Val2 <= 0)
            End(map, target, Sc.Endure);
        if (target is Player damaged) BonusScripts.Clear(map, damaged, map.Data, BonusScripts.BsfRemOnDamaged); // status.cpp:1610-1611
        Skills.UnitSkill.CastCancel(map, target, onlyIfCancelable: true);
    }

    /// <summary>The status and skill part of a normal death in status_damage: units (clear_skills_on_death), statuses, the cast.</summary>
    // Ported from rathena src/map/status.cpp:1705-1768 (commit 1c33058), GPL-3.0
    public static void OnDead(MapInstance map, Unit target)
    {
        var clear = map.Data?.Battle.Get("clear_skills_on_death", 0) ?? 0;
        var bits = target switch { Player => (int)BlType.Pc, Mob => (int)BlType.Mob, Companion c => (int)c.BlType, _ => 0 };
        if ((clear & bits) != 0) Skills.SkillUnits.ClearOwner(map, target.Id);
        ClearOnDeath(map, target);
        if (target is Player deadPc) Skills.SpiritBalls.Del(map, deadPc, deadPc.SkillState.SpiritBall); // pc_dead (pc.cpp:9904)
        if (target is Player deadCh) Skills.SpiritCharms.ClearOnDeath(map, deadCh); // pc_dead (pc.cpp:9912-9913)
        if (target is Player deadDk) Skills.DragonKnightSkills.OnDead(map, deadDk); // servant signs and servants (pc.cpp:9824-9831, 9907)
        if (target is Player deadAbc) Skills.AbyssChaserSkills.OnDead(map, deadAbc); // abyss spheres (pc.cpp:9909-9910)
        Skills.UnitSkill.CastCancel(map, target);
        Skills.SkillTimers.Clear(target, death: true); // status.cpp:1771 skill_cleartimerskill (unit_remove_map does it for flag&2)
    }

    /// <summary>
    /// status_change_clear(bl, 0) on death: ends everything except the NoRemoveOnDead statuses. NoClearance does not
    /// count here (only type 3 checks NoClearBuff), so SC_WARM ends on death; SC_ELEMENTALCHANGE stays only while
    /// Holy or Dark (status.cpp:13389-13398).
    /// </summary>
    // Ported from rathena src/map/status.cpp:13366-13428 (commit 1c33058), GPL-3.0
    public static void ClearOnDeath(MapInstance map, Unit bl)
    {
        if (bl.Sc.Empty) return; // status.cpp:13382-13383: no status, no option packet
        foreach (var e in bl.Sc.All.ToList())
        {
            var scdb = map.Data?.StatusChanges.Get(e.Type);
            if (scdb is not null && scdb.Flags.Contains("NoRemoveOnDead") &&
                !(e.Type == Skills.NpcSc.ElementalChange && e.Val2 != EleHoly && e.Val2 != EleDark)) continue;
            End(map, bl, e.Type);
        }
        // status.cpp:13411-13416: the opts go to 0 and the area hears the option (clif_changeoption) for type 0
        bl.Sc.Opt1 = bl.Sc.Opt2 = bl.Sc.Opt3 = 0;
        ChangeOption(map, bl);
    }

    /// <summary>
    /// map_quit's status part, before unit_remove_map_pc: statuses flagged NoSave, NoSaveInfinite while infinite, and the
    /// debuff_on_logout ones end while the player is still on the map (the same filter ScData.Capture applies to the rows).
    /// </summary>
    // Ported from rathena src/map/map.cpp:2269-2292 (commit 1c33058), GPL-3.0
    public static void EndOnQuit(MapInstance map, Unit bl)
    {
        if (bl.Sc.Empty) return;
        var debuffOnLogout = map.Data?.Battle.Get("debuff_on_logout", 0) ?? 0;
        foreach (var e in bl.Sc.All.ToList())
        {
            if (map.Data?.StatusChanges.Get(e.Type) is not { } scdb) continue;
            var debuff = scdb.Flags.Contains("Debuff");
            if (scdb.Flags.Contains("NoSaveInfinite") && (e.Val4 > 0 || e.Timer is null) || scdb.Flags.Contains("NoSave")
                || (debuffOnLogout & 1) != 0 && debuff || (debuffOnLogout & 2) != 0 && !debuff)
                End(map, bl, e.Type);
        }
    }

    /// <summary>
    /// status_change_clear(bl, 1) from unit_free_pc, after the logout save: every status left ends, so the area around the
    /// cell the player left hears each icon go off (clif_status_change sends AREA from the unit's position); the opts go to
    /// 0 without a ZC_STATE_CHANGE (type 1). Live batch 23: rathena's party member saw EFST_LAUDARAMUS end on the Arch
    /// Bishop's logout, right after the vanish.
    /// </summary>
    // Ported from rathena src/map/status.cpp:13366-13428 and unit.cpp:4039 (commit 1c33058), GPL-3.0
    public static void ClearOnQuit(MapInstance map, Unit bl)
    {
        if (bl.Sc.Empty) return;
        foreach (var e in bl.Sc.All.ToList()) End(map, bl, e.Type);
        bl.Sc.Opt1 = bl.Sc.Opt2 = bl.Sc.Opt3 = 0;
    }

    // Ported from rathena src/map/status.cpp:14131-14290 (commit 1c33058), GPL-3.0
    private static void Timer(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (bl.Sc.Get(e.Type) != e) return;
        e.Timer = null;
        int Next(int ms) { Arm(map, bl, e, now + ms, TimerInterval); return 0; }
        var status = Combat.StatusOf(bl);
        switch (e.Type)
        {
            case Sc.Hiding:
                if (--e.Val2 > 0)
                {
                    if (e.Val2 % e.Val4 == 0 && !Charge(map, bl, 0, 1)) break;
                    Next(1000);
                    return;
                }
                break;
            case Sc.Sight or Sc.Ruwach:
                Reveal(map, bl, e, now);
                Skills.SkillUnits.RevealTraps(map, map.Data?.Skills.Get(e.Type == Sc.Sight ? Skills.SkillIds.MG_SIGHT : Skills.SkillIds.AL_RUWACH)?.GetSplash(1) ?? 3,
                    bl.X, bl.Y); // skill_reveal_trap_inarea with val3 = the splash (status.cpp:14212)
                if (--e.Val2 > 0) { e.Val4 += 20; Next(20); return; }
                break;
            case Sc.MaximizePower or Sc.Cloaking: // status.cpp:14171-14176
                if (!Charge(map, bl, 0, 1)) break; // not enough SP to continue
                Next(e.Val2);
                return;
            case Sc.BossMapInfo: // status.cpp:14384-14406, then the interval countdown below
                BossMapInfo.Tick(map, bl, e);
                goto default;
            case Sc.Jailed: // status.cpp:14564-14569: one minute less every 60 seconds
                if (Jail.Tick(e)) { Next(60000); return; }
                break;
            case Sc.NoChat: // status.cpp:14516-14526: every 60 seconds the manner goes up by 1 until it is back to 0
                if (Manner.Tick(map, bl)) { Next(60000); return; }
                End(map, bl, e.Type, timed: true);
                return;
            case Sc.Splasher:
                if ((e.Val4 -= 500) > 0) { Next(500); return; }
                // status_change_end with a timer: the poison bursts (status.cpp:13666-13673)
                End(map, bl, e.Type);
                if (map.Find(e.Val3) is { } splashSrc && !bl.IsDead)
                    Skills.UnitSkill.CastEndDamageId(map, splashSrc, bl, e.Val2, e.Val1, now, Skills.SkillFlag.Level);
                return;
            case Sc.SightBlaster: // status.cpp:14204-14217 and status_change_timer_sub 15278-15292 (no skill unit targets)
                foreach (var u in map.UnitsInRange(bl.X, bl.Y, e.Val3))
                {
                    if (u == bl || u.IsDead || Math.Max(Math.Abs(u.X - bl.X), Math.Abs(u.Y - bl.Y)) > e.Val3) continue;
                    if (!Skills.SkillAttack.CheckTarget(bl, u, Skills.SkillFlag.BctEnemy)) continue;
                    if (Skills.SkillAttack.Attack(map, Skills.BattleFlagType.Magic, bl, bl, u, Skills.SkillIds.WZ_SIGHTBLASTER, e.Val1, now, 0) != 0)
                        e.Val2 = 0; // this signals it to end
                }
                if (--e.Val2 > 0) { e.Val4 += 20; Next(20); return; }
                break;
            case Sc.Stone:
                if (e.Val4 >= 0 && Combat.Hp(bl) > Combat.MaxHp(bl) / 4)
                    Combat.StatusDamage(map, null, bl, Math.Max(1, Combat.MaxHp(bl) / 100), 0); // status_percent_damage(-1%)
                goto default;
            case Sc.Burning: // status.cpp:14265-14272: 1000 + 3% MaxHP from oneself every interval (live batch 47, op)
                if (e.Val4 >= 0)
                {
                    var damage = 1000 + 3L * Combat.MaxHp(bl) / 100;
                    Combat.ClifDamage(map, bl, bl, now, 0, 1, damage, 1, DamageType.Normal, 0, false);
                    Combat.StatusDamage(map, bl, bl, damage, 1); // status_fix_damage(bl, bl, damage, 1, 0)
                    if (bl.Sc.Get(e.Type) != e) return; // died
                }
                goto default;
            case Sc.Poison or Sc.DPoison:
                if (e.Val4 >= 0 && !bl.Sc.Has(Sc.SlowPoison)) // status.cpp:14244
                {
                    var max = Combat.MaxHp(bl);
                    var damage = bl is Player
                        ? (e.Type == Sc.DPoison ? 2 + max / 50 : 2 + max * 3 / 200)
                        : (e.Type == Sc.DPoison ? 2 + max / 100 : 2 + max / 200);
                    if (Combat.Hp(bl) > Math.Max(max / 4, damage)) Combat.StatusDamage(map, null, bl, damage, 0); // status_zap
                }
                goto default;
            default:
                if (Skills.SkillStatusHooks.Tick(map, bl, e, now) is { } hooked) // second-job interval statuses
                {
                    if (hooked > 0) { Next(hooked); return; }
                    if (bl.Sc.Get(e.Type) != e) return; // the hook ended it
                    break;
                }
                // status.cpp:15218-15223: with an interval and at least 100 ms left, wait for the next one
                var interval = Interval(e.Type);
                if (interval > 0 && e.Val4 >= 100)
                {
                    Next(Math.Min(e.Val4, interval));
                    e.Val4 -= interval;
                    return;
                }
                break;
        }
        End(map, bl, e.Type);
    }

    /// <summary>status_change_timer_sub for SC_SIGHT / SC_RUWACH: reveal hidden units around (Ruwach also hits them).</summary>
    // Ported from rathena src/map/status.cpp:13980-14060 (commit 1c33058), GPL-3.0
    private static void Reveal(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        var skillId = e.Type == Sc.Sight ? Skills.SkillIds.MG_SIGHT : Skills.SkillIds.AL_RUWACH;
        var range = map.Data?.Skills.Get(skillId)?.GetSplash(1) ?? 3;
        foreach (var u in map.UnitsInRange(bl.X, bl.Y, range))
        {
            if (u == bl || !Combat.CheckDistance(bl, u, range) || !IsHiding(u)) continue;
            if (e.Type == Sc.Ruwach && !Combat.IsEnemy(bl, u)) continue;
            End(map, u, Sc.Hiding);
            End(map, u, Sc.Cloaking);
            if (e.Type == Sc.Ruwach) Skills.SkillAttack.Attack(map, Skills.BattleFlagType.Magic, bl, bl, u, Skills.SkillIds.AL_RUWACH, e.Val1, now, 0);
        }
    }

    /// <summary>status_charge: take HP/SP; false when there is not enough.</summary>
    public static bool Charge(MapInstance map, Unit bl, int hp, int sp)
    {
        if (bl is Homunculus hd) // BL_CONSUME includes BL_HOM (status.cpp:1467-1472, status_damage flag 2)
        {
            if (hd.Hp <= hp || hd.Sp < sp) return false;
            if (hp > 0) hd.Hp -= hp;
            if (sp > 0) hd.Sp -= sp;
            if (hp > 0 || sp > 0) HomunculusPort.Heal(hd, hp > 0, sp > 0);
            return true;
        }
        if (bl is not Player p) return true;
        if (p.Character.Hp <= hp || p.Character.Sp < sp) return false;
        if (hp > 0) { p.Character.Hp -= hp; EnterSequence.Par(p, Sp.Hp, p.Character.Hp); }
        if (sp > 0) { p.Character.Sp -= sp; EnterSequence.Par(p, Sp.Sp_, p.Character.Sp); }
        return true;
    }

    /// <summary>clif_status_change: ZC_MSG_STATE_CHANGE3 with display_status_timers (yes in client.conf).</summary>
    // Ported from rathena src/map/clif.cpp:6471-6560 (commit 1c33058), GPL-3.0
    public static void Icon(MapInstance map, Unit bl, int icon, bool on, long tick, int v1, int v2, int v3)
    {
        if (icon < 0) return; // EFST_BLANK
        if (icon == Efst.PostDelay && tick == 0) return;
        if (bl is not Player && bl is not Mob) return;
        // clif_status_change (clif.cpp:6555-6557): a monster's icon only for BlEffect statuses
        if (bl is not Player && map.Data?.StatusChanges is { } sdb && !sdb.IconShownOnNonPlayers(icon)) return;
        IPacket packet = on
            ? new ZcMsgStateChange3
            {
                Index = (short)icon, Aid = (uint)bl.Id, State = 1, Total = (uint)(tick <= 0 ? 9999 : tick),
                Left = (uint)(tick <= 0 ? 9999 : tick), Val1 = v1, Val2 = v2, Val3 = v3,
            }
            : new ZcMsgStateChange { Index = (short)icon, Aid = (uint)bl.Id, State = 0 };
        // AREA for players, SELF when the player is invisible (pc_isinvisible: a GM's @hide, OPTION_INVISIBLE; hiding and
        // cloaking still go to the area, clif.cpp:6560); AREA_WOS for others.
        if (bl is Player p && Battle.Pvp.IsInvisible(p)) p.Send(packet);
        else if (bl is Player sp)
        {
            // clif_send AREA (clif.cpp:516-524): a player not in the block list yet (bl->prev == nullptr: the login's first
            // status calculation, LoadEnd before map_addblock) gets it SELF, and the players around its cell too. The
            // login part runs off the map queue, so the area send is queued there. The area is the one of sd->m, the map
            // the player is headed to (PendingMap): a player taken off its map by pc_setpos hears the deserter status of
            // bg_team_leave at the entry point, and the players there see it too (code review round 5, R5-5)
            if (!sp.OnMap)
            {
                sp.Send(packet);
                var area = sp.PendingMap ?? map;
                if (!area.Actor.IsCurrent)
                {
                    var (x, y) = (bl.X, bl.Y);
                    area.Actor.Post(() => area.SendArea(x, y, packet));
                    return;
                }
                area.SendArea(bl.X, bl.Y, packet);
                return;
            }
            map.SendArea(bl.X, bl.Y, packet);
        }
        else map.SendArea(bl.X, bl.Y, packet, except: bl);
    }

    private static readonly string[] OptionFlags = ["SendOption", "OnTouch", "UnitMove", "NonPlayer", "SendLook"];

    /// <summary>opt_flag[SCF_SENDOPTION] || [SCF_ONTOUCH] || [SCF_UNITMOVE] || [SCF_NONPLAYER] || [SCF_SENDLOOK].</summary>
    public static bool SendsOption(StatusChangeData scdb) => OptionFlags.Any(scdb.Flags.Contains);

    /// <summary>clif_changeoption: ZC_STATE_CHANGE (opt1, opt2, option) to the area.</summary>
    // Ported from rathena src/map/clif.cpp:4360-4400 (commit 1c33058), GPL-3.0
    public static void ChangeOption(MapInstance map, Unit bl)
    {
        var sc = bl.Sc;
        var p = new ZcStateChange { Aid = (uint)bl.Id, BodyState = (short)sc.Opt1, HealthState = (short)sc.Opt2, EffectState = Option(bl) };
        if (bl is Player { Disguise: not 0 } dp)
        {
            // clif.cpp:4401-4407: AREA_WOS, the player's copy (-id), then the player itself made invisible
            map.SendArea(bl.X, bl.Y, p, bl);
            dp.Send(new ZcStateChange { Aid = Units.Disguise.SelfId(bl), BodyState = p.BodyState, HealthState = p.HealthState, EffectState = p.EffectState });
            dp.Send(new ZcStateChange { Aid = p.Aid, BodyState = p.BodyState, HealthState = p.HealthState, EffectState = OptionInvisible });
        }
        else map.SendArea(bl.X, bl.Y, p);
    }

    // Ported from rathena src/map/clif.cpp:4436-4462 and 1024-1035 (clif_setlevel) (commit 1c33058), GPL-3.0
    /// <summary>
    /// clif_changeoption2: ZC_NPC_SHOWEFST_UPDATE (option, level, opt3) to the area; a disguised player gets AREA_WOS, its
    /// copy, then itself made invisible. client_limit_unit_lv is left at its default (0: the real level).
    /// </summary>
    public static void ChangeOption2(MapInstance map, Unit bl)
    {
        var level = bl is Npc or Pet ? 0 : Combat.Side(bl).Level; // clif_setlevel: NPCs and pets have no level
        var p = new ZcNpcShowefstUpdate { Gid = (uint)bl.Id, EffectState = (uint)Option(bl), Level = level, ShowEfst = (uint)bl.Sc.Opt3 };
        if (bl is Player { Disguise: not 0 } dp)
        {
            map.SendArea(bl.X, bl.Y, p, bl);
            dp.Send(Units.Disguise.Copy(p, c => c.Gid = Units.Disguise.SelfId(bl)));
            dp.Send(Units.Disguise.Copy(p, c => c.EffectState = OptionInvisible));
        }
        else map.SendArea(bl.X, bl.Y, p);
    }

    /// <summary>status_calc_bl after a change: players through status_calc_pc, monsters from their database status.</summary>
    /// <summary>status_calc_state's SCS_NOCASTCOND cases that are ported: SC_OBLIVIONCURSE on the target (val3 1) blocks
    /// casting, the caster's part does not (status.cpp:5683-5687).</summary>
    private static bool NoCastCond(StatusChangeEntry e) => e.Type == Skills.GuillotineCrossSkills.ScOblivionCurse && e.Val3 == 1;

    /// <summary>The status's CalcFlags have SCB_REGEN (Regen or All): status_calc_bl_main runs status_calc_regen_rate.</summary>
    public static bool CalcsRegen(StatusChangeData? scdb) =>
        scdb is not null && (scdb.CalcFlags.Contains("Regen") || scdb.CalcFlags.Contains("All"));

    /// <param name="regen">The flags of the calculation have SCB_REGEN (players: NaturalHeal.CalcRegenRate).</param>
    public static void Recalc(MapInstance map, Unit bl, bool regen = false)
    {
        if (map.Data is not { } data) return;
        switch (bl)
        {
            case Player p:
                StatusNotify.Recalc(p, data, regen: regen);
                break;
            case Mob m:
                StatusChangeCalc.ApplyMob(m, data);
                break;
            case Mercenary mer:
                MercenaryPort.Recalc(mer, data); // status_calc_bl_ for BL_MER
                return; // the speed is set there
            case Homunculus hd:
                HomunculusPort.Recalc(hd, data); // status_calc_bl_ for BL_HOM
                return; // the speed is set there
        }
        bl.Speed = Combat.StatusOf(bl).Speed;
        // RENEWAL: the master's speed change carries to the homunculus (status.cpp:6086-6094)
        if (bl is Player owner && owner.Homun is { IsActive: true } ohd && ohd.Map == map) HomunculusPort.MasterSpeedChanged(ohd, data);
    }
}

/// <summary>efst_type values the server names.</summary>
public static class Efst
{
    public const int PostDelay = 46;
    public const int DecAgi = 13;
    public const int Moon = 123; // EFST_MOON (Sheltering Bliss, status.cpp:11069-11070)
    public const int ClientOnlyEquipArrow = 695; // EFST_CLIENT_ONLY_EQUIP_ARROW (clif_arrowequip, clif.cpp:4205)
}
