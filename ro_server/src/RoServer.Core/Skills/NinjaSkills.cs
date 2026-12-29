// Ninja (NJ_) skills and the spirit charms the Ninja line shares. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/ninja/skill_factory_ninja.cpp:124-165 (NJ_NEN and NJ_UTSUSEMI are plain StatusSkillImpl);
//   ninja/throwshuriken.cpp, throwkunai.cpp, throwhuumashuriken.cpp, throwzeny.cpp, improviseddefense.cpp,
//     vanishingslash.cpp, shadowleap.cpp, shadowslash.cpp, mirrorimage.cpp, crimsonfirepetal.cpp, crimsonfireformation.cpp,
//     ragingfiredragon.cpp, spearofice.cpp, hiddenwater.cpp, icemeteor.cpp, windblade.cpp, lightningstrikeofdestruction.cpp,
//     kamaitachi.cpp, finalstrike.cpp (ratios, casts, moves);
//   src/map/pc.cpp:13187-13313 (pc_spiritcharm_timer, pc_addspiritcharm, pc_delspiritcharm), clif.cpp:19875-19886
//     (clif_spiritcharm: ZC_SPIRITS_ATTRIBUTE to the area);
//   src/map/skill.cpp:8661-8673 (castbegin: Final Strike and Mirror Image need SC_NEN), 8679-8684 (Throw Zeny needs the
//     zeny), 9669 (the zeny of Throw Zeny is paid by the attack, not by the requirement), 5992-5998 (Kaensin and Suiton
//     clear the caster's earlier groups; Kaensin's cell hits), 6533-6537 (UNT_SUITON), 6902-6917 (UNT_KAEN), 7170-7172
//     (UNT_TATAMIGAESHI), 7728 (Suiton ends when leaving the cells);
//   src/map/battle.cpp:6472-6488 and 6676-6681 (NJ_ZENYNAGE), 6509-6530 (NJ_ISSEN, RENEWAL), 1586-1589 (SC_TATAMIGAESHI
//     blocks long range weapon hits), 1622-1640 (SC_UTSUSEMI / SC_BUNSINJYUTSU take weapon hits);
//   src/map/status.cpp:6775-6776 and 6984-6985 (SC_NEN STR / INT), 6852-6853 (SC_SUITON AGI), 8102-8103 (SC_SUITON
//     speed), 11030-11045 (SC_SUITON values), 11722-11728 (SC_UTSUSEMI / SC_BUNSINJYUTSU hit counts).
// The charms are cleared on death (pc_dead, pc.cpp:9912-9913) and when the player leaves the server (unit_free,
// unit.cpp:3985). A warp inside the server keeps them, as in rathena (pc_setpos does not touch them): the timers belong to
// the map's actor here, so the time each charm has left is carried to the new map (OnLeaveMap / OnEnterMap, like the
// spirit spheres) and the new map shows them (SpiritCounters, clif_spawn).
// Left out: Mirror Image's sprite change (SC_BUNSINJYUTSU val4 = class change) and the Utsusemi knockback; Kamaitachi uses the eight-path
// search only (skill_eightpath_algorithm default).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Protocol;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>Status change ids of the Ninja line (enum sc_type at commit 1c33058).</summary>
public static class NinjaSc
{
    public const int Tatamigaeshi = 232, Utsusemi = 233, Bunsinjyutsu = 234, Kaensin = 235, Suiton = 236, Nen = 237;
}

/// <summary>pc_addspiritcharm / pc_delspiritcharm: the elemental charms of Ninja, Kagerou / Oboro and Shinkiro / Shiranui.</summary>
public static class SpiritCharms
{
    /// <summary>Kagerou/Oboro Spirit Charm bonus: ten charms raise the mastery damage against the element they beat by 30 %.</summary>
    // Ported from rathena src/map/battle.cpp:2317-2324 (commit 1c33058), GPL-3.0
    public static int MasteryRate(Player sd, int defElement) => Count(sd) >= Max && defElement == Type(sd) switch
    {
        TypeFire => 2, // earth
        TypeWater => 3, // fire
        TypeLand => 4, // wind
        TypeWind => 1, // water
        _ => -1,
    } ? 30 : 0;

