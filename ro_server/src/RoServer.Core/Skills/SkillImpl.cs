// Per-skill behaviour classes and their registry. Ported from rathena src/map/skills/skill_impl.cpp
// (whole file) and skill_impl.hpp, and the mapping in src/map/skills/skill_factory.cpp (commit 1c33058),
// GPL-3.0. The per-job files (NoviceSkills.cs, SwordmanSkills.cs, ...) hold one class per skill like
// rathena's src/map/skills/<job>/*.cpp; Register() lists them.
using System.Collections.Frozen;
using RoServer.Core.Battle;
using RoServer.Core.Primitives;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>skill.hpp e_skill_display flags and battle.hpp battle_check_target flags used by skills.</summary>
public static class SkillFlag
{
    public const int Level = 0x1000, Animation = 0x2000, Splash = 0x4000, Preamble = 0x8000;
    // e_battle_check_target: the values live in Primitives/BattleFlags.cs; SkillFlag.Bct* stays as the name skill code uses.
    public const int BctSelf = BattleFlags.BctSelf, BctEnemy = BattleFlags.BctEnemy, BctParty = BattleFlags.BctParty,
        BctGuildAlly = BattleFlags.BctGuildAlly, BctNeutral = BattleFlags.BctNeutral, BctSameGuild = BattleFlags.BctSameGuild,
        BctGuild = BattleFlags.BctGuild, BctAll = BattleFlags.BctAll, BctNoEnemy = BattleFlags.BctNoEnemy;
    /// <summary>BCT_WOS: "without self", the caster and its master are never hit (battle.cpp:7889-7890).</summary>
    public const int BctWos = BattleFlags.BctWos;
}

/// <summary>The struct Damage fields SkillImpl::modifyDamageData may change before the damage is rolled.</summary>
public sealed class DamageData
{
    public int Div, Blewcount, Flag, MiscFlag, Amotion, Dmotion;
}

/// <summary>rathena SkillImpl: every hook is a no-op unless the skill overrides it.</summary>
public abstract class SkillImpl(int skillId)
{
    public int SkillId { get; } = skillId;

    public virtual void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) { }
    public virtual void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) { }
    public virtual void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) { }
    public virtual void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) { }
    public virtual void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) { }
    public virtual void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) { }
    /// <summary>modifyDamageData: called right after initialize_weapon_data / the magic and misc initial values.</summary>
    public virtual void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) { }
    /// <summary>applyCounterAdditionalEffects: run by skill_counter_additional_effect after a hit lands (skill.cpp:1738-1740).</summary>
    public virtual void ApplyCounterAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, ref int attackType) { }

    // Hooks for the skill-specific cases of the big switches in unit.cpp / skill.cpp (not SkillImpl virtuals in rathena):
    /// <summary>skill_check_condition_castbegin's per-skill switch. False = fail (the impl sends the message).</summary>
    public virtual bool CheckCastBegin(MapInstance map, Player p, int lv) => true;
    /// <summary>skill_castend_id_check's per-skill switch.</summary>
    public virtual SkillFail? CheckTarget(Unit src, Unit target) => null;
    /// <summary>skill_check_condition_castend's per-skill switch, for every skill (after the item-skill shortcut, before
    /// the ammo and the requirements). False = fail (the impl sends the message).</summary>
    public virtual bool CheckCastEnd(MapInstance map, Player p, int lv) => true;
    /// <summary>skill_check_condition_castend / skill_castend_pos per-skill checks for ground skills.</summary>
    public virtual bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv) => true;
    /// <summary>unit_skilluse_id2's per-skill checks on the target after castbegin. False = fail (the impl sends the message).</summary>
    public virtual bool CheckUseTarget(MapInstance map, Unit src, Unit target, int lv) => true;
    /// <summary>unit_skilluse_id2's per-skill cast time switch.</summary>
    public virtual void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime) { }
    /// <summary>castendPos2 sets SKILL_NOCONSUME_REQ: the items are taken later (Warp Portal takes its gem in skill_castend_map).</summary>
    public virtual bool NoConsumeRequirement => false;
    /// <summary>The same decided after the skill ran (Item Appraisal pays nothing when no list opened).</summary>
    public virtual bool SkipConsume(Unit src) => NoConsumeRequirement;
    /// <summary>
    /// rathena has only the skill_db row and no SkillImpl: skill_castend_pos2 shows the effect, logs "Unknown skill used"
    /// and returns 1 before the ammo / item consumption, with no fail message (skill.cpp:5420-5446).
    /// </summary>
    public virtual bool UnknownInRathena => false;
    /// <summary>castendPos2 sets flag |= 1 so skill_castend_pos2 takes no ammo: the unit group takes it when deleted
    /// (GS_DESPERADO, WM_SEVERE_RAINSTORM; skill.cpp:5455-5458, 12062-12063).</summary>
    public virtual bool AmmoAtGroupDelete => false;
}

