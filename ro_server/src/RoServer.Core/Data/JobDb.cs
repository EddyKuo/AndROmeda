// Job tables: db/job_stats.yml and its imports (job_aspd, job_exp,
// job_basepoints, then db/import). Ported from rathena src/map/pc.cpp
// JobDatabase::parseBodyNode 13814-14260, loadingFinished 14262-14330,
// calc_basehp 13710-13747, calc_basesp 13755-13786 (commit 1c33058), GPL-3.0.
// Job kinds use pc_jobid2mapid and the MAPID masks read from rathena's own
// sources (RathenaConstants.JobMapIds). Base AP: BaseAp / ApFactor / ApIncrease (pc.cpp:13917-13941,
// 14195-14218) with calc_baseap (pc.cpp:13792-13808) for the levels the table leaves out. Not read: outfits.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Data;

public enum Param { Str, Agi, Vit, Int, Dex, Luk, Pow, Sta, Wis, Spl, Con, Crt }

public sealed class JobInfo
{
    public const int MaxLevel = 275; // map.hpp:78
    public const int MaxWeaponType = 24; // pc.hpp:984; Renewal adds a shield column at this index

    public int Id { get; init; }
    /// <summary>pc_jobid2mapid value (map.hpp e_mapid).</summary>
    public long MapId { get; init; }
    public int MaxWeight { get; set; } = 20000;
    public int HpFactor { get; set; }
    public int HpIncrease { get; set; } = 500;
    public int SpFactor { get; set; }
    public int SpIncrease { get; set; } = 100;
    public int ApFactor { get; set; }
    public int ApIncrease { get; set; }
    /// <summary>Renewal ASPD penalty per weapon type, plus the shield at MaxWeaponType (AMOTION_ZERO_ASPD / AMOTION_INTERVAL by default).</summary>
    public int[] AspdBase { get; } = Enumerable.Repeat(2000 / 10, MaxWeaponType + 1).ToArray();
    public int MaxBaseLevel { get; set; } = MaxLevel;
    public int MaxJobLevel { get; set; } = MaxLevel;
    public long[] BaseExp { get; } = new long[MaxLevel];
    public long[] JobExp { get; } = new long[MaxLevel];
    /// <summary>Bonus gained at each job level (index level - 1); Totals holds the running sum.</summary>
    public int[,] JobBonus { get; } = new int[MaxLevel, 12];
    public int[,] JobBonusTotal { get; } = new int[MaxLevel, 12];
    public int[] BaseHp { get; } = new int[MaxLevel];
    public int[] BaseSp { get; } = new int[MaxLevel];
    public int[] BaseAp { get; } = new int[MaxLevel];
    /// <summary>MaxStats from the database; 0 means the battle_config default (see JobDb.MaxParameter).</summary>
    public int[] MaxParam { get; } = new int[12];

    public int Bonus(int jobLevel, Param p) => jobLevel < 1 ? 0 : JobBonusTotal[Math.Min(jobLevel, MaxJobLevel) - 1, (int)p];
}

public sealed class JobDb
{
    private readonly Dictionary<int, JobInfo> _jobs = new();
    public IReadOnlyDictionary<string, int> JobIds { get; private init; } = new Dictionary<string, int>();
    public JobInfo? Get(int jobId) => _jobs.GetValueOrDefault(jobId);
    private Dictionary<string, long> _mapIdNames = new();

    // map.hpp:92-102
    private const long ThirdMask = 0xffff, FourthMask = 0xfffff;

    private bool Is(long cls, long mask, string name) => _mapIdNames.TryGetValue("MAPID_" + name, out var v) && (cls & mask) == v;
    /// <summary>(cls &amp; mask) == MAPID_{name}, e.g. IsJob(c, SecondMask, "ASSASSIN") for (sd->class_&amp;MAPID_SECONDMASK) == MAPID_ASSASSIN.</summary>
    public bool IsJob(long cls, long mask, string name) => Is(cls, mask, name);
    /// <summary>The value of MAPID_{name}, null when unknown.</summary>
    public long? MapIdOf(string name) => _mapIdNames.TryGetValue("MAPID_" + name, out var v) ? v : null;
    private bool InRange(long cls, string from, string to) =>
        _mapIdNames.TryGetValue("MAPID_" + from, out var a) && _mapIdNames.TryGetValue("MAPID_" + to, out var b) && (cls & FourthMask) >= a && (cls & FourthMask) <= b;

    /// <summary>pc.hpp:1740 pc_is_primary_fourth.</summary>
    public bool IsPrimaryFourth(long cls) => InRange(cls, "DRAGON_KNIGHT", "SHADOW_CROSS") || InRange(cls, "IMPERIAL_GUARD", "ABYSS_CHASER");