    public const int Max = 10; // MAX_SPIRITCHARM (map.hpp)
    /// <summary>CHARM_TYPE_* (pc.hpp spirit_charm_types): the element of the charms.</summary>
    public const int TypeNone = 0, TypeWater = 1, TypeLand = 2, TypeFire = 3, TypeWind = 4;

    private sealed class State
    {
        public int Type;
        public readonly List<(long Due, TimerHandle Timer)> Charms = new();
        public readonly List<long> Carried = new(); // the time each charm had left when the player left a map
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, State> States = new();

    private static State Of(Player sd)
    {
        var st = States.GetOrCreateValue(sd);
        if (sd.Map is { } m && st.Charms.RemoveAll(c => c.Due <= m.Now) > 0 && st.Charms.Count == 0) st.Type = TypeNone;
        return st;
    }

    /// <summary>sd->spiritcharm.</summary>
    public static int Count(Unit? u) => u is Player p ? Of(p).Charms.Count : 0;

    /// <summary>sd->spiritcharm_type (CHARM_TYPE_NONE when there are none).</summary>
    public static int Type(Unit? u) => u is Player p && Of(p) is { Charms.Count: > 0 } st ? st.Type : TypeNone;

    /// <summary>pc_addspiritcharm: another type replaces the charms; at max the oldest goes.</summary>
    // Ported from rathena src/map/pc.cpp:13236-13268 (commit 1c33058), GPL-3.0
    public static void Add(MapInstance map, Player sd, int interval, int max, int type)
    {
        var st = Of(sd);
        if (st.Type != TypeNone && type != st.Type) Del(map, sd, st.Charms.Count, st.Type);
        if (max > Max) max = Max;
        if (st.Charms.Count > 0 && st.Charms.Count >= max)
        {
            st.Charms[0].Timer.Cancel();
            st.Charms.RemoveAt(0);
        }
        var due = map.Now + interval;
        TimerHandle? handle = null;
        handle = map.Actor.AddTimer(due, _ => Expire(map, sd, handle!));
        var i = st.Charms.FindIndex(c => due < c.Due); // the soonest first
        if (i < 0) st.Charms.Add((due, handle));
        else st.Charms.Insert(i, (due, handle));
        st.Type = type;
        Send(map, sd);
    }

    // Ported from rathena src/map/pc.cpp:13187-13219 (commit 1c33058), GPL-3.0
    private static void Expire(MapInstance map, Player sd, TimerHandle handle)
    {
        if (sd.Map != map || !States.TryGetValue(sd, out var st)) return; // another map's actor: pruned by Of()
        var i = st.Charms.FindIndex(c => c.Timer == handle);
        if (i < 0) return;
        st.Charms.RemoveAt(i);
        if (st.Charms.Count == 0) st.Type = TypeNone;
        Send(map, sd);
    }

    /// <summary>pc_delspiritcharm: only charms of the given type; the oldest go first.</summary>
    // Ported from rathena src/map/pc.cpp:13276-13313 (commit 1c33058), GPL-3.0
    public static void Del(MapInstance map, Player sd, int count, int type)
    {
        var st = Of(sd);
        if (st.Type != type || count <= 0 || st.Charms.Count == 0) return;
        count = Math.Min(count, st.Charms.Count);
        for (var i = 0; i < count; i++) st.Charms[i].Timer.Cancel();
        st.Charms.RemoveRange(0, count);
        if (st.Charms.Count == 0) st.Type = TypeNone;
        Send(map, sd);
    }

    /// <summary>pc_dead: the charms go (pc.cpp:9912-9913).</summary>
    public static void ClearOnDeath(MapInstance map, Player sd)
    {
        if (States.TryGetValue(sd, out var st) && st.Type != TypeNone && st.Charms.Count > 0) Del(map, sd, st.Charms.Count, st.Type);
    }

