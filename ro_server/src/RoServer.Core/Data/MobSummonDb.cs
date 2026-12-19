// db/mob_summon.yml (with its Renewal and import files): the random monster groups (dead branch, poring box ...).
// Ported from rathena src/map/mob.cpp:6218-6309 MobSummonDatabase::parseBodyNode and 506-546 mob_get_random_id,
// src/map/mob.hpp:123-142 e_random_monster / e_random_monster_flags (commit 1c33058), GPL-3.0.
// Left out: clones (mob_is_clone is always false here).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class MobSummonDb
{
    /// <summary>e_random_monster.</summary>
    public const int BranchOfDeadTree = 0, PoringBox = 1, BloodyDeadBranch = 2, RedPouchOfSurprise = 3, ClassChange = 4, TaekwonMission = 5, Max = 6;

    /// <summary>e_random_monster_flags.</summary>
    [Flags]
    public enum Rmf { None = 0, DbRate = 0x01, CheckMobLv = 0x02, MobNotBoss = 0x04, MobNotSpawn = 0x08, MobNotPlant = 0x10, All = 0xFF }

    private static readonly string[] GroupNames = ["BRANCH_OF_DEAD_TREE", "PORING_BOX", "BLOODY_DEAD_BRANCH", "RED_POUCH_OF_SURPRISE", "CLASSCHANGE", "TAEKWON_MISSION"];

    private sealed class Group
    {
        public int DefaultMobId;
        /// <summary>mob id to rate; the list keeps the insertion order (umap_random picks uniformly).</summary>
        public readonly List<(int MobId, int Rate)> List = [];
    }

    private readonly Dictionary<int, Group> _groups = new();
    private readonly MobDb _mobs;

    private MobSummonDb(MobDb mobs) => _mobs = mobs;

    public static MobSummonDb Empty { get; } = new(new MobDb());

    public static MobSummonDb Load(RathenaPaths paths, MobDb mobs, Action<string>? warn = null)
    {
        var db = new MobSummonDb(mobs);
        foreach (var n in Bodies(paths, "db/mob_summon.yml", "MOB_SUMMONABLE_DB"))
            db.Parse(n, warn);
        return db;
    }

    private void Parse(YamlMappingNode node, Action<string>? warn)
    {
        if (Str(node, "Group") is not { } groupName) return;
        var id = Array.FindIndex(GroupNames, g => string.Equals(g, groupName, StringComparison.OrdinalIgnoreCase)); // script_get_constant("MOBG_" + name)
        if (id < 0)
        {
            warn?.Invoke($"mob_summon: Invalid monster group {groupName}.");
            return;
        }
        var exists = _groups.TryGetValue(id, out var summon);
        if (!exists)
        {
            if (!Has(node, "Default")) return;
            summon = new Group();
        }
        if (Str(node, "Default") is { } def)
        {
            if (_mobs.Get(def) is not { } mob)
            {
                warn?.Invoke($"mob_summon: Unknown mob {def}.");
                return;
            }
            summon!.DefaultMobId = mob.Id;
        }
        if (node.Children.TryGetValue(new YamlScalarNode("Summon"), out var list) && list is YamlSequenceNode seq)
        {
            foreach (var it in seq.Children.OfType<YamlMappingNode>())
            {
                if (!Has(it, "Mob") || !Has(it, "Rate")) continue;
                var name = Str(it, "Mob")!;
                if (_mobs.Get(name) is not { } mob)
                {
                    warn?.Invoke($"mob_summon: Unknown mob {name}.");
                    continue;
                }
                var rate = Int(it, "Rate");
                var i = summon!.List.FindIndex(e => e.MobId == mob.Id);
                if (rate == 0)
                {
                    if (i < 0) warn?.Invoke($"mob_summon: Failed to remove {name}, the monster doesn't exist in group {groupName}.");
                    else summon.List.RemoveAt(i);
                    continue;
                }
                if (i < 0) summon.List.Add((mob.Id, rate));
                else summon.List[i] = (mob.Id, rate);
            }
        }
        if (!exists) _groups[id] = summon!;
    }

    /// <summary>
    /// mob_get_random_id: a monster of the group, picked up to 3 x list size times; the group's default when none
    /// qualifies; 0 for an unknown or empty group. hasSpawn answers mob_has_spawn for RMF_MOB_NOT_SPAWN.
    /// </summary>
    public int RandomId(int type, Rmf flag, int lv, IRandom rnd, Func<int, bool>? hasSpawn = null, Action<string>? error = null)
    {
        if (type == BloodyDeadBranch && (flag & Rmf.MobNotBoss) != 0) flag &= ~Rmf.MobNotBoss;
        if (!_groups.TryGetValue(type, out var summon))
        {
            error?.Invoke($"mob_get_random_id: Invalid type ({type}) of random monster.");
            return 0;
        }
        if (summon.List.Count == 0)
        {
            error?.Invoke($"mob_get_random_id: Random monster type {type} is not defined.");
            return 0;
        }
        for (var i = 0; i < summon.List.Count * 3; i++)
        {
            var entry = summon.List[rnd.Next(summon.List.Count)];
            var mob = _mobs.Get(entry.MobId);
            if (mob is null
                || ((flag & Rmf.DbRate) != 0 && entry.Rate < 1000000 && entry.Rate <= rnd.Next(1000000))
                || ((flag & Rmf.CheckMobLv) != 0 && lv < mob.Level)
                || ((flag & Rmf.MobNotBoss) != 0 && (mob.Mode & MobMode.StatusImmune) != 0)
                || ((flag & Rmf.MobNotSpawn) != 0 && !(hasSpawn?.Invoke(entry.MobId) ?? true))
                || ((flag & Rmf.MobNotPlant) != 0 && (mob.Mode & (MobMode.IgnoreMelee | MobMode.IgnoreMagic | MobMode.IgnoreRanged | MobMode.IgnoreMisc)) != 0))
                continue;
            return entry.MobId;
        }
        if (_mobs.Get(summon.DefaultMobId) is null)
        {
            error?.Invoke($"mob_get_random_id: Default monster is not defined for type {type}.");
            return 0;
        }
        return summon.DefaultMobId;
    }
}