    /// <summary>pc.hpp:1760 pc_is_trait_job.</summary>
    public bool IsTraitJob(long cls) => IsPrimaryFourth(cls)
        || Is(cls, FourthMask, "HYPER_NOVICE") || Is(cls, FourthMask, "SKY_EMPEROR") || Is(cls, FourthMask, "SOUL_ASCETIC")
        || Is(cls, ThirdMask, "NIGHT_WATCH") || Is(cls, ThirdMask, "SHINKIROSHIRANUI") || Is(cls, SecondMask, "SPIRIT_HANDLER");

    /// <summary>pc_maxparameter with the defaults of JobDatabase::loadingFinished (pc.cpp:14335-14408).</summary>
    public int MaxParameter(JobInfo job, Param param, BattleConfig bc)
    {
        if (job.MaxParam[(int)param] != 0) return job.MaxParam[(int)param];
        var c = job.MapId;
        if (param >= Param.Pow) return IsTraitJob(c) ? bc.Get("max_trait_parameter", 0) : 0;
        if ((c & JoblBaby) != 0) return (c & JoblThird) != 0 ? bc.Get("max_baby_third_parameter", 117) : bc.Get("max_baby_parameter", 80);
        if ((c & FirstMask) == MapIdSummoner) return bc.Get("max_summoner_parameter", 130);
        if (Is(c, SecondMask, "KAGEROUOBORO") || Is(c, SecondMask, "REBELLION")) return bc.Get("max_extended_parameter", 130);
        if (IsTraitJob(c)) return bc.Get("max_fourth_parameter", 130);
        if ((c & JoblThird) != 0)
            return (c & JoblUpper) != 0 || IsPrimaryFourth(c) ? bc.Get("max_third_trans_parameter", 130) : bc.Get("max_third_parameter", 130);
        if ((c & JoblUpper) != 0) return bc.Get("max_trans_parameter", 99);
        return bc.Get("max_parameter", 99);
    }
    public int Count => _jobs.Count;

    private static readonly string[] ParamNames = ["Str", "Agi", "Vit", "Int", "Dex", "Luk", "Pow", "Sta", "Wis", "Spl", "Con", "Crt"];

    public static JobDb Load(RathenaPaths paths)
    {
        var jobIds = RathenaConstants.Jobs(paths);
        var weapons = RathenaConstants.WeaponTypes(paths);
        var mapIds = RathenaConstants.JobMapIds(paths, jobIds);
        var db = new JobDb { JobIds = jobIds, _mapIdNames = RathenaConstants.MapIds(paths) };
        foreach (var node in Bodies(paths, "db/job_stats.yml", "JOB_STATS"))
        {
            foreach (var (name, active) in Flags(node, "Jobs"))
            {
                if (!active || !jobIds.TryGetValue("JOB_" + name, out var id)) continue;
                if (!db._jobs.TryGetValue(id, out var job)) db._jobs[id] = job = new JobInfo { Id = id, MapId = mapIds.GetValueOrDefault(id) };
                Apply(job, node, weapons);
            }
        }
        foreach (var job in db._jobs.Values) Finish(job);
        return db;
    }

    private static void Apply(JobInfo job, YamlMappingNode node, Dictionary<string, int> weapons)
    {
        if (Has(node, "MaxWeight")) job.MaxWeight = Int(node, "MaxWeight");
        if (node.Children.TryGetValue(new YamlScalarNode("MaxStats"), out var ms) && ms is YamlMappingNode stats)
            foreach (var (k, v) in stats.Children)
                if (Array.IndexOf(ParamNames, ((YamlScalarNode)k).Value) is var i and >= 0) job.MaxParam[i] = int.Parse(((YamlScalarNode)v).Value!);
        if (Has(node, "HpFactor")) job.HpFactor = Int(node, "HpFactor");
        if (Has(node, "HpIncrease")) job.HpIncrease = Int(node, "HpIncrease");
        if (Has(node, "SpFactor")) job.SpFactor = Int(node, "SpFactor");
        if (Has(node, "SpIncrease")) job.SpIncrease = Int(node, "SpIncrease");
        if (Has(node, "ApFactor")) job.ApFactor = Int(node, "ApFactor");
        if (Has(node, "ApIncrease")) job.ApIncrease = Int(node, "ApIncrease");
        if (Map(node, "BaseASPD") is { } aspd)
            foreach (var (k, v) in aspd.Children)
                if (weapons.TryGetValue("W_" + k, out var w) && w >= 0 && w <= JobInfo.MaxWeaponType)
                    job.AspdBase[w] = int.Parse(v.ToString());
        if (Has(node, "MaxBaseLevel")) job.MaxBaseLevel = Clamp(Int(node, "MaxBaseLevel"));
        if (Has(node, "MaxJobLevel")) job.MaxJobLevel = Clamp(Int(node, "MaxJobLevel"));
        foreach (var e in Seq(node, "BaseExp"))
            if (Int(e, "Level") is var l && l >= 1 && l <= job.MaxBaseLevel && Has(e, "Exp")) job.BaseExp[l - 1] = long.Parse(Str(e, "Exp")!);
        foreach (var e in Seq(node, "JobExp"))
            if (Int(e, "Level") is var l && l >= 1 && l <= job.MaxJobLevel && Has(e, "Exp")) job.JobExp[l - 1] = long.Parse(Str(e, "Exp")!);
        foreach (var e in Seq(node, "BonusStats"))
        {
            var l = Int(e, "Level");
            if (l < 1 || l > JobInfo.MaxLevel) continue;
            for (var p = 0; p < ParamNames.Length; p++)
                if (Has(e, ParamNames[p])) job.JobBonus[l - 1, p] = Int(e, ParamNames[p]);
        }
        foreach (var e in Seq(node, "BaseHp"))
            if (Int(e, "Level") is var l && l >= 1 && l <= job.MaxBaseLevel && Has(e, "Hp")) job.BaseHp[l - 1] = Int(e, "Hp");
        foreach (var e in Seq(node, "BaseSp"))
            if (Int(e, "Level") is var l && l >= 1 && l <= job.MaxBaseLevel && Has(e, "Sp")) job.BaseSp[l - 1] = Int(e, "Sp");
        foreach (var e in Seq(node, "BaseAp"))
            if (Int(e, "Level") is var l && l >= 1 && l <= job.MaxBaseLevel && Has(e, "Ap")) job.BaseAp[l - 1] = Int(e, "Ap");
    }