    /// <summary>unit_free: pc_delspiritcharm(sd, sd->spiritcharm, sd->spiritcharm_type) when the player leaves the server
    /// (unit.cpp:3985). The player is already off the map, so nobody is told.</summary>
    public static void Free(Player sd)
    {
        if (!States.TryGetValue(sd, out var st)) return;
        foreach (var c in st.Charms) c.Timer.Cancel();
        st.Charms.Clear();
        st.Carried.Clear();
        st.Type = TypeNone;
    }

    /// <summary>The timers belong to the map's actor: keep the time each charm has left when the player leaves the map.</summary>
    public static void OnLeaveMap(MapInstance map, Player sd)
    {
        if (!States.TryGetValue(sd, out var st)) return;
        foreach (var c in st.Charms)
        {
            c.Timer.Cancel();
            if (c.Due > map.Now) st.Carried.Add(c.Due - map.Now);
        }
        st.Charms.Clear();
        if (st.Carried.Count == 0) st.Type = TypeNone;
    }

    /// <summary>On entering a map: restart the carried charms on this map's actor (the spawn shows them).</summary>
    public static void OnEnterMap(MapInstance map, Player sd)
    {
        if (!States.TryGetValue(sd, out var st) || st.Carried.Count == 0) return;
        foreach (var left in st.Carried.OrderBy(t => t))
        {
            var due = map.Now + left;
            TimerHandle? handle = null;
            handle = map.Actor.AddTimer(due, _ => Expire(map, sd, handle!));
            st.Charms.Add((due, handle));
        }
        st.Carried.Clear();
    }

    /// <summary>clif_spiritcharm: ZC_SPIRITS_ATTRIBUTE to the area (or one viewer).</summary>
    public static void Send(MapInstance map, Player sd, Player? to = null)
    {
        var st = States.GetOrCreateValue(sd);
        var packet = new ZcSpiritsAttribute { Aid = (uint)sd.Id, Type = (short)(st.Charms.Count > 0 ? st.Type : TypeNone), Num = (short)st.Charms.Count };
        if (to is not null) to.Send(packet);
        else map.SendArea(sd.X, sd.Y, packet);
    }

    /// <summary>The bonus of skills that grow with charms of one element: count * per when the type matches.</summary>
    public static int Bonus(Unit? u, int type, int per) => Type(u) == type ? Count(u) * per : 0;

