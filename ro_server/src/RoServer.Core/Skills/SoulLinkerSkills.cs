// Soul Linker (SL_) skills and the SC_SPIRIT links. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/taekwon/spiritofthe*.cpp, spiritofrebirth.cpp (sc_start2(SC_SPIRIT, lv, skill) then SC_SMA on the
//   caster; spiritofthesupernovice.cpp also resets the death counter 1% of the time), kaahi.cpp, kaupe.cpp
//   (the partner / child / Soul Linker / self check, else a 0.5 s self-stun), esma.cpp, estin.cpp, estun.cpp,
//   eswoo.cpp, eske.cpp, eska.cpp (allow_es_magic_pc); status.cpp:10567-10645 (SC_SPIRIT's class check),
//   11416-11430 (SL_HIGH's stat values), 6787-7135 (SL_HIGH stats), 11514-11530 (SC_KAUPE), 11563-11566 (SC_KAAHI),
//   11733-11736 (SC_SWOO on bosses), 7802 / 7889 / 7876 / 7992 (SC_SKE, SC_SKA DEF), 8104 (SC_SWOO speed);
//   battle.cpp:1606-1614 (SC_KAUPE blocks), 4378 (SC_SKE atk +300%), 7332-7338 (SC_KAAHI heals on a hit).
// SC_SPIRIT changes the skill tree (status_calc_pc calls pc_calc_skilltree, status.cpp:3769-3783): the INF2_ISSPIRIT
// skills (KN_ONEHAND, BS_ADRENALINE2...) show at level 1 only while linked (pc.cpp:2733-2747), and SL_BARDDANCER
// lends the other sex's songs (pc.cpp:2784-2799); see SkillTree.cs. SL_SUPERNOVICE resets the death counter 1% of
// the time (spiritofthesupernovice.cpp:22-24, Status/DieCounter.cs).
// Left out: the per-class link effects other files read (SL_WIZARD bounced spells...) unless that file checks
// HasSpirit; SL_KAINA's Max SP bonus (status.cpp:3310-3311). The SL_ROGUE bonus on Fame-ranked potions (pc.cpp:10700-10705)
// is in Items/ItemUsePort.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class SoulLinkerSkills
{
    public const int SL_ALCHEMIST = 445, SL_MONK = 447, SL_STAR = 448, SL_SAGE = 449, SL_CRUSADER = 450, SL_SUPERNOVICE = 451,
        SL_KNIGHT = 452, SL_WIZARD = 453, SL_PRIEST = 454, SL_BARDDANCER = 455, SL_ROGUE = 456, SL_ASSASIN = 457,
        SL_BLACKSMITH = 458, SL_HUNTER = 460, SL_SOULLINKER = 461, SL_KAAHI = 463, SL_KAUPE = 464, SL_KAINA = 466,
        SL_STIN = 467, SL_STUN = 468, SL_SMA = 469, SL_SWOO = 470, SL_SKE = 471, SL_SKA = 472, SL_HIGH = 494;

    /// <summary>The job each spirit links (status.cpp:10567-10645): MAPID name and the mask it is compared with.</summary>
    private static readonly Dictionary<int, (string Job, long Mask)> Targets = new()
    {
        [SL_ALCHEMIST] = ("ALCHEMIST", Data.JobDb.SecondMask), [SL_MONK] = ("MONK", Data.JobDb.SecondMask),
        [SL_STAR] = ("STAR_GLADIATOR", Data.JobDb.SecondMask), [SL_SAGE] = ("SAGE", Data.JobDb.SecondMask),
        [SL_CRUSADER] = ("CRUSADER", Data.JobDb.SecondMask), [SL_SUPERNOVICE] = ("SUPER_NOVICE", Data.JobDb.SecondMask),
        [SL_KNIGHT] = ("KNIGHT", Data.JobDb.SecondMask), [SL_WIZARD] = ("WIZARD", Data.JobDb.SecondMask),
        [SL_PRIEST] = ("PRIEST", Data.JobDb.SecondMask), [SL_BARDDANCER] = ("BARDDANCER", Data.JobDb.SecondMask),
        [SL_ROGUE] = ("ROGUE", Data.JobDb.SecondMask), [SL_ASSASIN] = ("ASSASSIN", Data.JobDb.SecondMask),
        [SL_BLACKSMITH] = ("BLACKSMITH", Data.JobDb.SecondMask), [SL_HUNTER] = ("HUNTER", Data.JobDb.SecondMask),
        [SL_SOULLINKER] = ("SOUL_LINKER", Data.JobDb.SecondMask),
    };

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in Targets.Keys) add(new SpiritSkill(id));
        add(new SpiritSkill(SL_HIGH));
        add(new LinkBuff(SL_KAAHI));
        add(new LinkBuff(SL_KAUPE));
        add(new EsBolt(SL_SMA));
        add(new EsBolt(SL_STIN));
        add(new EsBolt(SL_STUN));
        add(new EsStatus(SL_SWOO, swoo: true));
        add(new EsStatus(SL_SKE, sma: true));
        add(new EsStatus(SL_SKA, swoo: true));
    }

    /// <summary>sc->getSCE(SC_SPIRIT)->val2 == slSkill: the helper other jobs' files use for their link bonuses.</summary>
    public static bool HasSpirit(Unit u, int slSkill) => u.Sc.Get(TaekwonSc.Spirit) is { } e && e.Val2 == slSkill;

    /// <summary>status_change_start's SC_SPIRIT check (status.cpp:10567-10645): the spirit must match the target's job.</summary>
    public static bool SpiritFits(MapInstance map, Unit bl, int slSkill)
    {
        if (bl is not Player p || map.Data!.Jobs.Get(p.Character.Class) is not { } job) return false;
        var jobs = map.Data.Jobs;
        if (slSkill == SL_HIGH) // the first transcendent jobs below level 70 (status.cpp:10627-10637)
            return p.Character.BaseLevel < 70 && new[] { "SWORDMAN_HIGH", "MAGE_HIGH", "ARCHER_HIGH", "ACOLYTE_HIGH", "MERCHANT_HIGH", "THIEF_HIGH" }
                .Any(n => jobs.MapIdOf(n) == job.MapId);
        if (slSkill == SL_BARDDANCER) return jobs.IsJob(job.MapId, Data.JobDb.SecondMask, "BARDDANCER");
        return Targets.TryGetValue(slSkill, out var t) && jobs.IsJob(job.MapId, t.Mask, t.Job);
    }

    /// <summary>SL_* spirits: SC_SPIRIT on the linked job, then SC_SMA on the caster.</summary>
    public sealed class SpiritSkill(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var ok = SpiritFits(map, target, SkillId)
                && StatusChange.ScStart2(map, src, target, TaekwonSc.Spirit, 100, lv, SkillId, UnitSkill.Time(map, SkillId, lv));
            if (!ok)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (SkillId == SL_SUPERNOVICE && target is Player dst && DieCounter.Get(dst) > 0 && map.Random.Next(100) < 1)
                DieCounter.Set(map, dst, 0); // rnd_chance(1, 100) (spiritofthesupernovice.cpp:22-24)
            StatusChange.ScStart1(map, src, src, TaekwonSc.Sma, 100, lv, UnitSkill.Time(map, SL_SMA, lv));
        }
    }

    /// <summary>status_get_spbonus STATUS_BONUS_FIX (status.cpp:3310-3311): SL_KAINA + 30 Max SP per level.</summary>
    public static int MaxSpFix(Player sd) => 30 * SkillTree.Check(sd, SL_KAINA);

    /// <summary>skill_get_requirement's SL_SMA / SL_STUN / SL_STIN (SL_KAINA cuts the SP from base level 70) and the
    /// Monk link's combos at 2 SP (skill.cpp:9970-9992).</summary>
    public static int AdjustSp(Player sd, int skillId, int sp)
    {
        switch (skillId)
        {
            case SL_SMA or SL_STUN or SL_STIN:
                var kaina = SkillTree.Check(sd, SL_KAINA);
                var lv = sd.Character.BaseLevel;
                if (kaina == 0 || lv < 70) return sp;
                return sp - sp * (lv >= 90 ? 7 : lv >= 80 ? 5 : 3) * kaina / 100;
            case SkillIds.MO_CHAINCOMBO or SkillIds.MO_COMBOFINISH or ChampionSkills.CH_TIGERFIST or ChampionSkills.CH_CHAINCRUSH:
                return HasSpirit(sd, SL_MONK) ? 2 : sp;
        }
        return sp;
    }

    /// <summary>SC_SPIRIT started or ended: status_calc_pc's pc_calc_skilltree, then the skills the client must drop
    /// (clif_deleteskill for PACKETVER_MAIN_NUM >= 20190807) and the new list (status.cpp:3767-3786).</summary>
    public static void SpiritChanged(MapInstance map, Unit bl)
    {
        if (bl is not Player p || map.Data is not { } data || !p.SkillState.Calculated) return;
        var before = p.SkillState.Tree.ToHashSet();
        SkillTree.Calc(p, data);
        foreach (var id in before.Where(id => !p.SkillState.Tree.Contains(id)).Order()) SkillTree.Delete(p, data, id, skipInfoblock: true);
        SkillTree.SendList(p, data);
    }

    /// <summary>kaahi.cpp / kaupe.cpp (and SP_KAUTE's check): only a Soul Linker, oneself, the partner or the child.</summary>
    public static bool LinkTargetOk(MapInstance map, Player sd, Unit target, bool soulUnity = false)
    {
        if (target is not Player dst) return false;
        return HasSpirit(sd, SL_SOULLINKER)
            || (map.Data!.Jobs.Get(dst.Character.Class) is { } j && map.Data.Jobs.IsJob(j.MapId, Data.JobDb.SecondMask, "SOUL_LINKER"))
            || dst.CharId == sd.CharId
            || (sd.Character.PartnerId ?? 0) != 0 && dst.CharId == sd.Character.PartnerId
            || (sd.Character.Child ?? 0) != 0 && dst.CharId == sd.Character.Child
            || soulUnity && dst.Sc.Has(SoulReaperSc.SoulUnity);
    }

    /// <summary>The self-stun of a failed link: status_change_start(SC_STUN, 10000, lv, 500, SCSTART_NORATEDEF).</summary>
    public static void SelfStun(MapInstance map, Unit src, int lv, ScStart flag = ScStart.NoRateDef) =>
        StatusChange.Start(map, src, src, Sc.Stun, 10000, lv, 500, flag);

    public sealed class LinkBuff(int skillId) : StatusSkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && !LinkTargetOk(map, sd, target))
            {
                SelfStun(map, src, lv);
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>!battle_config.allow_es_magic_pc and a non-monster target: the Es skill fails and stuns the caster.</summary>
    public static bool EsBlocked(MapInstance map, Unit src, Unit target, int skillId, int lv)
    {
        if (src is not Player sd || target is Mob || map.Data!.Battle.Get("allow_es_magic_player", 0) != 0) return false;
        SelfStun(map, src, lv, ScStart.NoTickDef | ScStart.NoRateDef);
        UnitSkill.Fail(sd, skillId);
        return true;
    }

    /// <summary>SL_SMA, SL_STIN, SL_STUN (esma.cpp, estin.cpp, estun.cpp): a magic bolt.</summary>
    public sealed class EsBolt(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            switch (SkillId)
            {
                case SL_SMA: ratio += -60 + src.Level; break;
                case SL_STIN: ratio += target.Size != 0 ? -99 : 10 * lv; break; // SZ_SMALL only
                case SL_STUN: ratio += 5 * lv; break;
            }
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillId == SL_SMA) StatusChange.End(map, src, TaekwonSc.Sma);
            if (EsBlocked(map, src, target, SkillId, lv)) return;
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
            // skill_attack (skill.cpp:2939-2946): Estin and Estun at level 7 open the 3 seconds for Esma, whatever they hit
            if (lv >= 7 && SkillId is SL_STIN or SL_STUN && !src.Sc.Has(TaekwonSc.Sma))
                StatusChange.ScStart1(map, src, src, TaekwonSc.Sma, 100, lv, UnitSkill.Time(map, SL_SMA, lv));
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == SL_STUN && Combat.StatusOf(target).Size == 1) // only medium targets
                StatusChange.ScStart1(map, src, target, Sc.Stun, 30 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>SL_SWOO, SL_SKE, SL_SKA (eswoo.cpp, eske.cpp, eska.cpp).</summary>
    public sealed class EsStatus(int skillId, bool swoo = false, bool sma = false) : StatusSkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (swoo && type >= 0 && target.Sc.Has(type)) // casting it again on the target stuns the caster
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                StatusChange.Start(map, src, src, Sc.Stun, 10000, lv, 10000, ScStart.NoRateDef);
                StatusChange.End(map, target, TaekwonSc.Swoo);
                return;
            }
            if (EsBlocked(map, src, target, SkillId, lv)) return;
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
            if (sma) StatusChange.ScStart1(map, src, src, TaekwonSc.Sma, 100, lv, UnitSkill.Time(map, SL_SMA, lv));
        }
    }

    /// <summary>The SL_SMA castbegin check (skill.cpp:8550-8555): only with SC_SMA (or SC_USE_SKILL_SP_SHA).</summary>
    public static bool SmaReady(Player sd) => sd.Sc.Has(TaekwonSc.Sma) || sd.Sc.Has(SoulReaperSc.UseSkillSpSha);

    /// <summary>status_change_start values (status.cpp:11416-11430, 11514-11530, 11563-11566, 11733-11736).</summary>
    public static void StartValues(Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick)
    {
        switch (type)
        {
            case TaekwonSc.Spirit when val2 == SL_HIGH && bl is Player p:
            {
                var max = Math.Min(p.Character.BaseLevel - 10, 50);
                int Gap(int stat) => Math.Clamp(max - stat, 0, 0xff);
                var c = p.Character;
                val3 = Gap(c.Str) << 16 | Gap(c.Agi) << 8 | Gap(c.Vit);
                val4 = Gap(c.Int) << 16 | Gap(c.Dex) << 8 | Gap(c.Luk);
                break;
            }
            case TaekwonSc.Kaupe:
                if (val1 <= 3) { val2 = 33 * val1 + (val1 == 3 ? 1 : 0); val3 = 1; }
                else { val2 = 100; val3 = val1 - 2; }
                break;
            case TaekwonSc.Kaahi:
                val2 = 200 * val1;
                val3 = 5 * val1;
                break;
            case TaekwonSc.Swoo when bl is Mob { Data.Class: Data.MobClass.Boss }:
                tick /= 5;
                break;
        }
    }

    /// <summary>SL_HIGH's stat gaps (status.cpp:6787-7135).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(TaekwonSc.Spirit) is not { Val2: SL_HIGH } e) return;
        s.Str += e.Val3 >> 16 & 0xff; s.Agi += e.Val3 >> 8 & 0xff; s.Vit += e.Val3 & 0xff;
        s.Int += e.Val4 >> 16 & 0xff; s.Dex += e.Val4 >> 8 & 0xff; s.Luk += e.Val4 & 0xff;
    }

    /// <summary>battle_status_block_damage's SC_KAUPE (battle.cpp:1606-1614).</summary>
    public static bool KaupeBlocks(MapInstance map, Unit target)
    {
        if (target.Sc.Get(TaekwonSc.Kaupe) is not { } k || map.Random.Next(100) >= k.Val2) return false;
        if (--k.Val3 <= 0) StatusChange.End(map, target, TaekwonSc.Kaupe);
        return true;
    }

    /// <summary>battle_weapon_attack's SC_KAAHI (battle.cpp:7332-7338): the target heals before the hit for SP.</summary>
    public static void Kaahi(MapInstance map, Unit target)
    {
        if (target.Sc.Get(TaekwonSc.Kaahi) is not { } k) return;
        var hp = Combat.Hp(target);
        var max = Combat.MaxHp(target);
        if (hp >= max || !StatusChange.Charge(map, target, 0, k.Val3)) return;
        SkillHelpers.Heal(map, target, Math.Min(max - hp, k.Val2), 0);
    }
}