    private static int Clamp(int level) => level == 0 || level > JobInfo.MaxLevel ? JobInfo.MaxLevel : level;

    private static IEnumerable<YamlMappingNode> Seq(YamlMappingNode node, string key) =>
        node.Children.TryGetValue(new YamlScalarNode(key), out var v) && v is YamlSequenceNode s ? s.Children.OfType<YamlMappingNode>() : [];

    private static void Finish(JobInfo job)
    {
        for (var l = 1; l <= job.MaxBaseLevel; l++)
        {
            if (job.BaseHp[l - 1] == 0) job.BaseHp[l - 1] = CalcBaseHp(l, job);
            if (job.BaseSp[l - 1] == 0) job.BaseSp[l - 1] = CalcBaseSp(l, job);
            if (job.BaseAp[l - 1] == 0) job.BaseAp[l - 1] = CalcBaseAp(l, job);
        }
        for (var p = 0; p < 12; p++)
        {
            var sum = 0;
            for (var l = 0; l < job.MaxJobLevel; l++)
            {
                sum += job.JobBonus[l, p];
                job.JobBonusTotal[l, p] = sum;
            }
        }
    }

    // map.hpp:99-102 masks and e_mapid values (checked by JobDbTests against the header).
    public const long FirstMask = 0xff, SecondMask = 0xfff, JoblUpper = 0x100000;
    public const long MapIdTaekwon = 0x07, MapIdGunslinger = 0x08, MapIdNinja = 0x09, MapIdSummoner = 0x0a, MapIdSuperNovice = 0x100;

    private static bool IsSummoner(JobInfo j) => (j.MapId & FirstMask) == MapIdSummoner;
    private static bool IsSuperNovice(JobInfo j) => (j.MapId & SecondMask) == MapIdSuperNovice;
    private static bool IsNinja(JobInfo j) => (j.MapId & FirstMask) == MapIdNinja;
    private static bool IsGunslinger(JobInfo j) => (j.MapId & FirstMask) == MapIdGunslinger;

    public static int CalcBaseHp(int level, JobInfo job)
    {
        double hp = 35.0 + Math.Floor(level * (job.HpIncrease / 100.0));
        for (var i = 2; i <= level; i++) hp += Math.Floor(job.HpFactor / 100.0 * i + 0.5);
        if (IsSummoner(job)) hp += Math.Floor(hp / 2 + 0.5);
        else if (IsSuperNovice(job))
        {
            if (level >= 99) hp += 2000.0;
            if (level >= 150) hp += 2000.0;
        }
        return (int)hp;
    }

    /// <summary>JobDatabase::calc_baseap (pc.cpp:13792-13808).</summary>
    public static int CalcBaseAp(int level, JobInfo job)
    {
        double ap = level >= 200 ? 200.0 : 0;
        ap += Math.Floor(level * (job.ApIncrease / 100.0));
        for (var i = 2; i <= level; i++) ap += Math.Floor(job.ApFactor / 100.0 * i + 0.5);
        return (int)ap;
    }

    public static int CalcBaseSp(int level, JobInfo job)
    {
        double sp = 10 + Math.Floor(level * (job.SpIncrease / 100.0));
        for (var i = 2; i <= level; i++) sp += Math.Floor(job.SpFactor / 100.0 * i + 0.5);
        if (IsNinja(job)) sp = level >= 10 ? sp - 22.0 : 11.0 + 3.0 * level;
        else if (IsGunslinger(job)) sp = level >= 10 ? sp - 18.0 : 9.0 + 3.0 * level;
        else if (IsSummoner(job)) sp += Math.Floor(sp / 2 + 0.5);
        return (int)sp;
    }
}
