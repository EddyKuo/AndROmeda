// Shadow Chaser skills. Ported from rathena src/map/skills/thief/reproduce.cpp, invisibility.cpp, bodypainting.cpp,
// masqueradeenervation.cpp, masqueradegloomy.cpp, masqueradeignorance.cpp, masqueradelaziness.cpp,
// masqueradeunlucky.cpp, masqueradeweakness.cpp, triangleshot.cpp, fatalmenace.cpp, shadowform.cpp,
// stripaccessory.cpp and skill_factory_thief.cpp:217-260 (SC_DEADLYINFECT is a StatusSkillImpl) (commit 1c33058),
// GPL-3.0, with:
//   status.cpp status_change_start 10516-10533 (SC__STRIPACCESSORY takes the accessories off), 11963-12023 (val setup of
//   SC__SHADOWFORM, SC__STRIPACCESSORY, SC__INVISIBILITY, SC__ENERVATION, SC__GROOMY, SC__LAZINESS, SC__UNLUCKY,
//   SC__WEAKNESS), status_change_timer 14657-14676 (SC__REPRODUCE, SC__SHADOWFORM, SC__INVISIBILITY SP drain),
//   status_get_hpbonus 3252-3253 (SC__WEAKNESS), status_calc_int/dex/luk 7018-7019, 7086-7087, 7143-7144
//   (SC__STRIPACCESSORY), status_calc_batk/watk 7314-7315, 7379-7380 (SC__ENERVATION), status_calc_critical 7523-7526,
//   status_calc_hit 7573-7574, status_calc_flee 7689-7690, status_calc_flee2 7731-7732, status_calc_aspd 8319-8324;
//   skill.cpp skill_attack 2909-2911 (SC_TRIANGLESHOT knockback chance, in Skills/SkillAttack.cs), skill_get_requirement
//   9803-9804 (SC__LAZINESS SP), 9832-9837 (SC__UNLUCKY zeny), skill_castfix_sc 10317-10318 (SC__LAZINESS cast time),
//   skill_strip_equip 2080-2200 (SC_STRIPACCESSARY rate and time); pc.cpp:1951 (no accessories while stripped, in
//   Skills/EquipBreak.cs).
// Coverage: SC_REPRODUCE (the toggle, its SP drain and the copy slot: skill.cpp skill_isCopyable 800-802, skill_do_copy
// 2534-2600 in RogueSkills.DoCopy, pc.cpp:2417-2427 loading REPRODUCE_SKILL / REPRODUCE_SKILL_LV, pc_skill_plagiarism_reset
// 5559-5590, skill_get_requirement 9797-9798 +30% SP), SC_INVISIBILITY (with its ghost attack element, status.cpp:8860-8861,
// in Status/StatusChangeCalc.cs), SC_BODYPAINT, SC_ENERVATION, SC_GROOMY (status.cpp:11998-12004: riders lose the mount,
// pets go back to their egg is not ported), SC_IGNORANCE, SC_LAZINESS, SC_UNLUCKY, SC_WEAKNESS, SC_TRIANGLESHOT,
// SC_FATALMENACE (damage and splash), SC_SHADOWFORM (the status, its SP drain and skill_check_shadowform 11547-11581:
// the hit goes to the shadow, called from battle.cpp:7431 and skill.cpp:3158), SC_STRIPACCESSARY, SC_DEADLYINFECT
// (status_change_spread 15392-15434, called from battle_calc_damage battle.cpp:1956-1957 and 1995-1996),
// SC_AUTOSHADOWSPELL (autoshadowspell.cpp; clif_autoshadowspell_list clif.cpp:19782-19815 ZC_SKILL_SELECT_REQUEST,
// clif_parse_SkillSelectMenu 19845-19867 CZ_SKILL_SELECT_RESPONSE, skill_select_menu skill.cpp:13744-13766,
// battle_weapon_attack battle.cpp:7528-7588 the autocast, status_calc_matk status.cpp:7468-7469), the ground skills
// (manhole.cpp, dimensiondoor.cpp, chaospanic.cpp, maelstrom.cpp, bloodylust.cpp, feintbomb.cpp; skill_unitsetting
// 5883 Chaos Panic replaces the element field, skill_unit_onplace 6458-6475 Bloody Lust / Chaos Panic,
// skill_unit_onplace_timer 6996-7035 Man Hole, 7367-7372 Dimension Door, 7513-7517 Chaos Panic, skill_maelstrom_suction
// 11469-11490 with skill_unitsetting 6302-6303 and skill_initunit 11706-11707, skill_unit_onplace 6382, the
// CELL_MAELSTROM cells 11746-11747 / 11816-11817, skill_delunitgroup 11819-11824 Man Hole, skill_unit_timer_sub
// 12325-12332 Feint Bomb going off, unit.cpp:2649-2653 and skill.cpp:8881-8886 the cast checks, status.cpp:2226-2227 and
// battle.cpp:1480 Man Hole's protection, status.cpp:13119-13123 SC__MANHOLE stops walking, 13719-13722 SC_BERSERK of
// Bloody Lust).
// Bloody Lust's SC_BERSERK gets its effects from LordKnightSkills (LK_BERSERK) and its NoChat / NoEquipItem /
// NoUnEquipItem states from status.yml (InventoryOps, MapServer.OnChat).
// Left out: SC__GROOMY sending pets back to their eggs (pets do not carry a SC here);
// a monster turning to the Feint Bomb itself (unit_changetarget with the bomb's skill unit, feintbomb.cpp:34: a skill unit
// is not a Unit here, so the monsters chasing the caster drop it instead). The RC2_GVG / RC2_BATTLEFIELD check of Man Hole
// (status.cpp:2085-2088) needs a target, and Man Hole is a ground skill whose status_check_skilluse calls pass none
// (unit.cpp:2655, skill.cpp:5292), so rathena never reaches it either. Dimension Door warps monsters with mob_warp&8.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Shadow Chaser sc_type values (status.hpp).</summary>
public static class ShadowChaserSc
{
    public const int Reproduce = 446, AutoShadowSpell = 447, ShadowForm = 448, BodyPaint = 449, Invisibility = 450,
        DeadlyInfect = 451, Enervation = 452, Groomy = 453, Ignorance = 454, Laziness = 455, Unlucky = 456, Weakness = 457,
        StripAccessory = 458, Manhole = 459, BloodyLust = 460, FeintBomb = 594, Chaos = 595;
}