/// <summary>StatusSkillImpl: start the skill's status change on the target (or end it when running and toggled).</summary>
// Ported from rathena src/map/skills/skill_impl.cpp StatusSkillImpl (commit 1c33058), GPL-3.0
public class StatusSkillImpl(int skillId, bool endIfRunning = false) : SkillImpl(skillId)
{
    public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
    {
        var data = map.Data!;
        var type = data.Skills.Get(SkillId)?.Sc ?? -1;
        if (type < 0) return;
        if (endIfRunning && target.Sc.Has(type))
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.End(map, target, type));
            return;
        }
        UnitSkill.NoDamage(map, src, target, SkillId, lv,
            StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
    }
}

/// <summary>WeaponSkillImpl: a single-target BF_WEAPON skill_attack.</summary>
public class WeaponSkillImpl(int skillId) : SkillImpl(skillId)
{
    public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
        SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
}

/// <summary>SkillImplRecursiveDamageSplash: hit the target, then everything in the splash area (skill_area_sub with flag|1).</summary>
// Ported from rathena src/map/skills/skill_impl.cpp SkillImplRecursiveDamageSplash (commit 1c33058), GPL-3.0
public class SplashSkillImpl(int skillId) : SkillImpl(skillId)
{
    public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
    {
        var data = map.Data!;
        var sk = data.Skills.Get(SkillId)!;
        if ((flag & 1) != 0)
        {
            var sflag = SkillAttack.AreaTemp[0] & 0xFFF;
            if ((flag & SkillFlag.Level) != 0) sflag |= SkillFlag.Level;
            if (SkillAttack.AreaTemp[1] != target.Id && !sk.Inf2.Contains("IsNpc")) sflag |= SkillFlag.Animation;
            SplashDamage(map, src, target, lv, tick, sflag);
            return;
        }
        SkillAttack.AreaTemp[0] = 0;
        SkillAttack.AreaTemp[1] = target.Id;
        SkillAttack.AreaTemp[2] = 0;
        BeforeSplashSearch(map, src, target, lv, tick); // the splashSearch overrides (clif_skill_nodamage and the like)
        if ((flag & SkillFlag.Level) != 0 || sk.Nk.Contains("SplashSplit"))
            SkillAttack.AreaTemp[0] = Math.Max(1, SkillAttack.ForEachInRange(map, target, SearchSize(sk, lv), src, SkillFlag.BctEnemy, null));
        var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
        SkillAttack.ForEachInRange(map, target, SplashSearchSize(sk, lv), src, f,
            bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), SplashHitsSkillUnits,
            preamble: (flag & SkillFlag.Preamble) != 0 ? (SkillId, lv, tick) : null); // SD_PREAMBLE (cart revolution, splash attack)
    }

    public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
    {
        var sk = map.Data!.Skills.Get(SkillId)!;
        SkillAttack.AreaTemp[4] = x;
        SkillAttack.AreaTemp[5] = y;
        var size = SplashSearchSize(sk, lv);
        var f = flag | SkillFlag.BctEnemy | 1;
        SkillAttack.ForEachInArea(map, x - size, y - size, x + size, y + size, src, f,
            bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), SplashHitsSkillUnits);
    }

    /// <summary>What a splashSearch override does before the base search (skill_impl.cpp:135-147).</summary>
    protected virtual void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) { }

    /// <summary>getSplashTarget: BL_CHAR|BL_SKILL by default (skill_impl.cpp:131-133), so the splash also hits Ice Wall and traps.</summary>
    protected virtual bool SplashHitsSkillUnits => true;

    /// <summary>getSearchSize: the range the targets are counted in (SD_LEVEL / NK_SPLASHSPLIT).</summary>
    protected virtual int SearchSize(Data.SkillData sk, int lv) => sk.GetSplash(lv);
    /// <summary>getSplashSearchSize: the range the splash hits.</summary>
    protected virtual int SplashSearchSize(Data.SkillData sk, int lv) => sk.GetSplash(lv);

    protected virtual long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
        SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
}

