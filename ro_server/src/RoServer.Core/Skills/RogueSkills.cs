// Rogue skills. Ported from rathena src/map/skills/thief/mug.cpp (RG_STEALCOIN), backstab.cpp, sightlessmind.cpp
// (RG_RAID), snatch.cpp (RG_INTIMIDATE), divestweapon.cpp / divestshield.cpp / divestarmor.cpp / divesthelm.cpp,
// closeconfine.cpp and skill_factory_thief.cpp (commit 1c33058), GPL-3.0; plus src/map/skill.cpp: the RG_BACKSTAP and
// RG_STEALCOIN cases of skill_castend_id's checks (4651-4668), the Intimidate chance in skill_attack (3248-3253) and its
// timer skill (3686-3687, 3730-3737), skill_isCopyable 788-809, skill_do_copy 2534-2600 and the copy in skill_attack
// (3145-3148), skill_sit_count / skill_sit_in / skill_sit_out / skill_sit 10761-10880; src/map/pc.cpp:2406-2416 (the
// copied skill loaded from CLONE_SKILL / CLONE_SKILL_LV); src/map/status.cpp SC_CLOSECONFINE2 start 11487-11509 and end
// 13675-13700, SC_CLOSECONFINE flee 7641-7642, SC_RAID (battle.cpp:1754-1759, Battle/StatusDamage.cs); src/map/mob.cpp
// Gangster's Paradise protection (1336-1338, 1911).
// Coverage: RG_STEALCOIN, RG_BACKSTAP (RENEWAL: steps behind the target, 2 hits with a dagger, stun), RG_RAID (+ SC_RAID),
// RG_INTIMIDATE, RG_STRIPWEAPON / SHIELD / ARMOR / HELM (Skills/EquipBreak.cs), RG_CLOSECONFINE, RG_PLAGIARISM (the
// copy, kept over relog through the CLONE_SKILL variables; passive ASPD in StatusCalcPort is not ported), RG_GANGSTER
// (skill_sit, called by Units/Sitting.cs when a player sits or stands).
// RG_SNATCHER (Gank on a normal hit, SkillAttack.AdditionalEffect, skill.cpp:1380-1388), RG_TUNNELDRIVE (the slow
// while hidden, StatusChangeCalc.Speed, status.cpp:8062-8063), RG_COMPULSION (Items/NpcShop.cs ModifyBuyValue).
// RG_GRAFFITI (scribble.cpp: the UNT_GRAFFITI unit with the text of CZ_USE_SKILL_TOGROUND_WITHTALKBOX, shown with
// ZC_GRAFFITI_ENTRY; skill_check_condition_castbegin 8362-8366 fails while any Graffiti is on the map), RG_CLEANER
// (remover.cpp, skill_graffitiremover 11086-11102: removes every Graffiti in the splash area).
// RG_FLAGGRAFFITI has no implementation in rathena 1c33058 (only the skill_db entry): FlagGraffiti below only shows the
// position effect and ends like rathena's unknown skill (skill.cpp:5420-5446).
// Reproduce (SC_REPRODUCE) and SC_PRESERVE go through DoCopy / IsCopyable below (ShadowChaserSkills keeps the slot).
// Left out: the NoReiteration unit flag, CopyFlags RemoveRequirement, ending Close Confine when either side is knocked back (map_moveblock), the
// status_change_timer_sub sweep when the confining caster is freed.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Rogue sc_type values (status.hpp).</summary>
public static class RogueSc
{
    public const int Preserve = 151, CloseConfine = 162, CloseConfine2 = 163, Raid = 513;
}

public static class RogueSkills
{
    public const string CloneSkillVar = "CLONE_SKILL", CloneSkillLvVar = "CLONE_SKILL_LV"; // skill.hpp:2910-2912

    public static void Register(Action<SkillImpl> add)
    {
        add(new Mug());
        add(new BackStab());
        add(new SightlessMind());
        add(new Snatch());
        add(new Divest(SkillIds.RG_STRIPWEAPON));
        add(new Divest(SkillIds.RG_STRIPSHIELD));
        add(new Divest(SkillIds.RG_STRIPARMOR));
        add(new Divest(SkillIds.RG_STRIPHELM));
        add(new CloseConfineSkill());
        add(new Scribble());
        add(new FlagGraffiti());
        add(new Remover());
    }

