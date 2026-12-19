// Shared fixtures: rAthena data through the ro_server/rathena junction, loaded once.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public static class TestData
{
    public static string ServerRoot { get; } = FindServerRoot();

    public static RathenaPaths Paths { get; } = new(Path.Combine(ServerRoot, "rathena"), Path.Combine(ServerRoot, "data", "import"));

    private static readonly Lazy<Dictionary<string, MapCells>> _maps = new(() => MapCache.Load(Paths));
    private static readonly Lazy<ItemDb> _items = new(() => ItemDb.Load(Paths));
    public static Dictionary<string, MapCells> Maps => _maps.Value;
    public static ItemDb Items => _items.Value;
    private static readonly Lazy<JobDb> _jobs = new(() => JobDb.Load(Paths));
    private static readonly Lazy<RefineDb> _refine = new(() => RefineDb.Load(Paths));
    private static readonly Lazy<BattleConfig> _battle = new(() => BattleConfig.Load(Paths));
    public static JobDb Jobs => _jobs.Value;
    public static RefineDb Refine => _refine.Value;
    public static BattleConfig Battle => _battle.Value;
    private static readonly Lazy<MobDb> _mobs = new(() => MobDb.Load(Paths, Items, Battle));
    public static MobDb Mobs => _mobs.Value;
    public static Status.StatusCalcPort Status => new(Jobs, Items, Refine, Battle) { WeaponTypes = RathenaConstants.WeaponTypes(Paths), SizeFix = SizeFix };
    private static readonly Lazy<AttrFixDb> _attrFix = new(() => AttrFixDb.Load(Paths));
    private static readonly Lazy<SizeFixDb> _sizeFix = new(() => SizeFixDb.Load(Paths));
    public static AttrFixDb AttrFix => _attrFix.Value;
    public static SizeFixDb SizeFix => _sizeFix.Value;
    private static readonly Lazy<StatPointDb> _statPoints = new(() => StatPointDb.Load(Paths, Battle));
    private static readonly Lazy<LevelPenaltyDb> _levelPenalty = new(() => LevelPenaltyDb.Load(Paths));
    public static StatPointDb StatPoints => _statPoints.Value;
    public static LevelPenaltyDb LevelPenalty => _levelPenalty.Value;

    /// <summary>GameData from the shared tables (no maps); battle replaces the config game code reads, not the status calculation's.</summary>
    public static World.GameData Data(BattleConfig? battle = null) => new()
    {
        Items = Items, Maps = new Dictionary<string, MapCells>(), Jobs = Jobs, Refine = Refine, Battle = battle ?? Battle, Status = Status,
        AttrFix = AttrFix, SizeFix = SizeFix, StatPoints = StatPoints, LevelPenalty = LevelPenalty, Mobs = Mobs,
    };

    private static string FindServerRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ro_server", "RoServer.slnx");
            if (File.Exists(candidate)) return Path.GetDirectoryName(candidate)!;
        }
        throw new DirectoryNotFoundException("ro_server/RoServer.slnx not found above the test binaries");
    }

    /// <summary>A small map from text rows, top row = highest y; '#' blocked.</summary>
    public static MapCells Grid(params string[] rows)
    {
        var h = rows.Length;
        var w = rows[0].Length;
        var gat = new byte[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                gat[x + y * w] = rows[h - 1 - y][x] == '#' ? (byte)1 : (byte)0;
        return new MapCells("test", w, h, gat);
    }
}
