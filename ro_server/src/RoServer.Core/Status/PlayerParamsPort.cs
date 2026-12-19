// readparam for item scripts. Ported from rathena src/map/pc.cpp pc_readparam (commit 1c33058), GPL-3.0,
// the cases a player has data for here.
// SP_BASESECOND / SP_BASEFIRST (BaseJob / BaseClass) come from pc.cpp:10218 and 10220 via pc_mapid2jobid.
// SP_FAME (pc.cpp:10248) is status.fame.
// Left out: kill ids, sitting, cash/kafra/bank
// points, cook mastery, achievement level, die counter, character move/rename/font, AP (returns 0), and the
// bonus fields not kept by BonusState; unknown types return 0 like rathena's default.
using RoServer.Core.Data;
using RoServer.Core.Units;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Status;

public static class PlayerParams
{
    private const int AmotionZeroAspd = 2000, AmotionInterval = 10; // status.hpp (RENEWAL_ASPD)
    /// <summary>SP_ROULETTE_BRONZE/SILVER/GOLD (upstream/rathena/src/map/map.hpp:519-521).</summary>
    public const int SpRouletteBronze = 128, SpRouletteSilver = 129, SpRouletteGold = 130;
    /// <summary>SP_BASESECOND (script parameter BaseJob) and SP_BASEFIRST (BaseClass), map.hpp:510-511.</summary>
    public const int SpBaseSecond = 119, SpBaseFirst = 120;

    // Ported from rathena src/map/pc.cpp pc_readparam (commit 1c33058), GPL-3.0
    public static long Read(Player p, JobDb jobs, int type)
    {
        var c = p.Character;
        var s = p.Status;
        var b = s.Bonus;
        // pc.cpp:10259-10261: sd->roulette_point (loaded from the character variables, Items/Roulette.cs)
        if (type is SpRouletteBronze or SpRouletteSilver or SpRouletteGold)
        {
            var st = p.Map?.World is { } world ? Items.Roulette.Points(world, p) : Items.ItemUiState.Of(p);
            return type == SpRouletteBronze ? st.RouletteBronze : type == SpRouletteSilver ? st.RouletteSilver : st.RouletteGold;
        }
        return type switch
        {
            SpType.SP_FAME => c.Fame, // pc.cpp:10248
            SpType.SP_SKILLPOINT => c.SkillPoint,
            SpType.SP_STATUSPOINT => c.StatusPoint,
            SpType.SP_TRAITPOINT => c.TraitPoint,
            SpType.SP_ZENY => c.Zeny,
            SpType.SP_BASELEVEL => c.BaseLevel,
            SpType.SP_JOBLEVEL => c.JobLevel,
            SpType.SP_CLASS => c.Class,
            SpBaseSecond => Data.JobNames.JobOfMapId(jobs, (jobs.Get(c.Class)?.MapId ?? 0) & JobDb.SecondMask, c.Sex == "F" ? 0 : 1),
            SpBaseFirst => Data.JobNames.JobOfMapId(jobs, (jobs.Get(c.Class)?.MapId ?? 0) & JobDb.FirstMask, c.Sex == "F" ? 0 : 1),
            SpType.SP_UPPER => jobs.Get(c.Class) is { } j ? (j.MapId & JobDb.JoblUpper) != 0 ? 1 : (j.MapId & JoblBaby) != 0 ? 2 : 0 : 0,
            SpType.SP_SEX => c.Sex == "F" ? 0 : 1,
            SpType.SP_WEIGHT => s.Weight,
            SpType.SP_MAXWEIGHT => s.MaxWeight,
            SpType.SP_BASEEXP => c.BaseExp,
            SpType.SP_JOBEXP => c.JobExp,
            SpType.SP_HP => c.Hp,
            SpType.SP_MAXHP => s.MaxHp,
            SpType.SP_SP => c.Sp,
            SpType.SP_MAXSP => s.MaxSp,
            SpType.SP_STR => c.Str,
            SpType.SP_AGI => c.Agi,
            SpType.SP_VIT => c.Vit,
            SpType.SP_INT => c.Int,
            SpType.SP_DEX => c.Dex,
            SpType.SP_LUK => c.Luk,
            SpType.SP_POW => c.Pow,
            SpType.SP_STA => c.Sta,
            SpType.SP_WIS => c.Wis,
            SpType.SP_SPL => c.Spl,
            SpType.SP_CON => c.Con,
            SpType.SP_CRT => c.Crt,
            SpType.SP_KARMA => c.Karma,
            SpType.SP_MANNER => c.Manner,
            SpType.SP_CRITICAL => s.Cri / 10,
            SpType.SP_ASPD => (AmotionZeroAspd - s.Amotion) / AmotionInterval,
            SpType.SP_BASE_ATK => b.Eatk, // RENEWAL
            SpType.SP_DEF1 => s.Def,
            SpType.SP_DEF2 => s.Def2,
            SpType.SP_MDEF1 => s.Mdef,
            SpType.SP_MDEF2 => s.Mdef2,
            SpType.SP_HIT => s.Hit,
            SpType.SP_FLEE1 => s.Flee,
            SpType.SP_FLEE2 => s.Flee2,
            SpType.SP_PATK => s.Patk,
            SpType.SP_SMATK => s.Smatk,
            SpType.SP_RES => s.Res,
            SpType.SP_MRES => s.Mres,
            SpType.SP_HPLUS => s.Hplus,
            SpType.SP_CRATE => s.Crate,
            SpType.SP_DEFELE => s.DefEle,
            SpType.SP_MAXHPRATE => b.HpRate,
            SpType.SP_MAXSPRATE => b.SpRate,
            SpType.SP_SPRATE => b.DspRate,
            SpType.SP_SPEED_RATE => b.SpeedRate,
            SpType.SP_SPEED_ADDRATE => b.SpeedAddRate,
            SpType.SP_ASPD_RATE => b.AspdRate2, // RENEWAL_ASPD
            SpType.SP_HP_RECOV_RATE => b.HpRecovRate,
            SpType.SP_SP_RECOV_RATE => b.SpRecovRate,
            SpType.SP_CRITICAL_DEF => b.CriticalDef,
            SpType.SP_NEAR_ATK_DEF => b.NearAttackDefRate,
            SpType.SP_LONG_ATK_DEF => b.LongAttackDefRate,
            SpType.SP_DOUBLE_RATE => b.DoubleRate,
            SpType.SP_DOUBLE_ADD_RATE => b.DoubleAddRate,
            SpType.SP_MATK_RATE => b.MatkRate,
            SpType.SP_ATK_RATE => b.AtkRate, // RENEWAL
            SpType.SP_MAGIC_ATK_DEF => b.MagicDefRate,
            SpType.SP_MISC_ATK_DEF => b.MiscDefRate,
            SpType.SP_PERFECT_HIT_RATE => b.PerfectHit,
            SpType.SP_PERFECT_HIT_ADD_RATE => b.PerfectHitAdd,
            SpType.SP_CRITICAL_RATE => b.CriticalRate,
            SpType.SP_HIT_RATE => b.HitRate,
            SpType.SP_FLEE_RATE => b.FleeRate,
            SpType.SP_FLEE2_RATE => b.Flee2Rate,
            SpType.SP_DEF_RATE => b.DefRate,
            SpType.SP_DEF2_RATE => b.Def2Rate,
            SpType.SP_MDEF_RATE => b.MdefRate,
            SpType.SP_MDEF2_RATE => b.Mdef2Rate,
            _ => 0,
        };
    }
}