/// <summary>skill_db.impl: the class each skill id maps to (skill_factory.cpp).</summary>
public static class SkillImpls
{
    /// <summary>
    /// Built once by the static constructor and read without a lock from every map actor, so it is frozen (Wave 0 P0-5
    /// removed the unused, unsynchronised Register). A plugin class goes in front of it through Skills/SkillHooks.cs.
    /// </summary>
    private static readonly FrozenDictionary<int, SkillImpl> Map;

    static SkillImpls()
    {
        var building = new Dictionary<int, SkillImpl>();
        void Add(SkillImpl impl) => building[impl.SkillId] = impl;
        NoviceSkills.Register(Add);
        SwordmanSkills.Register(Add);
        MageSkills.Register(Add);
        ArcherSkills.Register(Add);
        AcolyteSkills.Register(Add);
        MerchantSkills.Register(Add);
        ThiefSkills.Register(Add);
        ThiefQuestSkills.Register(Add); // TF_SPRINKLESAND .. TF_THROWSTONE (Skills/ThiefQuestSkills.cs)
        GuildActiveSkills.Register(Add); // GD_EMERGENCYCALL, GD_ITEMEMERGENCYCALL (Skills/GuildActiveSkills.cs)
        HomunSkills.Register(Add); // HLIF_HEAL, HAMI_CASTLE, HFLI_MOON, HVAN_CAPRICE (Skills/HomunSkills.cs)
        HomunSSkills.Register(Add); // the MH_* skills besides the four ground units (Skills/HomunSSkills.cs)
        MercenarySkills.Register(Add); // MS_ / MA_ / ML_ / MER_ skills (Skills/MercenarySkills.cs)
        KnightSkills.Register(Add);
        PriestSkills.Register(Add);
        WizardSkills.Register(Add);
        HunterSkills.Register(Add);
        BlacksmithSkills.Register(Add);
        AssassinSkills.Register(Add);
        CrusaderSkills.Register(Add);
        MonkSkills.Register(Add);
        SageSkills.Register(Add);
        BardSkills.Register(Add);
        AlchemistSkills.Register(Add);
        RogueSkills.Register(Add);
        RangerSkills.Register(Add);
        ArchBishopSkills.Register(Add);
        WarlockSkills.Register(Add);
        RuneKnightSkills.Register(Add);
        GuillotineCrossSkills.Register(Add);
        SuraSkills.Register(Add);
        ShadowChaserSkills.Register(Add);
        WindhawkSkills.Register(Add); // WH_ skills (Skills/WindhawkSkills.cs)
        DragonKnightSkills.Register(Add); // DK_ skills (Skills/DragonKnightSkills.cs)
        ArchMageSkills.Register(Add); // AG_ skills (Skills/ArchMageSkills.cs)
        ElementalMasterSpirits.Register(Add); // EM_EL_ skills of the fourth-job spirits (Skills/ElementalMasterSpirits.cs)
        ImperialGuardSkills.Register(Add); // IG_ skills (Skills/ImperialGuardSkills.cs)
        Add(new Battle.DeathRevive.SoulLinkerBuff(Battle.DeathRevive.SL_KAIZEL)); // SL_KAIZEL, SL_KAITE (Battle/DeathRevive.cs)
        Add(new Battle.DeathRevive.SoulLinkerBuff(Battle.DeathRevive.SL_KAITE));
        CardinalSkills.Register(Add); // CD_ skills (Skills/CardinalSkills.cs)
        MeisterSkills.Register(Add); // MT_ skills (Skills/MeisterSkills.cs)
        SummonedMobSkills.Register(Add); // ABR_ and BO_WOODEN_ skills of the summons (Skills/SummonedMobSkills.cs)
        ShadowCrossSkills.Register(Add); // SHC_ skills (Skills/ShadowCrossSkills.cs)
        NinjaGunHooks.Register(Add); // GS_, NJ_, KO_ / KG_ / OB_ skills (Skills/NinjaGunHooks.cs)
        ThirdJobHooks2.Register(Add); // Mechanic, Royal Guard
        LordKnightSkills.Register(Add); // LK_ skills (Skills/LordKnightSkills.cs)
        PaladinSkills.Register(Add); // PA_ skills (Skills/PaladinSkills.cs)
        ClassicGapSkills.Register(Add); // SM_AUTOBERSERK, AC_MAKINGARROW, MC_LOUD, ... (Skills/ClassicGapSkills.cs)
        ChampionSkills.Register(Add); HighPriestSkills.Register(Add); HighWizardSkills.Register(Add); // CH_ / HP_ / HW_ (C1)
        TaekwonHooks.Register(Add); // TK_, SG_, SL_, SJ_, SP_, SU_ skills (Skills/TaekwonHooks.cs)
        ExpandedJobHooks.Register(Add); // Night Watch, Shinkiro / Shiranui, Spirit Handler (Skills/ExpandedJobHooks.cs)
        SniperSkills.Register(Add); AssassinCrossSkills.Register(Add); StalkerSkills.Register(Add); // SN_ / ASC_ / ST_ (C1)
        HomunBasicSkills.Register(Add); // HLIF_AVOID, HAMI_DEFENCE, HVAN_EXPLOSION, ... (Skills/HomunBasicSkills.cs)
        OtherSkills.Register(Add); // ALL_*, ECL_*, the recall skills, GM_SANDMAN (Skills/OtherSkills.cs)
        WeddingSkills.Register(Add); // WE_CALLPARTNER, WE_CALLPARENT, WE_CALLBABY (Skills/WeddingSkills.cs)
        MonsterUnitSkills.Register(Add); // NPC_EVILLAND, NPC_VENOMFOG, ... (Skills/MonsterUnitSkills.cs)
        NpcAttackSkills.Register(Add); // NPC_ damage skills, ITM_TOMAHAWK (Skills/NpcAttackSkills.cs, NpcAttackSkills2.cs)
        ClownSkills.Register(Add); ThirdJobGapSkills.Register(Add); // CG_ (Skills/ClownSkills.cs), third-job gaps (Skills/ThirdJobGapSkills.cs)
        ProfessorSkills.Register(Add); WhitesmithSkills.Register(Add); CreatorSkills.Register(Add); // PF_ / WS_ / CR_ (C1-D)
        NpcStatusSkills.Register(Add); // NPC_ status / buff / utility skills (Skills/NpcStatusSkills.cs)
        Units.MobSkills.Register(Add); // NPC_SUMMONSLAVE, NPC_METAMORPHOSIS, NPC_EMOTION, ... (Units/MobSkills.cs)
        Map = building.ToFrozenDictionary();
    }

    /// <summary>skill_db.find(id)->impl: a plugin's class when one is hooked (Skills/SkillHooks.cs), else the built-in one.</summary>
    public static SkillImpl? Get(int skillId) => SkillHooks.TryGet(skillId, out var hooked) ? hooked : Map.GetValueOrDefault(skillId);

    /// <summary>The built-in class, ignoring plugin hooks (a hook that wants to fall back to it).</summary>
    public static SkillImpl? BuiltIn(int skillId) => Map.GetValueOrDefault(skillId);

    public static IEnumerable<int> Implemented => Map.Keys;
}