public static class ShadowChaserSkills
{
    public const int SC_FATALMENACE = 2284, SC_REPRODUCE = 2285, SC_AUTOSHADOWSPELL = 2286, SC_SHADOWFORM = 2287,
        SC_TRIANGLESHOT = 2288, SC_BODYPAINT = 2289, SC_INVISIBILITY = 2290, SC_DEADLYINFECT = 2291, SC_ENERVATION = 2292,
        SC_GROOMY = 2293, SC_IGNORANCE = 2294, SC_LAZINESS = 2295, SC_UNLUCKY = 2296, SC_WEAKNESS = 2297,
        SC_STRIPACCESSARY = 2298, SC_MANHOLE = 2299, SC_DIMENSIONDOOR = 2300, SC_CHAOSPANIC = 2301, SC_MAELSTROM = 2302,
        SC_BLOODYLUST = 2303, SC_FEINTBOMB = 2304;

    private const int ScBlind = 8, ScSilence = 6, ScPoison = 4; // status.hpp
    private const int SC_CLOAKINGEXCEED = 364, SC_CAMOUFLAGE = 348, SC_NEWMOON = 713, SC_STEALTHFIELD = 357;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Toggle(SC_REPRODUCE));
        add(new Toggle(SC_INVISIBILITY));
        add(new BodyPainting());
        add(new Masquerade(SC_ENERVATION));
        add(new Masquerade(SC_GROOMY));
        add(new Masquerade(SC_IGNORANCE));
        add(new Masquerade(SC_LAZINESS));
        add(new Masquerade(SC_UNLUCKY));
        add(new Masquerade(SC_WEAKNESS));
        add(new TriangleShot());
        add(new FatalMenace());
        add(new ShadowFormSkill());
        add(new StripAccessorySkill());
        add(new StatusSkillImpl(SC_DEADLYINFECT));
        add(new AutoShadowSpellSkill());
        add(new GroundSkill(SC_MANHOLE));
        add(new GroundSkill(SC_DIMENSIONDOOR));
        add(new GroundSkill(SC_CHAOSPANIC));
        add(new GroundSkill(SC_MAELSTROM));
        add(new GroundSkill(SC_BLOODYLUST));
        add(new FeintBomb());
    }

    private static bool IsBoss(Unit u) => u is Mob { Data.Class: RoServer.Core.Data.MobClass.Boss };

    /// <summary>reproduce.cpp / invisibility.cpp: start the status, or end it when it runs (no requirement then).</summary>
    public sealed class Toggle(int skillId) : SkillImpl(skillId)
    {
        private bool _ended;
        public override bool SkipConsume(Unit src) { var r = _ended; _ended = false; return r; }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            if (target.Sc.Has(type))
            {
                var ended = StatusChange.End(map, target, type);
                if (ended) UnitSkill.NoDamage(map, src, target, SkillId, -1, true);
                else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                _ended = true;
                return;
            }
            if (StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, -1, true);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, SkillFail.Level);
        }
    }

    /// <summary>bodypainting.cpp: reveal hidden enemies around and start the ASPD / blind statuses on everyone hit.</summary>
    public sealed class BodyPainting() : SkillImpl(SC_BODYPAINT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var tsc = target.Sc;
                if (StatusChange.IsHiding(target) || tsc.Has(SC_CAMOUFLAGE) || tsc.Has(SC_STEALTHFIELD))
                {
                    StatusChange.End(map, target, Sc.Hiding);
                    StatusChange.End(map, target, Sc.Cloaking);
                    StatusChange.End(map, target, SC_CLOAKINGEXCEED);
                    StatusChange.End(map, target, SC_CAMOUFLAGE);
                    StatusChange.End(map, target, SC_NEWMOON);
                    if (tsc.Get(ShadowChaserSc.ShadowForm) is { } sf && map.Random.Next(100) < 100 - sf.Val1 * 10)
                        StatusChange.End(map, target, ShadowChaserSc.ShadowForm);
                }
                                StatusChange.ScStart1(map, src, target, ShadowChaserSc.BodyPaint, 100, lv, UnitSkill.Time(map, SkillId, lv));
                StatusChange.ScStart1(map, src, target, ScBlind, 53 + 2 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, 0);
            var sk = map.Data!.Skills.Get(SkillId)!;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, sk.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f), hidden: true);
        }
    }

    /// <summary>The six Masquerades (masquerade*.cpp): the same chance formula, then the skill's status.</summary>
    public sealed class Masquerade(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            var sd = src as Player;
            if (target.Sc.Has(type))
            {
                if (sd != null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (IsBoss(target)) return;
            var rate = Rate(map, src, target, lv);
            var ok = StatusChange.ScStart1(map, src, target, type, rate, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, 0, ok);
            if (SkillId != SC_IGNORANCE) return;
            if (!ok)
            {
                if (sd != null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            // masqueradeignorance.cpp: the target loses 100 x level SP (a monster: its level) and the caster gains half
            var sp = target is Mob mob ? mob.Level : 100 * lv;
            if (target is not Mob) SkillHelpers.Heal(map, target, 0, -sp);
            SkillHelpers.Heal(map, src, 0, sp / 2);
        }

        /// <summary>The shared chance in percent, capped to [lv + DEX / 20, 100].</summary>
        public static int Rate(MapInstance map, Unit src, Unit target, int lv)
        {
            var s = Combat.Side(src);
            var t = Combat.Side(target);
            var rnd = map.Random;
            int RndValue(int min, int max) => max <= min ? min : min + rnd.Next(max - min + 1);
            var jobLv = src is Player sd ? sd.Character.JobLevel : 50;
            var weight = target is Player tsd && tsd.Status.MaxWeight > 0
                ? (tsd.Status.MaxWeight / 10 - tsd.Status.Weight / 10) / 100 : 0;
            var rate = s.Level / 10 + RndValue(s.Status.Dex / 12, s.Status.Dex / 4) + jobLv + 10 * lv
                - (t.Level / 10 + RndValue(t.Status.Agi / 6, t.Status.Agi / 3) + t.Status.Luk / 10 + weight);
            var min = lv + s.Status.Dex / 20;
            return Math.Min(Math.Max(rate, min), 100);
        }
    }

    /// <summary>triangleshot.cpp: ATK [(Skill Level x 230 + 3 x AGI) x Caster Base Level / 100] %.</summary>
    public sealed class TriangleShot() : WeaponSkillImpl(SC_TRIANGLESHOT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 230 * lv + 3 * src.Status.Agi;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>fatalmenace.cpp: hit everything around the target; one more hit with a dagger.</summary>
    public sealed class FatalMenace() : WeaponSkillImpl(SC_FATALMENACE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit is Player && src.Status.WeaponType1 == WDagger) d.Div++;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 120 * lv + src.Status.Agi;
            if (src.Unit?.Sc.Has(AbyssChaserSc.AbyssDagger) == true) ratio += 30 * lv; // fatalmenace.cpp:46-48
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate)
        {
            if (lv < 6) hitRate -= 35 - 5 * lv;
            else if (lv > 6) hitRate += 5 * lv - 30;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                base.CastEndDamageId(map, src, target, lv, tick, flag);
                return;
            }
            var sk = map.Data!.Skills.Get(SkillId)!;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, sk.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, -30000 /* DMGVAL_IGNORE */, 1, SkillId, lv, DamageType.Single);
        }
    }

    /// <summary>shadowform.cpp: the caster's status points at a party member who takes the hits (val2).</summary>
    public sealed class ShadowFormSkill() : SkillImpl(SC_SHADOWFORM)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (target is Player dst && dst != src && !ShadowFormTargets.ContainsKey(dst.Id))
            {
                if (StatusChange.ScStart4(map, src, src, ShadowChaserSc.ShadowForm, 100, lv, target.Id, 4 + lv, 0, UnitSkill.Time(map, SkillId, lv)))
                {
                    ShadowFormTargets[dst.Id] = src.Id;
                    UnitSkill.NoDamage(map, src, target, SkillId, lv);
                }
            }
            else UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>map_session_data::shadowform_id: who carries a Shadow Form on this player.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, int> ShadowFormTargets = new();

    /// <summary>
    /// map_moveblock's "Shadow Form Target Moving" (map.cpp:573-580): when the player a Shadow Form points at moves and its
    /// caster is gone or more than 10 cells away (check_distance_bl), the caster's SC__SHADOWFORM ends and the player's
    /// shadowform_id is cleared. The caster is looked up on this map only (rathena's map_id2bl is global and would compare
    /// cells on two maps); one on another map counts as gone.
    /// </summary>
    public static void TargetMoved(MapInstance map, Player target)
    {
        if (!ShadowFormTargets.TryGetValue(target.Id, out var casterId)) return;
        var caster = map.Find(casterId);
        if (caster is not null && Combat.CheckDistance(target, caster, 10)) return;
        if (caster is not null) StatusChange.End(map, caster, ShadowChaserSc.ShadowForm);
        ShadowFormTargets.TryRemove(target.Id, out _);
    }

    /// <summary>map_moveblock's "Shadow Form Caster Moving" (map.cpp:598-603): the caster's SC__SHADOWFORM ends when its
    /// target (val2) is gone or more than 10 cells away.</summary>
    public static void CasterMoved(MapInstance map, Unit caster)
    {
        if (caster.Sc.Get(ShadowChaserSc.ShadowForm) is not { } sce) return;
        if (map.Find(sce.Val2) is { } target && Combat.CheckDistance(caster, target, 10)) return;
        StatusChange.End(map, caster, ShadowChaserSc.ShadowForm);
    }

    /// <summary>stripaccessory.cpp with skill_strip_equip: (12 + 2 x level) % for the skill's duration.</summary>
    public sealed class StripAccessorySkill() : SkillImpl(SC_STRIPACCESSARY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var ok = map.Random.Next(100) < 12 + 2 * lv
                && StatusChange.ScStart1(map, src, target, ShadowChaserSc.StripAccessory, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
            if (!ok && src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    // ---- Reproduce's copy slot (sd->reproduceskill_idx) ----

    public const string ReproduceSkillVar = "REPRODUCE_SKILL", ReproduceSkillLvVar = "REPRODUCE_SKILL_LV"; // skill.hpp:2915-2917

    /// <summary>The reproduced skill's level as pc_checkskill sees it (capped by SC_REPRODUCE on load), 0 when it is not the copy.</summary>
    public static int ReproduceLevel(Player sd, int skillId)
    {
        var st = sd.SkillState;
        if (st.ReproduceSkillId == 0 || st.ReproduceSkillId != skillId) return 0;
        return sd.Skills.GetValueOrDefault(SC_REPRODUCE) <= 0 ? 0 : st.ReproduceSkillLv;
    }

    /// <summary>pc.cpp:2417-2427: read the copy from REPRODUCE_SKILL / REPRODUCE_SKILL_LV, capped by the SC_REPRODUCE level.</summary>
    public static void LoadReproduce(Player sd, Items.ICharVariables? vars)
    {
        var st = sd.SkillState;
        if (st.ReproduceLoaded || vars is null || !vars.IsLoaded(sd.CharId)) return;
        st.ReproduceLoaded = true;
        var i = sd.Skills.GetValueOrDefault(SC_REPRODUCE);
        if (i <= 0) return;
        st.ReproduceSkillId = (int)vars.GetNum(sd.CharId, ReproduceSkillVar);
        st.ReproduceSkillLv = Math.Min((int)vars.GetNum(sd.CharId, ReproduceSkillLvVar), i);
    }

    /// <summary>pc_skill_plagiarism_reset(sd, 2) followed by the new copy (skillId 0 = only the reset).</summary>
    public static void SetReproduce(MapInstance? map, Player sd, int skillId, int lv)
    {
        var st = sd.SkillState;
        st.ReproduceSkillId = skillId;
        st.ReproduceSkillLv = skillId == 0 ? 0 : lv;
        st.ReproduceLoaded = true;
        var vars = map?.World?.CharVariables;
        vars?.SetNum(sd.CharId, ReproduceSkillVar, st.ReproduceSkillId);
        vars?.SetNum(sd.CharId, ReproduceSkillLvVar, st.ReproduceSkillLv);
        if (map?.Data is { } data)
        {
            SkillTree.Calc(sd, data);
            SkillTree.SendList(sd, data);
        }
    }

    // ---- Auto Shadow Spell ----

    /// <summary>autoshadowspell.cpp: SC_STOP keeps the level, then the list of copied skills that allow it.</summary>
    /// <summary>skill_check_condition_castbegin (skill.cpp:8874-8880): no Manhole or Dimension Door inside a Magnetic Field.</summary>
    public static bool CheckCastBegin(Player p, SkillData s)
    {
        if (s.Id is not (SC_MANHOLE or SC_DIMENSIONDOOR) || !p.Sc.Has(MechanicSc.MagneticField)) return true;
        UnitSkill.Fail(p, s.Id);
        return false;
    }

    public sealed class AutoShadowSpellSkill() : SkillImpl(SC_AUTOSHADOWSPELL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var st = sd.SkillState;
            if (st.ReproduceSkillId != 0 || st.CloneSkillId != 0)
            {
                StatusChange.ScStart1(map, src, src, Sc.Stop, 100, lv, StatusChange.Infinite);
                SendList(map, sd);
                UnitSkill.NoDamage(map, src, target, SkillId, 1);
            }
            else UnitSkill.Fail(sd, SkillId, (SkillFail)21); // USESKILL_FAIL_IMITATION_SKILL_NONE
        }
    }

    /// <summary>The copied skills (Plagiarism and Reproduce slots) that are IsAutoShadowSpell.</summary>
    public static List<int> CopiedAutoShadowSkills(Player sd, GameData data)
    {
        var list = new List<int>();
        var st = sd.SkillState;
        foreach (var id in new[] { st.CloneSkillId, st.ReproduceSkillId })
            if (id > 0 && SkillTree.Check(sd, id) > 0 && data.Skills.Get(id) is { } s && s.Inf2.Contains("IsAutoShadowSpell") && !list.Contains(id))
                list.Add(id);
        return list;
    }

    /// <summary>clif_autoshadowspell_list: ZC_SKILL_SELECT_REQUEST, or the fail when nothing can be picked.</summary>
    public static void SendList(MapInstance map, Player sd)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId == SC_AUTOSHADOWSPELL) return;
        var ids = CopiedAutoShadowSkills(sd, map.Data!);
        if (ids.Count > 0)
        {
            var pkt = new RoServer.Protocol.ZcSkillSelectRequest { Flag = 1 }; // WHY_SC_AUTOSHADOWSPELL
            foreach (var id in ids) pkt.Skills.Add(new RoServer.Protocol.ZcSkillSelectRequestSub { SkillId = (ushort)id });
            sd.Send(pkt);
            st.MenuSkillId = SC_AUTOSHADOWSPELL;
            st.MenuSkillVal = ids.Count;
        }
        else
        {
            StatusChange.End(map, sd, Sc.Stop);
            UnitSkill.Fail(sd, SC_AUTOSHADOWSPELL, (SkillFail)21); // USESKILL_FAIL_IMITATION_SKILL_NONE
        }
    }

    /// <summary>clif_parse_SkillSelectMenu: SA_AUTOSPELL answers go to Sage's handler, SC_AUTOSHADOWSPELL to skill_select_menu.</summary>
    public static void SkillSelectMenu(MapInstance map, Player sd, int skillId)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId == SkillIds.SA_AUTOSPELL)
        {
            SageSkills.SelectAutoSpell(map, sd, skillId); // clears the menu itself
            return;
        }
        if (st.MenuSkillId != SC_AUTOSHADOWSPELL) return;
        if (Items.Trade.IsTrading(sd))
        {
            UnitSkill.Fail(sd, sd.Cast.SkillId);
            st.MenuSkillId = st.MenuSkillVal = 0;
            return;
        }
        SelectMenu(map, sd, skillId);
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
    }

    /// <summary>skill_select_menu (skill.cpp:13744-13766): the copied skill autocast on normal attacks.</summary>
    public static void SelectMenu(MapInstance map, Player sd, int skillId)
    {
        var aslvl = 0;
        if (sd.Sc.Get(Sc.Stop) is { } stop)
        {
            aslvl = stop.Val1;
            StatusChange.End(map, sd, Sc.Stop);
        }
        var data = map.Data!;
        if (skillId <= 0 || data.Skills.Get(skillId) is not { } s) return;
        var copyLv = Math.Max(RogueSkills.CloneLevel(sd, skillId), ReproduceLevel(sd, skillId));
        if (!s.Inf2.Contains("IsAutoShadowSpell") || copyLv <= 0)
        {
            UnitSkill.Fail(sd, SC_AUTOSHADOWSPELL);
            return;
        }
        var lv = Math.Min((aslvl + 5) / 2, copyLv); // the level the skill will be autocast at
        var prob = aslvl >= 10 ? 15 : 30 - 2 * aslvl; // level 10 was raised to 15
        StatusChange.ScStart4(map, sd, sd, ShadowChaserSc.AutoShadowSpell, 100, skillId, lv, prob, aslvl * 5,
            UnitSkill.Time(map, SC_AUTOSHADOWSPELL, aslvl));
    }

    /// <summary>battle_weapon_attack (battle.cpp:7528-7588): a weapon hit may cast the copied skill.</summary>
    public static void AutoShadowSpellOnAttack(MapInstance map, Unit src, Unit target, int wdFlag, long tick)
    {
        if (src is not Player sd || (wdFlag & BfWeapon) == 0 || sd.Sc.Get(ShadowChaserSc.AutoShadowSpell) is not { } sce) return;
        if (map.Random.Next(100) >= sce.Val3) return;
        var rSkill = sce.Val1;
        var data = map.Data!;
        if (rSkill <= 0 || data.Skills.Get(rSkill) is not { } s) return;
        if (RogueSkills.CloneLevel(sd, rSkill) <= 0 && ReproduceLevel(sd, rSkill) <= 0) return;
        if (rSkill is 156 /* AL_HOLYLIGHT */ or SkillIds.PR_MAGNUS) return;
        var rLv = sce.Val2;
        var type = UnitSkill.CastTypeOf(s);
        if (type == CastType.Ground)
        {
            var bc = data.Battle;
            var ok = !((bc.Get("skill_reiteration", 0) & 1) == 0 && s.UnitFlag.Contains("NoReiteration"))
                && !((bc.Get("skill_nofootset", 1) & 1) != 0 && s.UnitFlag.Contains("NoFootSet"));
            if (!ok)
            {
                UnitSkill.Fail(sd, rSkill);
                return;
            }
        }
        UnitSkill.Consume(map, sd, s, rLv, 1); // skill_consume_requirement(sd, r_skill, r_lv, 3): the items go with the cast
        switch (type)
        {
            case CastType.Ground: UnitSkill.CastEndPos2(map, src, target.X, target.Y, rSkill, rLv, tick, 0); break;
            case CastType.NoDamage: UnitSkill.CastEndNoDamageId(map, src, target, rSkill, rLv, tick, 0); break;
            case CastType.Damage: UnitSkill.CastEndDamageId(map, src, target, rSkill, rLv, tick, 0); break;
        }
        var delay = UnitSkill.DelayFix(data, src, s, rLv);
        src.CanActTick = Math.Max(tick + delay, src.CanActTick);
        StatusChange.Icon(map, sd, Efst.PostDelay, true, delay, 0, 0, 0);
    }

    /// <summary>status_calc_matk: SC__AUTOSHADOWSPELL adds val4 (status.cpp:7468-7469).</summary>
    public static int Matk(StatusChanges sc) => sc.Get(ShadowChaserSc.AutoShadowSpell)?.Val4 ?? 0;

    // ---- Shadow Form and Deadly Infect ----

    /// <summary>skill_check_shadowform (skill.cpp:11547-11581): the hit goes to the shadow; true when it did.</summary>
    public static bool CheckShadowForm(MapInstance map, Unit bl, long damage, int hit)
    {
        if (damage == 0 || bl.Sc.Get(ShadowChaserSc.ShadowForm) is not { } sce) return false;
        var shadow = map.Find(sce.Val2);
        if (shadow is null || shadow.Map != bl.Map)
        {
            StatusChange.End(map, bl, ShadowChaserSc.ShadowForm);
            return false;
        }
        if (shadow.IsDead || !SkillAttack.CheckTarget(bl, shadow, SkillFlag.BctEnemy))
        {
            StatusChange.End(map, bl, ShadowChaserSc.ShadowForm); // Ended clears shadowform_id
            return false;
        }
        var tick = map.Now;
        Combat.ClifDamage(map, shadow, shadow, tick, 500, 500, damage, hit, hit > 1 ? DamageType.MultiHit : DamageType.Normal, 0, false);
        Combat.StatusDamage(map, bl, shadow, damage, 500);
        if (bl.Sc.Get(ShadowChaserSc.ShadowForm) is { } still && --still.Val3 <= 0) StatusChange.End(map, bl, ShadowChaserSc.ShadowForm);
        return true;
    }

    /// <summary>battle_calc_damage (battle.cpp:1956-1957, 1995-1996): SC__DEADLYINFECT spreads the statuses on a melee hit.</summary>
    public static void DeadlyInfect(Unit src, Unit target, long damage, int flag, IBattleRandom rnd)
    {
        if (damage <= 0 || (flag & (BfShort | BfMagic)) != BfShort || src.Map is not { } map || target.Map != map) return;
        if (target.Sc.Get(ShadowChaserSc.DeadlyInfect) is { } t && rnd.Next(100) < 30 + 10 * t.Val1) Spread(map, target, src);
        if (src.Sc.Get(ShadowChaserSc.DeadlyInfect) is { } s && rnd.Next(100) < 30 + 10 * s.Val1) Spread(map, src, target);
    }

    /// <summary>status_change_spread (status.cpp:15392-15434): copy the SpreadEffect statuses of src to bl.</summary>
    public static bool Spread(MapInstance map, Unit src, Unit bl)
    {
        static bool Immune(Unit u) => u is Mob m && (m.Mode & RoServer.Core.Data.MobMode.StatusImmune) != 0;
        if (Immune(src) || Immune(bl) || src.Sc.Empty) return false;
        var db = map.Data!.StatusChanges;
        var now = map.Now;
        var spread = false;
        foreach (var e in src.Sc.All.ToList())
        {
            if (db.Get(e.Type) is not { } sd || !sd.Flags.Contains("SpreadEffect")) continue;
            long tick;
            if (e.EndTick == StatusChange.Infinite) tick = StatusChange.Infinite;
            else
            {
                // rathena: time to the next timer call plus val4 (the time left after it on interval statuses); the
                // entry here keeps its end time, which is that sum
                tick = e.EndTick - now;
                if (tick < 0) continue;
            }
            StatusChange.Start(map, src, bl, e.Type, 10000, e.Val1, e.Val2, e.Val3, e.Val4, tick,
                ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
            spread = true;
        }
        return spread;
    }

    // ---- Groomy ----

    /// <summary>status.cpp:11993-12002: Masquerade - Gloomy takes the mount, falcon, wolf, pet and homunculus away.</summary>
    private static void Unmount(MapInstance map, Player sd)
    {
        var data = map.Data!;
        var opt = sd.Character.Option;
        if ((opt & UnitOption.OptionRiding) != 0) ScriptUnits.SetOption(sd, data, sd.Character.Option & ~UnitOption.OptionRiding);
        if ((opt & UnitOption.OptionDragon) != 0) ScriptUnits.SetOption(sd, data, sd.Character.Option & ~UnitOption.OptionDragon);
        if ((opt & UnitOption.OptionWug) != 0) ScriptUnits.SetOption(sd, data, sd.Character.Option & ~UnitOption.OptionWug);
        if ((opt & UnitOption.OptionWugRider) != 0) ScriptUnits.SetOption(sd, data, sd.Character.Option & ~UnitOption.OptionWugRider);
        if ((opt & UnitOption.OptionFalcon) != 0) ScriptUnits.SetOption(sd, data, sd.Character.Option & ~UnitOption.OptionFalcon);
        if (PetOwnerState.Of(sd).Pet is { } pd) PetPort.ReturnEgg(map, sd, pd, data);
        if (sd.Homun is { IsActive: true }) HomunculusPort.Vaporize(map, sd, HomState.Active, data);
    }

    // ---- ground skills ----

    /// <summary>manhole.cpp, dimensiondoor.cpp, chaospanic.cpp, maelstrom.cpp, bloodylust.cpp: place the unit.</summary>
    public sealed class GroundSkill(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        /// <summary>unit.cpp:2649-2653: none of SC_MANHOLE .. SC_FEINTBOMB can be put on a Maelstrom.</summary>
        public override bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv)
        {
            if (!map.Cells.HasCell(x, y, Data.MapCells.CellMaelstrom)) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }
    }

    [ThreadStatic] private static bool _feintNoConsume;

    /// <summary>feintbomb.cpp: a bomb on the caster's cell, the caster jumps back and hides; the bomb goes off when it expires.</summary>
    public sealed class FeintBomb() : WeaponSkillImpl(SC_FEINTBOMB)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var jobLv = src.Unit is Player sd ? sd.Character.JobLevel / 10 : 1;
            ratio += -100 + (lv + 1) * src.Status.Dex / 2 * jobLv;
            RangerSkills.LvlDmod(src, ref ratio, 120);
        }

        /// <summary>skill_check_condition_castbegin (skill.cpp:8881-8886): not on Land Protector or Maelstrom.</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (!map.Cells.HasCell(p.X, p.Y, Data.MapCells.CellLandProtector) && !map.Cells.HasCell(p.X, p.Y, Data.MapCells.CellMaelstrom)) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        /// <summary>skill_castend_nodamage_id's default (skill.cpp:4443-4445): a self skill with a unit is ground placed.</summary>
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src != target) return;
            UnitSkill.CastEndPos2(map, src, src.X, src.Y, SkillId, lv, tick, 0);
            _feintNoConsume = true; // castend_pos2 took the requirement already
        }

        public override bool SkipConsume(Unit src) { var r = _feintNoConsume; _feintNoConsume = false; return r; }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var g = SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
            if (g is null)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                _feintNoConsume = true; // SKILL_NOCONSUME_REQ
                return;
            }
            // unit_changetarget: monsters chasing the caster lose it (a skill unit cannot be a monster's target here)
            foreach (var m in map.UnitsInRange(src.X, src.Y, 14, others: false).OfType<Mob>().Where(m => m.TargetId == src.Id && Combat.CheckDistance(m, src, 14)).ToList())
                MobAi.UnlockTarget(map, m, tick);
            var sk = map.Data!.Skills.Get(SkillId)!;
            Knockback.Blown(map, src, src, sk.GetBlewCount(lv), (int)src.Dir, BlownFlag.IgnoreNoKnockback);
            UnitSkill.NoDamage(map, src, src, SkillId, lv, false);
            StatusChange.ScStart1(map, src, src, sk.Sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>skill_unit_onplace / onplace_timer for the Shadow Chaser units. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        var data = map.Data!;
        switch (g.SkillId)
        {
            case SC_MANHOLE: // skill.cpp:6996-7035 (onplace_timer, with Ankle Snare)
            {
                if (g.Val2 != 0 || bl.Id == g.SrcId || !SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!)) || !hit()) return true;
                long sec = UnitSkill.Time2(map, g.SkillId, g.SkillLv);
                if (StatusChange.Start(map, ss, bl, ShadowChaserSc.Manhole, 10000, g.SkillLv, g.GroupId, 0, 0, sec, ScStart.NoRateDef))
                {
                    if (bl.Sc.Get(ShadowChaserSc.Manhole) is { } e && e.EndTick != StatusChange.Infinite) sec = Math.Max(0, e.EndTick - tick);
                    if (bl is Player || !(bl is Mob m && (m.Mode & RoServer.Core.Data.MobMode.KnockbackImmune) != 0))
                    {
                        Knockback.MovePos(map, bl, u.X, u.Y, false, false);
                        Combat.FixPos(map, bl);
                    }
                    g.Val2 = bl.Id;
                }
                else sec = 3000; // couldn't trap it?
                g.Limit = tick - g.Tick + sec;
                g.Interval = -1;
                u.Range = 0;
                return true;
            }
            case SC_DIMENSIONDOOR: // skill.cpp:7367-7372
                if (!hit()) return true;
                if (bl is Player tsd && map.World is { } world && !(world.MapFlags.On(map.Name, MapFlags.NoTeleport)))
                    Items.ItemUse.RandomWarp(world, map, tsd);
                else if (bl is Mob md && (data.Battle.Get("mob_warp", 0) & 8) != 0)
                    MobSkills.UnitWarp(map, md, -1, -1); // unit_warp(bl, -1, -1, -1, CLR_TELEPORT)
                return true;
            case SC_CHAOSPANIC: // skill.cpp:6472-6475 (onplace), 7513-7517 (onplace_timer)
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!)) || !hit()) return true;
                if (bl.Sc.Has(Sc.Confusion)) return true;
                StatusChange.Start(map, ss, bl, Sc.Confusion, 3500 + g.SkillLv * 1500, g.SkillLv, 0, 0, 1, UnitSkill.Time2(map, g.SkillId, g.SkillLv),
                    ScStart.NoAvoid | ScStart.NoRateDef | ScStart.NoTickDef);
                return true;
            case SC_MAELSTROM: // Interval -1: no onplace effect, it only takes the skills put on it
                return true;
            case SC_BLOODYLUST: // skill.cpp:6458-6464
            {
                if (g.SrcId == bl.Id || bl is not Player) return true; // NoMob; does not affect the caster
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(data.Skills.Get(g.SkillId)!))) return true;
                var type = data.Skills.Get(g.SkillId)!.Sc; // SC_BERSERK
                if (bl.Sc.Has(type)) return true;
                var left = g.Limit - (tick - g.Tick);
                // "Dirty fix to add extra time to Bloody Lust so it doesn't end before Berserk"
                if (StatusChange.ScStart4(map, ss, bl, type, 100, g.SkillLv, 0, ShadowChaserSc.BloodyLust, 0, left))
                    StatusChange.ScStart1(map, ss, bl, ShadowChaserSc.BloodyLust, 100, g.SkillLv, left + 100);
                return true;
            }
            case SC_FEINTBOMB: // goes off when it expires (OnExpire)
                return true;
        }
        return false;
    }

    /// <summary>skill_unit_onplace (skill.cpp:6380-6383): units do nothing to a unit standing on a Maelstrom cell.</summary>
    public static bool OnMaelstrom(MapInstance map, Unit bl) => map.Cells.HasCell(bl.X, bl.Y, Data.MapCells.CellMaelstrom);

    /// <summary>skill_unitsetting / skill_initunit (skill.cpp:6302-6303, 11706-11707): a unit cell on a Maelstrom is not
    /// made, and the Maelstrom's caster gets SP for a player's skill. True = skip this cell.</summary>
    public static bool AbsorbCell(MapInstance map, Unit src, Data.SkillData sk, int lv, int x, int y)
    {
        if (!map.Cells.HasCell(x, y, Data.MapCells.CellMaelstrom)) return false;
        if (src is Player && !sk.Inf2.Contains("IsTrap"))
            foreach (var g in SkillUnits.Groups(map).Where(g => g.SkillId == SC_MAELSTROM && g.Units.Any(c => c.Alive && c.X == x && c.Y == y)).ToList())
                if (map.Find(g.SrcId) is { } owner)
                {
                    var sp = g.SkillLv * lv;
                    if (owner is Player osd) sp += osd.Character.JobLevel / 5;
                    SkillHelpers.Heal(map, owner, 0, sp / 2);
                }
        return true;
    }

    /// <summary>skill_unitsetting's third-job cases before placing: Chaos Panic replaces the caster's element field (skill.cpp:5879-5903).</summary>
    public static void BeforePlace(MapInstance map, Unit src, int skillId)
    {
        if (skillId != SC_CHAOSPANIC) return;
        foreach (var old in SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && (SageSkills.IsElementField(g.SkillId) || g.SkillId == SC_CHAOSPANIC)).ToList())
            SkillUnits.DelGroup(map, old); // skill_clear_group(src, 1)
    }

    /// <summary>skill_unitsetting after the units are made: Maelstrom marks its cells (skill.cpp:11746-11747).</summary>
    public static void AfterPlace(MapInstance map, SkillUnitGroup g)
    {
        if (g.SkillId != SC_MAELSTROM) return;
        foreach (var c in g.Units) map.Cells.SetCell(c.X, c.Y, Data.MapCells.CellMaelstrom, true);
    }

    /// <summary>skill_delunitgroup / skill_delunit: Maelstrom's cells (11816-11817) and Man Hole's trapped unit (11819-11824).</summary>
    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        if (g.SkillId == SC_MAELSTROM)
            foreach (var c in g.Units) map.Cells.SetCell(c.X, c.Y, Data.MapCells.CellMaelstrom, false);
        else if (g.SkillId == SC_MANHOLE && g.Val2 != 0 && map.Find(g.Val2)?.Sc.Get(ShadowChaserSc.Manhole) is { } e)
            e.Val4 = 0; // removing the unit does not remove the status (official info)
    }

    /// <summary>skill_unit_timer_sub (skill.cpp:12325-12332): Feint Bomb hits everything in its range when it expires.</summary>
    public static void OnExpire(MapInstance map, SkillUnitGroup g, long tick)
    {
        if (g.SkillId != SC_FEINTBOMB || map.Find(g.SrcId) is not { } src) return;
        var f = SkillFlag.BctEnemy | SkillFlag.Animation | 5;
        foreach (var u in g.Units.Where(u => u.Alive).ToList())
            foreach (var bl in map.UnitsInRange(u.X, u.Y, u.Range).Where(b => !b.IsDead && b is Player or Mob or Companion && u.Covers(b.X, b.Y)).ToList())
                if (SkillAttack.CheckTarget(src, bl, f)) UnitSkill.CastEndDamageId(map, src, bl, g.SkillId, g.SkillLv, tick, f);
    }

    /// <summary>battle_status_block_damage (battle.cpp:1480): nothing hits a unit in a Man Hole.</summary>
    public static bool BlockDamage(Unit target) => target.Sc.Has(ShadowChaserSc.Manhole);

    /// <summary>status_change_end of SC_BERSERK from Bloody Lust (status.cpp:13719-13722): full HP back, the mark goes.</summary>
    public static void BerserkEnded(MapInstance map, Unit bl)
    {
        if (!bl.Sc.Has(ShadowChaserSc.BloodyLust)) return;
        if (Combat.Hp(bl) > 200) SkillHelpers.Heal(map, bl, Combat.StatusOf(bl).MaxHp, 0, 1); // status_percent_heal: flag 1
        StatusChange.End(map, bl, ShadowChaserSc.BloodyLust);
    }

    // ---- status change hooks ----

    /// <summary>status_change_start 10516-10533: a player loses both accessories, or the strip fails without one.</summary>
    public static bool? Check(MapInstance map, Unit bl, int type, ScStart flag)
    {
        if (type != ShadowChaserSc.StripAccessory || bl is not Player sd || (flag & ScStart.Loaded) != 0) return null;
        var data = map.Data!;
        var unstrip = sd.Status.Bonus.UnstripableEquip;
        Items.InventoryItem? last = null;
        foreach (var pos in new[] { Data.EquipPos.AccL, Data.EquipPos.AccR })
        {
            if ((unstrip & (int)pos) != 0) continue;
            var it = sd.EquippedAt(pos);
            last = it;
            if (it != null && data.Items.Get(it.NameId)?.Type == Data.ItemType.Armor) Items.InventoryOps.Unequip(sd, data, it);
        }
        return last == null ? false : null; // rathena checks the last slot it looked at (i < 0)
    }

    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3,
        ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case ShadowChaserSc.ShadowForm:
                val4 = (int)(tick / 1000);
                tickTime = 1000;
                break;
            case ShadowChaserSc.Reproduce:
                tickTime = 1000; // SC__REPRODUCE drains 1 SP a second (status.cpp:14657-14661)
                break;
            case ShadowChaserSc.StripAccessory:
                if (bl is not Player) val2 = 20;
                break;
            case ShadowChaserSc.Invisibility:
                val2 = 50 - 10 * val1; // ASPD
                val3 = 20 * val1; // CRITICAL
                val4 = (int)(tick / 1000);
                tick = -1; // INFINITE_TICK: the duration sent to the client is infinite
                tickTime = 1000;
                break;
            case ShadowChaserSc.Enervation:
                val2 = 20 + 10 * val1; // ATK reduction
                if (bl is Player sd && sd.SkillState.SpiritBall > 0) SpiritBalls.Del(map, sd, sd.SkillState.SpiritBall);
                break;
            case ShadowChaserSc.Groomy:
                val2 = 20 + 10 * val1; // ASPD
                val3 = 20 * val1; // HIT
                if (bl is Player gsd) Unmount(map, gsd); // status.cpp:11998-12004 (pc_setriding / pc_setmadogear / dragon / wug)
                break;
            case ShadowChaserSc.Laziness:
                val2 = 10 + 10 * val1; // cast increase
                val3 = 10 * val1; // flee reduction
                break;
            case ShadowChaserSc.Unlucky:
            {
                var eff = map.Random.Next(3) switch { 1 => ScBlind, 2 => ScSilence, _ => ScPoison };
                val2 = 10 * val1; // crit and perfect dodge reduction
                StatusChange.Start(map, src, bl, eff, 10000, val1, 0, eff == ScPoison ? src?.Id ?? 0 : 0, 0, tick,
                    ScStart.NoTickDef | ScStart.NoRateDef);
                break;
            }
            case ShadowChaserSc.Weakness:
                val2 = 10 * val1;
                StatusChange.ScStart1(map, src, bl, StripSc.StripWeapon, 100, val1, tick);
                StatusChange.ScStart1(map, src, bl, StripSc.StripShield, 100, val1, tick);
                break;
        }
    }

    public static void Ended(Unit bl, StatusChangeEntry e)
    {
        if (e.Type == ShadowChaserSc.ShadowForm) ShadowFormTargets.TryRemove(e.Val2, out _);
        if (e.Type == ScBerserk && bl.Map is { } map) BerserkEnded(map, bl); // status.cpp:13719-13722
    }

    /// <summary>status_change_timer 14657-14676: the per-second SP drains.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case ShadowChaserSc.Reproduce:
                return StatusChange.Charge(map, bl, 0, 1) ? 1000 : 0;
            case ShadowChaserSc.ShadowForm:
                return --e.Val4 >= 0 && StatusChange.Charge(map, bl, 0, 11 - e.Val1) ? 1000 : 0;
            case ShadowChaserSc.Invisibility:
                return StatusChange.Charge(map, bl, 0, (12 - 2 * e.Val1) * Combat.StatusOf(bl).MaxSp / 100) ? 1000 : 0;
            default:
                return null;
        }
    }

    // ---- status calc ----

    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ShadowChaserSc.StripAccessory) is { } sa)
        {
            s.Int -= s.Int * sa.Val2 / 100;
            s.Dex -= s.Dex * sa.Val2 / 100; // val2 is 0 on players (status.cpp:7086-7087, 7143-7144)
            s.Luk -= s.Luk * sa.Val2 / 100;
        }
    }

    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ShadowChaserSc.Groomy) is { } g) s.Hit -= s.Hit * g.Val3 / 100;
        if (sc.Get(ShadowChaserSc.Laziness) is { } l) s.Flee -= s.Flee * l.Val3 / 100;
        if (sc.Get(ShadowChaserSc.Unlucky) is { } u) s.Flee2 -= s.Flee2 * u.Val2 / 100;
    }

    /// <summary>status_calc_batk / watk: SC__ENERVATION takes a percent off.</summary>
    public static int AtkRate(StatusChanges sc) => sc.Get(ShadowChaserSc.Enervation)?.Val2 ?? 0;

    public static int Critical(StatusChanges sc) =>
        (sc.Get(ShadowChaserSc.Invisibility)?.Val3 ?? 0) * 10 - (sc.Get(ShadowChaserSc.Unlucky)?.Val2 ?? 0);

    public static int AspdBonus(StatusChanges sc) =>
        -5 * (sc.Get(ShadowChaserSc.BodyPaint)?.Val1 ?? 0)
        - (sc.Get(ShadowChaserSc.Invisibility)?.Val2 ?? 0)
        - (sc.Get(ShadowChaserSc.Groomy)?.Val2 ?? 0);

    public static int MaxHpRate(StatusChanges sc) => -(sc.Get(ShadowChaserSc.Weakness)?.Val2 ?? 0);

    /// <summary>skill_castfix_sc: SC__LAZINESS slows the variable cast (VARCAST_REDUCTION(-val2)).</summary>
    public static int CastReduction(StatusChanges sc) => -(sc.Get(ShadowChaserSc.Laziness)?.Val2 ?? 0);

    /// <summary>skill_get_requirement 9803-9804: SC__LAZINESS doubles the SP and adds 10 a level.</summary>
    public static int AdjustSp(StatusChanges sc, int sp) =>
        sc.Get(ShadowChaserSc.Laziness) is { } l ? sp + sp + l.Val1 * 10 : sp;

    /// <summary>skill_get_requirement 9832-9837: SC__UNLUCKY adds zeny to every skill.</summary>
    public static int AdjustZeny(StatusChanges sc, int zeny) =>
        sc.Get(ShadowChaserSc.Unlucky) is { } u ? zeny + (u.Val1 < 3 ? u.Val1 * 250 : 1000) : zeny;
}