    /// <summary>battle_get_weapon_element / battle_get_magic_element: ten charms endow the weapon (battle.cpp:3478-3479, 3510-3511).</summary>
    public static int? Endow(Unit? u) => Type(u) is var t and not TypeNone && Count(u) >= Max ? t : null;
}

public static class NinjaSkills
{
    public const int NJ_TOBIDOUGU = 522, NJ_SYURIKEN = 523, NJ_KUNAI = 524, NJ_HUUMA = 525, NJ_ZENYNAGE = 526, NJ_TATAMIGAESHI = 527,
        NJ_KASUMIKIRI = 528, NJ_SHADOWJUMP = 529, NJ_KIRIKAGE = 530, NJ_UTSUSEMI = 531, NJ_BUNSINJYUTSU = 532, NJ_NINPOU = 533,
        NJ_KOUENKA = 534, NJ_KAENSIN = 535, NJ_BAKUENRYU = 536, NJ_HYOUSENSOU = 537, NJ_SUITON = 538, NJ_HYOUSYOURAKU = 539,
        NJ_HUUJIN = 540, NJ_RAIGEKISAI = 541, NJ_KAMAITACHI = 542, NJ_NEN = 543, NJ_ISSEN = 544;
    private const int ScHiding = 24;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(NJ_NEN));
        add(new StatusSkillImpl(NJ_UTSUSEMI));
        add(new Ratio(NJ_SYURIKEN, (_, _, lv) => 5 * lv)); // throwshuriken.cpp (RENEWAL)
        add(new Ratio(NJ_KUNAI, (_, _, lv) => -100 + 100 * lv)); // throwkunai.cpp (RENEWAL)
        add(new Huuma());
        add(new ZenyNage());
        add(new Tatamigaeshi());
        add(new Kasumikiri());
        add(new ShadowJump());
        add(new Kirikage());
        add(new Bunsinjyutsu());
        add(new Magic(NJ_KOUENKA, (s, lv) => -10 + SpiritCharms.Bonus(s, SpiritCharms.TypeFire, 10)));
        add(new Kaensin());
        add(new Bakuenryu());
        add(new Magic(NJ_HYOUSENSOU, (s, lv) => -30 + (s?.Sc.Has(NinjaSc.Suiton) == true ? 2 * lv : 0) + SpiritCharms.Bonus(s, SpiritCharms.TypeWater, 20)));
        add(new Suiton());
        add(new Hyousyouraku());
        add(new Magic(NJ_HUUJIN, (s, lv) => 50 + SpiritCharms.Bonus(s, SpiritCharms.TypeWind, 10)));
        add(new Raigekisai());
        add(new Kamaitachi());
        add(new Issen());
    }

    /// <summary>A plain weapon skill whose ratio is the formula (RENEWAL).</summary>
    public sealed class Ratio(int skillId, Func<BattleUnit, BattleUnit, int, int> add) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += add(src, target, lv);
    }

    /// <summary>The Ninja spells that are a single BF_MAGIC skill_attack; the ratio grows with charms of their element.</summary>
    public sealed class Magic(int skillId, Func<Unit?, int, int> add) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += add(src.Unit, lv);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>A self skill with a unit: skill_castend_nodamage_id's default places it on the caster (skill.cpp:4442-4445).
    /// The requirement is taken once, by skill_castend_pos2.</summary>
    public abstract class SelfUnit(int skillId) : SkillImpl(skillId)
    {
        [ThreadStatic] private static bool _placed;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src != target) return;
            UnitSkill.CastEndPos2(map, src, src.X, src.Y, SkillId, lv, tick, 0);
            _placed = true;
        }

        public override bool SkipConsume(Unit src)
        {
            if (!_placed) return false;
            _placed = false;
            return true;
        }
    }

    /// <summary>NJ_HUUMA (throwhuumashuriken.cpp): a splash with the caster's animation first (RENEWAL).</summary>
    public sealed class Huuma() : SplashSkillImpl(NJ_HUUMA)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -150 + 250 * lv;

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, SkillId, lv, DamageType.Single);
    }

    /// <summary>NJ_ZENYNAGE (throwzeny.cpp): a BF_MISC hit that pays the zeny it deals (battle.cpp:6676-6681).</summary>
    public sealed class ZenyNage() : SkillImpl(NJ_ZENYNAGE)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) // skill.cpp:8679-8684
        {
            var zeny = map.Data!.Skills.Get(SkillId)?.Require.Zeny[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1] ?? 0;
            if (p.Character.Zeny >= zeny) return true;
            UnitSkill.Fail(p, SkillId, SkillFail.Money);
            return false;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dmg = SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);
            if (src is Player sd && dmg > 0) Experience.PayZeny(sd, (int)Math.Min(dmg, sd.Character.Zeny));
        }
    }

    /// <summary>NJ_TATAMIGAESHI (improviseddefense.cpp): the unit on the caster, then SC_TATAMIGAESHI for Duration2.</summary>
    public sealed class Tatamigaeshi() : SelfUnit(NJ_TATAMIGAESHI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 10 * lv;
            ratio *= 2; // RENEWAL
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (SkillUnits.Place(map, src, SkillId, lv, src.X, src.Y, tick) is not null)
                StatusChange.ScStart1(map, src, src, NinjaSc.Tatamigaeshi, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>NJ_KASUMIKIRI (vanishingslash.cpp): the hit hides the caster.</summary>
    public sealed class Kasumikiri() : WeaponSkillImpl(NJ_KASUMIKIRI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 20 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, src, map.Data!.Skills.Get(SkillId)?.Sc ?? ScHiding, 100, lv, UnitSkill.Time(map, SkillId, lv));
    }

    /// <summary>NJ_SHADOWJUMP (shadowleap.cpp): jump to the cell, leave hiding.</summary>
    public sealed class ShadowJump() : SkillImpl(NJ_SHADOWJUMP)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (map.Cells.Walkable(x, y) && Knockback.CheckUnitMovePos(map, 5, src, x, y, true, false)) Knockback.Blown(map, src);
            StatusChange.End(map, src, ScHiding);
        }
    }

    /// <summary>NJ_KIRIKAGE (shadowslash.cpp): appear next to the target (not in GvG / Battlegrounds), then hit it.</summary>
    public sealed class Kirikage() : WeaponSkillImpl(NJ_KIRIKAGE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -50 + 150 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            int x = target.X, y = target.Y;
            if (Knockback.CheckUnitMovePos(map, 6, src, x, y, false, false) // map_flag_gvg2 / MF_BATTLEGROUND: no move
                && Spawner.SearchFreeCell(map, ref x, ref y, 1, 1, 0, 8, map.Data!.Battle)
                && Knockback.MovePos(map, src, x, y, false, false))
                Knockback.Blown(map, src);
            StatusChange.End(map, src, ScHiding);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>NJ_BUNSINJYUTSU (mirrorimage.cpp): recasting replaces the images; SC_NEN ends.</summary>
    public sealed class Bunsinjyutsu() : StatusSkillImpl(NJ_BUNSINJYUTSU)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedsNen(p, SkillId);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.End(map, target, NinjaSc.Bunsinjyutsu);
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            StatusChange.End(map, target, NinjaSc.Nen);
        }
    }

    /// <summary>skill.cpp:8661-8673: Final Strike and Mirror Image need SC_NEN.</summary>
    private static bool NeedsNen(Player p, int skillId)
    {
        if (p.Sc.Has(NinjaSc.Nen)) return true;
        UnitSkill.Fail(p, skillId);
        return false;
    }

    /// <summary>NJ_KAENSIN (crimsonfireformation.cpp): fire cells around the caster.</summary>
    public sealed class Kaensin() : SelfUnit(NJ_KAENSIN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -50 + SpiritCharms.Bonus(src.Unit, SpiritCharms.TypeFire, 20);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            ClearGroups(map, src); // skill_clear_group(src, 1): earlier Kaensin and Suiton (skill.cpp:5992-5994)
            if (SkillUnits.Place(map, src, SkillId, lv, x, y, tick) is { } g)
                foreach (var u in g.Units) u.Val2 = (lv + 1) / 2 + 4; // hits per cell
        }
    }

    /// <summary>skill_clear_group(src, 1): the caster's Kaensin and Suiton groups (skill.cpp, flag 1).</summary>
    private static void ClearGroups(MapInstance map, Unit src)
    {
        foreach (var g in SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && g.SkillId is NJ_KAENSIN or NJ_SUITON).ToList())
            SkillUnits.DelGroup(map, g);
    }

    /// <summary>NJ_BAKUENRYU (ragingfiredragon.cpp): a fire unit put on the target.</summary>
    public sealed class Bakuenryu() : SkillImpl(NJ_BAKUENRYU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 50 + 150 * lv + SpiritCharms.Bonus(src.Unit, SpiritCharms.TypeFire, 100);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillUnits.Place(map, src, SkillId, lv, target.X, target.Y, tick);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>NJ_SUITON (hiddenwater.cpp): water cells that slow enemies (SC_SUITON).</summary>
    public sealed class Suiton() : SkillImpl(NJ_SUITON)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            ClearGroups(map, src); // skill.cpp:5996-5998
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }
    }

    /// <summary>NJ_HYOUSYOURAKU (icemeteor.cpp): ice around the caster that may freeze.</summary>
    public sealed class Hyousyouraku() : SelfUnit(NJ_HYOUSYOURAKU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 50 * lv + SpiritCharms.Bonus(src.Unit, SpiritCharms.TypeWater, 100);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Freeze, 10 + 10 * lv, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>NJ_RAIGEKISAI (lightningstrikeofdestruction.cpp).</summary>
    public sealed class Raigekisai() : SkillImpl(NJ_RAIGEKISAI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 100 * lv + SpiritCharms.Bonus(src.Unit, SpiritCharms.TypeWind, 20);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>NJ_KAMAITACHI (kamaitachi.cpp): a line of wind towards the target (map_foreachindir).</summary>
    public sealed class Kamaitachi() : SkillImpl(NJ_KAMAITACHI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 100 * lv + SpiritCharms.Bonus(src.Unit, SpiritCharms.TypeWind, 100);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var type = SkillAttack.TypeOf(sk);
            SkillAttack.AreaTemp[1] = target.Id;
            var hit = SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, sk.GetSplash(lv), sk.GetMaxCount(lv), 0, src,
                flag | SkillFlag.BctEnemy, bl => SkillAttack.Attack(map, type, src, src, bl, SkillId, lv, tick, flag));
            if (hit == 0) SkillAttack.Attack(map, type, src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>NJ_ISSEN (finalstrike.cpp, RENEWAL): jump past the target, a BF_MISC hit, the caster drops to 1% HP.</summary>
    public sealed class Issen() : SkillImpl(NJ_ISSEN)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => NeedsNen(p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            int x = dir is > 0 and < 4 ? -2 : dir > 4 ? 2 : 0;
            int y = dir is > 2 and < 6 ? -2 : dir == 7 || dir < 2 ? 2 : 0;
            if (Knockback.CheckUnitMovePos(map, 5, src, target.X + x, target.Y + y, true, true)) Knockback.Blown(map, src);
            SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);
            var hp = Math.Max(Combat.MaxHp(src) / 100, 1); // status_set_hp
            SkillHelpers.Heal(map, src, hp - Combat.Hp(src), 0);
            StatusChange.End(map, src, NinjaSc.Nen);
            StatusChange.End(map, src, ScHiding);
        }
    }

    // ---- battle and status ----

    /// <summary>battle_calc_misc_attack: NJ_ZENYNAGE and NJ_ISSEN (battle.cpp:6472-6488, 6509-6530). Null for other skills.</summary>
    public static long? MiscDamage(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, ref int div, ref int flag)
    {
        switch (skillId)
        {
            case NJ_ZENYNAGE:
            {
                long d = data.Skills.Get(skillId)?.Require.Zeny[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1] ?? 0;
                if (d == 0) d = 2;
                d += rnd.Next((int)Math.Min(d + 1, int.MaxValue)); // rnd_value(0, damage)
                if (target.Unit is Mob { Data.Class: Data.MobClass.Boss }) d /= 3;
                if (target.Type == BlType.Pc) d /= 2;
                if (src.Player is { } sd) d = Math.Min(d, sd.Character.Zeny);
                return d;
            }
            case NJ_ISSEN:
            {
                var s = src.Status;
                var hp = (long)(src.Unit is { } u ? Combat.Hp(u) : 0);
                var maxHp = Math.Max(1, src.Unit is { } u2 ? Combat.MaxHp(u2) : 1);
                var atk = WeaponAttack.Calc(src, target, data, rnd, skillId, lv, 0).Total;
                var d = hp + atk * hp * lv / maxHp;
                if (src.Unit?.Sc.Get(NinjaSc.Bunsinjyutsu) is { Val2: > 0 and var i })
                {
                    div = -(i + 2);
                    d += d * ((i + 1) * 10 / 5) / 10;
                }
                d -= target.Status.Def2 + target.Status.Def;
                flag |= 0x01; // BF_WEAPON
                return d;
            }
        }
        return null;
    }

    /// <summary>status_change_start values (status.cpp:11030-11045, 11722-11728).</summary>
    public static void StartValues(Unit bl, int type, int val1, ref int val2, ref int val3)
    {
        switch (type)
        {
            case NinjaSc.Suiton:
                if (val2 == 0 || bl is Player sd && IsNinjaClass(sd)) { val2 = 0; val3 = 0; break; } // no penalties
                val3 = 50;
                val2 = 3 * ((val1 + 1) / 3);
                if (val1 > 4) val2--;
                break;
            case NinjaSc.Utsusemi:
                val2 = (val1 + 1) / 2;
                val3 = bl.Map?.Data?.Skills.Get(NJ_UTSUSEMI)?.GetBlewCount(val1) ?? 0;
                break;
            case NinjaSc.Bunsinjyutsu:
                val2 = (val1 + 1) / 2;
                break;
        }
    }

    /// <summary>(sd->class_ &amp; MAPID_FIRSTMASK) == MAPID_NINJA.</summary>
    private static bool IsNinjaClass(Player sd) =>
        sd.Map?.Data is { } data && data.Jobs.Get(sd.Character.Class) is { } job && data.Jobs.IsJob(job.MapId, Data.JobDb.FirstMask, "NINJA");

    /// <summary>The stat parts: SC_NEN STR / INT, SC_SUITON AGI (status.cpp:6775-6776, 6852-6853, 6984-6985).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(NinjaSc.Nen) is { } nen) { s.Str += nen.Val1; s.Int += nen.Val1; }
        if (sc.Get(NinjaSc.Suiton) is { Val3: not 0 } su) s.Agi -= su.Val2;
    }

    /// <summary>status_calc_speed: SC_SUITON (status.cpp:8102-8103).</summary>
    public static int Slow(StatusChanges sc) => sc.Get(NinjaSc.Suiton)?.Val3 ?? 0;

    /// <summary>battle_status_block_damage: SC_TATAMIGAESHI on long range weapon hits (battle.cpp:1586-1589), SC_UTSUSEMI /
    /// SC_BUNSINJYUTSU on weapon hits (battle.cpp:1622-1640). True = blocked.</summary>
    public static bool Block(MapInstance map, Unit target, int flag, int skillId)
    {
        const int bfWeapon = 0x01, bfMagic = 0x02, bfLong = 0x40;
        if (target.Sc.Has(NinjaSc.Tatamigaeshi) && (flag & (bfMagic | bfLong)) == bfLong) return true;
        if ((flag & bfWeapon) == 0 || map.Data!.Skills.Get(skillId)?.Inf2.Contains("IgnoreCicada") == true) return false;
        var type = target.Sc.Has(NinjaSc.Utsusemi) ? NinjaSc.Utsusemi : target.Sc.Has(NinjaSc.Bunsinjyutsu) ? NinjaSc.Bunsinjyutsu : -1;
        if (type < 0 || target.Sc.Get(type) is not { } sce) return false;
        if (--sce.Val2 <= 0) StatusChange.End(map, target, type);
        return true;
    }

    /// <summary>skill_unit_onplace(_timer) for the Ninja units. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        switch (g.SkillId)
        {
            case NJ_SUITON: // skill.cpp:6533-6537
                if (!bl.Sc.Has(NinjaSc.Suiton))
                    StatusChange.ScStart4(map, ss, bl, NinjaSc.Suiton, 100, g.SkillLv, SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy) ? 1 : 0, 0, 0,
                        g.Limit - (tick - g.Tick));
                return true;
            case NJ_KAENSIN: // skill.cpp:6902-6917
            {
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy) || !hit()) return true;
                var count = 0;
                int x = bl.X, y = bl.Y;
                do
                    SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick + (long)count * g.Interval, 0, u.Id);
                while (g.Interval > 0 && --u.Val2 > 0 && x == bl.X && y == bl.Y && ++count < 100 / g.Interval && !bl.IsDead);
                if (u.Val2 <= 0) SkillUnits.DelUnit(map, g, u);
                return true;
            }
            case NJ_TATAMIGAESHI: // skill.cpp:7170-7172
                if (SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy) && hit())
                    SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                return true;
        }
        return false;
    }

    /// <summary>skill_unit_onleft: SC_SUITON ends off the cells (skill.cpp:7728).</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        if (bl.Sc.Has(NinjaSc.Suiton)
            && !SkillUnits.Groups(map).Any(g => g.SkillId == NJ_SUITON && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
            StatusChange.End(map, bl, NinjaSc.Suiton);
    }
}