    private static readonly ConditionalWeakTable<Mob, StrongBox<bool>> CoinFlags = new();

    /// <summary>md->state.steal_coin_flag.</summary>
    public static bool CoinStolen(Mob md) => CoinFlags.TryGetValue(md, out var b) && b.Value;

    public sealed class Mug() : SkillImpl(SkillIds.RG_STEALCOIN)
    {
        // does not work on non-monsters, bosses and targets already mugged (skill.cpp:4664-4668)
        public override SkillFail? CheckTarget(Unit src, Unit target) =>
            target is not Mob md || (md.Mode & MobMode.StatusImmune) != 0 || CoinStolen(md) ? SkillFail.Level : null;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || target is not Mob dstmd) return;
            var targetLv = dstmd.Level;
            var rate = 10 * SkillTree.Check(sd, SkillId) + sd.Status.Dex / 2 + sd.Status.Luk / 2 + 2 * (sd.Character.BaseLevel - targetLv);
            if (!(map.Random.Next(1000) < rate)) // rnd_chance_official(rate, 1000)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            CoinFlags.GetOrCreateValue(dstmd).Value = true;
            var amount = 8 * targetLv + map.Random.Next(2 * targetLv + 1); // rnd_value(8 * lv, 10 * lv)
            amount += lv * targetLv / 10;
            Experience.GetZeny(sd, amount);
            // a 0 damage event that might make the monster switch target to the caster
            Combat.BattleDamage(map, src, target, 0, 1, DamageLevel.Def, tick);
            UnitSkill.NoDamage(map, src, target, SkillId, amount); // the client shows the zeny stolen
        }
    }

    public sealed class BackStab() : SkillImpl(SkillIds.RG_BACKSTAP)
    {
        public override SkillFail? CheckTarget(Unit src, Unit target) =>
            Combat.CheckDistance(src, target, 0) ? SkillFail.Max : null; // skill.cpp:4651-4662 (RENEWAL: no direction check)

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit is Player sd && sd.Status.Weapon == WDagger) d.Div = 2; // RENEWAL
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Unit is Player sd && sd.Status.Weapon == WBow && (src.Unit.Map?.Data?.Battle.Get("backstab_bow_penalty", 1) ?? 1) != 0)
                ratio += (200 + 40 * lv) / 2;
            else
                ratio += 200 + 40 * lv;
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += lv; // RENEWAL

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 5 + 2 * lv, lv, UnitSkill.Time(map, SkillId, lv)); // RENEWAL

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // RENEWAL: step to the cell behind the target
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            var x = dir is > 0 and < 4 ? -1 : dir > 4 ? 1 : 0;
            var y = dir is > 2 and < 6 ? -1 : dir == 7 || dir < 2 ? 1 : 0;
            if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy) && Knockback.MovePos(map, src, target.X + x, target.Y + y, true, true))
            {
                StatusChange.End(map, src, Sc.Hiding);
                dir = dir < 4 ? dir + 4 : dir - 4; // change direction
                target.Dir = (Dir)dir;
                Knockback.Blown(map, src); // clif_blown
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>RG_RAID: hits every enemy around the caster, then leaves hiding.</summary>
    public sealed class SightlessMind() : SplashSkillImpl(SkillIds.RG_RAID)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -100 + 50 + lv * 150; // RENEWAL

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            StatusChange.End(map, src, Sc.Hiding);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            StatusChange.ScStart1(map, src, target, Sc.Stun, 10 + 3 * lv, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.ScStart1(map, src, target, Sc.Blind, 10 + 3 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
            StatusChange.ScStart1(map, src, target, RogueSc.Raid, 100, lv, 10000); // RENEWAL: hardcoded to 10 seconds
        }
    }

    public sealed class Snatch() : WeaponSkillImpl(SkillIds.RG_INTIMIDATE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 30 * lv;
    }

    /// <summary>skill_attack's RG_INTIMIDATE chance (skill.cpp:3248-3253): the teleport is a timer skill 800 ms later.</summary>
    public static void AfterAttack(MapInstance map, Unit src, Unit bl, int skillId, int lv, long damage, long tick, int flag)
    {
        if (skillId != SkillIds.RG_INTIMIDATE || damage <= 0) return;
        if (bl is Mob m && (m.Mode & MobMode.StatusImmune) != 0) return;
        var rate = 50 + lv * 5 + (Level(src) - Level(bl));
        if (map.Random.Next(100) < rate) SkillTimers.Add(map, src, tick + 800, bl.Id, 0, 0, skillId, lv, 0, flag);
    }

    private static int Level(Unit u) => u switch { Player p => p.Character.BaseLevel, Mob m => m.Level, _ => 1 };

    /// <summary>The RG_INTIMIDATE timer skill (skill.cpp:3730-3737): the caster teleports and takes the target along.</summary>
    public static void IntimidateTimer(MapInstance map, Unit src, Unit? target)
    {
        if (target is null || target.Map != map || !Combat.CheckDistance(src, target, MapInstance.AreaSize)) target = src; // required since it has to warp
        var world = map.World;
        var rnd = map.Random;
        var bc = map.Data!.Battle;
        var plan = world is null ? new ScriptUnits.WarpPlan(0, -1, -1) : ScriptUnits.PlanWarp(world, src, map, map, -1, -1, rnd);
        if (plan.Code != 0) return;
        int x = plan.X, y = plan.Y;
        if (x < 0 && !ScriptUnits.SearchFreeCell(map.Cells, bc, rnd, ref x, ref y, -1, -1)) return;
        Move(map, src, x, y);
        if (target == src || target.IsDead) return;
        int tx = x, ty = y;
        ScriptUnits.SearchFreeCell(map.Cells, bc, rnd, ref tx, ref ty, 1, 1); // map_search_freecell(src, 0, &x, &y, 1, 1, 0)
        Move(map, target, tx, ty);
    }

    private static void Move(MapInstance map, Unit bl, int x, int y)
    {
        if (bl is Player p && map.World is { } w) _ = w.WarpAsync(p, map.Name, x, y, map.Random); // unit_warp: pc_setpos
        else ScriptUnits.WarpOnMap(map, bl, x, y);
    }

    /// <summary>RG_STRIP*: skill_strip_equip; the client is told when nothing came off.</summary>
    public sealed class Divest(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var i = EquipBreak.Strip(map, src, target, SkillId, lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, i);
            if (src is Player sd && !i) UnitSkill.Fail(sd, SkillId); // nothing stripped
        }
    }

    public sealed class CloseConfineSkill() : SkillImpl(SkillIds.RG_CLOSECONFINE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart4(map, src, target, type, 100, lv, src.Id, 0, 0, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>SC_CLOSECONFINE2 start (status.cpp:11487-11509): the caster must exist; it gets (or refreshes) SC_CLOSECONFINE.</summary>
    public static bool? CheckCloseConfine(MapInstance map, Unit bl, int val2) =>
        val2 != 0 && map.Find(val2) is not null ? null : false; // status failed

    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, long tick)
    {
        if (type == RogueSc.CloseConfine) return;
        if (map.Find(val2) is not { } src2) return;
        if (src2.Sc.Get(RogueSc.CloseConfine) is not { } sce2)
            StatusChange.ScStart4(map, src2, src2, RogueSc.CloseConfine, 100, val1, 1, 50 /* RENEWAL flee */, 0, tick + 1000);
        else
        {
            // increase count of locked enemies and refresh time
            sce2.Val2++;
            StatusChange.Refresh(map, src2, sce2, tick + 1000);
        }
    }

    /// <summary>status_change_end SC_CLOSECONFINE2 / SC_CLOSECONFINE (status.cpp:13675-13700).</summary>
    public static void CloseConfineEnded(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == RogueSc.CloseConfine2)
        {
            if (map.Find(e.Val2) is { } src && src.Sc.Get(RogueSc.CloseConfine) is { } sce && --sce.Val1 <= 0)
                StatusChange.End(map, src, RogueSc.CloseConfine); // no more holds, free him up
            return;
        }
        // the caster released the hold on everyone
        foreach (var u in map.Units.ToList())
            if (u.Sc.Get(RogueSc.CloseConfine2) is { } c2 && c2.Val2 == bl.Id)
            {
                c2.Val2 = 0;
                StatusChange.End(map, u, RogueSc.CloseConfine2);
            }
    }

    // ---- Plagiarism ----------------------------------------------------------------------------------------------

    /// <summary>skill_isCopyable: 1 when Plagiarism can copy the skill (the copier does not know it, or it is the old clone).</summary>
    public static int IsCopyable(Player sd, GameData data, int skillId)
    {
        if (data.Skills.Get(skillId) is not { } s) return 0;
        var st = sd.SkillState;
        // Only copy skill that player doesn't have or the skill is old clone (skill.cpp:794-796): status.skill[idx].id is set
        // for every skill of the tree whose requirements are met, learned or not, and for item-granted skills.
        var has = sd.Skills.GetValueOrDefault(skillId) > 0 || st.Tree.Contains(skillId) || st.ItemSkills.ContainsKey(skillId) || st.Temporary.ContainsKey(skillId);
        if (has && st.CloneSkillId != skillId && st.ReproduceSkillId != skillId) return 0;
        // Reproduce copies while SC__REPRODUCE is on (skill.cpp:800-802)
        if (s.CopyReproduce && sd.Skills.GetValueOrDefault(ShadowChaserSkills.SC_REPRODUCE) > 0 && sd.Sc.Get(ShadowChaserSc.Reproduce) is { Val1: > 0 }) return 2;
        if (s.CopyPlagiarism && SkillTree.Check(sd, SkillIds.RG_PLAGIARISM) > 0 && !sd.Sc.Has(RogueSc.Preserve)) return 1;
        return 0;
    }

    /// <summary>skill_attack's copy (skill.cpp:3145-3148) and skill_do_copy for Plagiarism.</summary>
    public static void DoCopy(MapInstance map, Unit src, Unit bl, int skillId, int lv, long damage)
    {
        if (bl is not Player tsd || map.Data!.Skills.Get(skillId) is not { } s || !(s.CopyPlagiarism || s.CopyReproduce)) return;
        if (damage <= 0 || damage >= Combat.Hp(bl)) return; // cannot copy skills if the blow will kill you
        // skill_do_copy (skill.cpp:2534-2600)
        var plag = SkillTree.Check(tsd, SkillIds.RG_PLAGIARISM);
        if (plag == 0 && tsd.Skills.GetValueOrDefault(ShadowChaserSkills.SC_REPRODUCE) == 0) return;
        if (tsd.Sc.Has(RogueSc.Preserve) && !tsd.Sc.Has(ShadowChaserSc.Reproduce)) return;
        skillId = SkillDummy.ToSkillId(map.Data.Skills, skillId); // skill.cpp:2547
        if (map.Data.Skills.Get(skillId) is not { } ps) return; // skill_get_index
        s = ps;
        switch (IsCopyable(tsd, map.Data, skillId))
        {
            case 1: // Plagiarism; a Reproduce copy of the same skill goes
                if (tsd.SkillState.ReproduceSkillId == skillId) ShadowChaserSkills.SetReproduce(map, tsd, 0, 0);
                SetClone(map, tsd, skillId, Math.Min(lv, plag)); // cap level to RG_PLAGIARISM level
                break;
            case 2: // Reproduce: the level is SC__REPRODUCE's, capped by the skill's max (a player) or the cast level (a monster)
                if (tsd.SkillState.CloneSkillId == skillId) SetClone(map, tsd, 0, 0);
                var rlv = tsd.Sc.Get(ShadowChaserSc.Reproduce)?.Val1 ?? 1;
                rlv = src is Player ? Math.Min(rlv, s.MaxLevel) : Math.Min(rlv, lv);
                ShadowChaserSkills.SetReproduce(map, tsd, skillId, rlv);
                break;
        }
    }

    /// <summary>pc_skill_plagiarism_reset + the new clone: the variables, the tree and the skill list.</summary>
    public static void SetClone(MapInstance? map, Player sd, int skillId, int lv)
    {
        var st = sd.SkillState;
        st.CloneSkillId = skillId;
        st.CloneSkillLv = lv;
        st.CloneLoaded = true;
        var vars = map?.World?.CharVariables;
        vars?.SetNum(sd.CharId, CloneSkillVar, skillId);
        vars?.SetNum(sd.CharId, CloneSkillLvVar, lv);
        if (map?.Data is { } data)
        {
            SkillTree.Calc(sd, data);
            SkillTree.SendList(sd, data);
        }
    }

    /// <summary>pc.cpp:2406-2416: read the copied skill from CLONE_SKILL / CLONE_SKILL_LV once the variables are loaded.</summary>
    public static void LoadClone(Player sd, Items.ICharVariables? vars)
    {
        var st = sd.SkillState;
        if (st.CloneLoaded || vars is null || !vars.IsLoaded(sd.CharId)) return;
        st.CloneLoaded = true;
        st.CloneSkillId = (int)vars.GetNum(sd.CharId, CloneSkillVar);
        st.CloneSkillLv = (int)vars.GetNum(sd.CharId, CloneSkillLvVar);
    }

    /// <summary>The copied skill's level as pc_checkskill sees it (capped by Plagiarism), 0 when skillId is not the clone.</summary>
    public static int CloneLevel(Player sd, int skillId)
    {
        var st = sd.SkillState;
        if (st.CloneSkillId == 0 || st.CloneSkillId != skillId) return 0;
        var plag = sd.Skills.GetValueOrDefault(SkillIds.RG_PLAGIARISM);
        return plag <= 0 ? 0 : Math.Min(st.CloneSkillLv, plag);
    }

    // ---- Gangster's Paradise -------------------------------------------------------------------------------------

    private const int TkHpTime = 422, TkSpTime = 423; // TK_HPTIME, TK_SPTIME

    /// <summary>skill_sit_count: sitting, and RG_GANGSTER (flag&amp;1) or a Taekwon rest skill (flag&amp;2) learned.</summary>
    private static bool SitCount(Player sd, int flag) => sd.SkillState.Sitting
        && (((flag & 1) != 0 && SkillTree.Check(sd, SkillIds.RG_GANGSTER) > 0)
            || ((flag & 2) != 0 && (SkillTree.Check(sd, TkHpTime) > 0 || SkillTree.Check(sd, TkSpTime) > 0)));

    private static List<Player> Near(MapInstance map, Player sd, int range) =>
        [.. map.UnitsInRange(sd.X, sd.Y, range, mobs: false).OfType<Player>().Where(p => Math.Abs(p.X - sd.X) <= range && Math.Abs(p.Y - sd.Y) <= range)];

    /// <summary>
    /// skill_sit: the sit icon, then the area bonuses: two or more sitting Rogues with RG_GANGSTER near each other are left
    /// alone by monsters; two or more sitting Taekwon with TK_HPTIME / TK_SPTIME rest (sd->state.rest, Status/NaturalHeal.cs).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:10759-10865 (commit 1c33058), GPL-3.0
    public static void SkillSit(MapInstance map, Player sd, bool sitting)
    {
        sd.SkillState.Sitting = sitting;
        StatusChange.Icon(map, sd, global::RoServer.Core.Units.Sitting.EfstSit, sitting, 0, 0, 0, 0); // skill.cpp:10851-10854
        int flag = 0, range = 0, lv;
        var data = map.Data!;
        if ((lv = SkillTree.Check(sd, SkillIds.RG_GANGSTER)) > 0) { flag |= 1; range = data.Skills.Get(SkillIds.RG_GANGSTER)!.GetSplash(lv); }
        if ((lv = SkillTree.Check(sd, TkHpTime)) > 0) { flag |= 2; range = data.Skills.Get(TkHpTime)!.GetSplash(lv); }
        else if ((lv = SkillTree.Check(sd, TkSpTime)) > 0) { flag |= 2; range = data.Skills.Get(TkSpTime)!.GetSplash(lv); }
        if (flag == 0) return; // no need to count area if no skills are learned
        var near = Near(map, sd, range);
        if (sitting)
        {
            if (near.Count(p => SitCount(p, flag)) > 1)
                foreach (var p in near.Where(p => p.SkillState.Sitting)) // skill_sit_in
                {
                    if ((flag & 1) != 0 && SkillTree.Check(p, SkillIds.RG_GANGSTER) > 0) p.SkillState.GangsterParadise = true;
                    if ((flag & 2) != 0 && (SkillTree.Check(p, TkHpTime) > 0 || SkillTree.Check(p, TkSpTime) > 0))
                    {
                        p.SkillState.Rest = true;
                        NaturalHeal.CalcRegenRate(p, data.StatusChanges); // status_calc_regen_rate (skill.cpp:10796)
                    }
                }
            return;
        }
        foreach (var p in near) // skill_sit_out
        {
            if (Near(map, p, range).Count(o => SitCount(o, flag)) > 1) continue;
            if ((flag & 1) != 0) p.SkillState.GangsterParadise = false;
            if ((flag & 2) != 0 && p.SkillState.Rest)
            {
                p.SkillState.Rest = false;
                NaturalHeal.CalcRegenRate(p, data.StatusChanges); // status_calc_regen_rate (skill.cpp:10821)
            }
        }
        // the one standing up loses the bonus (rathena keeps it while two others sit near; it only matters when sitting)
        if ((flag & 1) != 0) sd.SkillState.GangsterParadise = false;
        if ((flag & 2) != 0) sd.SkillState.Rest = false;
    }

    /// <summary>mob.cpp:1336-1338 and 1911: a monster leaves a player in Gangster's Paradise alone (unless status immune).</summary>
    public static bool Protected(Mob md, Unit target) =>
        target is Player { SkillState.GangsterParadise: true } && (md.Mode & MobMode.StatusImmune) == 0;

    /// <summary>
    /// RG_FLAGGRAFFITI: rathena has only the skill_db row, so skill_castend_pos2 sends ZC_NOTIFY_GROUNDSKILL and stops as for
    /// an unknown skill (the SP of skill_consume_requirement type 1 is already paid; no items, no fail message).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:5420-5446 (commit 1c33058), GPL-3.0
    public sealed class FlagGraffiti() : SkillImpl(SkillIds.RG_FLAGGRAFFITI)
    {
        public override bool UnknownInRathena => true;
    }

    /// <summary>RG_GRAFFITI: one Graffiti unit with the caster's text; fails while any Graffiti is on the map.</summary>
    // Ported from rathena src/map/skills/thief/scribble.cpp, skill.cpp:8362-8366, 11086-11102 (commit 1c33058), GPL-3.0
    public sealed class Scribble() : SkillImpl(SkillIds.RG_GRAFFITI)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (GraffitiIn(map, 0, 0, int.MaxValue, int.MaxValue).Count == 0) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>RG_CLEANER: skill_graffitiremover with remove 1 over the splash area.</summary>
    // Ported from rathena src/map/skills/thief/remover.cpp, skill.cpp:11086-11102 (commit 1c33058), GPL-3.0
    public sealed class Remover() : SkillImpl(SkillIds.RG_CLEANER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var (g, u) in GraffitiIn(map, x - i, y - i, x + i, y + i)) SkillUnits.DelUnit(map, g, u);
        }
    }

    private static List<(SkillUnitGroup, SkillUnitCell)> GraffitiIn(MapInstance map, int x0, int y0, int x1, int y1) =>
        [.. SkillUnits.Groups(map).Where(g => g.UnitId == SkillUnits.UntGraffiti)
            .SelectMany(g => g.Units.Where(u => u.Alive && u.X >= x0 && u.X <= x1 && u.Y >= y0 && u.Y <= y1).Select(u => (g, u)))];
}
