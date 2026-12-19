// Skill trees: db/re/skill_tree.yml and its imports. Ported from rathena src/map/pc.cpp
// SkillTreeDatabase::parseBodyNode 13422-13630 and loadingFinished 13632-13700
// (commit 1c33058), GPL-3.0. Inherit copies the listed jobs' own trees once
// (one level), skills already in the job's tree win, and MaxLevel 0 removes a skill.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>struct s_skill_tree_entry.</summary>
public sealed class SkillTreeEntry
{
    public int SkillId { get; init; }
    public int MaxLevel { get; set; }
    public int BaseLevel { get; set; }
    public int JobLevel { get; set; }
    /// <summary>Required skill id to level.</summary>
    public Dictionary<int, int> Need { get; } = new();
    public bool ExcludeInherit { get; set; }
}

public sealed class SkillTreeDb
{
    private sealed class Tree
    {
        public readonly List<int> Inherit = [];
        // Insertion order matters for pc_calc_skilltree's passes only through the result, not the order.
        public readonly Dictionary<int, SkillTreeEntry> Skills = new();
    }

    private readonly Dictionary<int, Tree> _trees = new();

    /// <summary>The skills of a job (skill_tree_db.find(job)->skills); empty when the job has no tree.</summary>
    public IReadOnlyDictionary<int, SkillTreeEntry> Of(int jobId) =>
        _trees.TryGetValue(jobId, out var t) ? t.Skills : new Dictionary<int, SkillTreeEntry>();

    /// <summary>skill_tree_get_max (pc.cpp): the job's tree maximum, else the skill's MaxLevel.</summary>
    public int MaxLevel(int skillId, int jobId, SkillDb skills) =>
        _trees.TryGetValue(jobId, out var t) && t.Skills.TryGetValue(skillId, out var e) ? e.MaxLevel : skills.Get(skillId)?.MaxLevel ?? 0;

    public static SkillTreeDb Load(RathenaPaths paths, SkillDb skills, JobDb jobs)
    {
        var db = new SkillTreeDb();
        foreach (var node in Bodies(paths, "db/skill_tree.yml", "SKILL_TREE_DB")) // db/skill_tree.yml imports db/re/ (Renewal), then db/import/
            db.Parse(node, skills, jobs);
        db.Finish(jobs);
        return db;
    }

    // Ported from rathena src/map/pc.cpp:13422-13630 (commit 1c33058), GPL-3.0
    private void Parse(YamlMappingNode node, SkillDb skills, JobDb jobs)
    {
        if (Str(node, "Job") is not { } jobName || !jobs.JobIds.TryGetValue("JOB_" + jobName, out var jobId) || jobs.Get(jobId) is null) return;
        if (!_trees.TryGetValue(jobId, out var tree)) _trees[jobId] = tree = new Tree();
        foreach (var (name, on) in Flags(node, "Inherit"))
        {
            if (!jobs.JobIds.TryGetValue("JOB_" + name, out var inherit)) return;
            if (!on) tree.Inherit.Remove(inherit);
            else if (!tree.Inherit.Contains(inherit)) tree.Inherit.Add(inherit);
        }
        if (!node.Children.TryGetValue(new YamlScalarNode("Tree"), out var t) || t is not YamlSequenceNode list) return;
        var job = jobs.Get(jobId)!;
        foreach (var it in list.Children.OfType<YamlMappingNode>())
        {
            if (Str(it, "Name") is not { } skillName) return;
            var skillId = skills.IdOf(skillName);
            if (skillId == 0) return;
            if (!tree.Skills.TryGetValue(skillId, out var entry)) entry = new SkillTreeEntry { SkillId = skillId };
            if (!Has(it, "MaxLevel")) return;
            entry.MaxLevel = Math.Min(Int(it, "MaxLevel"), skills.Get(skillId)!.MaxLevel);
            if (Has(it, "BaseLevel")) entry.BaseLevel = Math.Min(Int(it, "BaseLevel"), job.MaxBaseLevel);
            if (Has(it, "JobLevel")) entry.JobLevel = Math.Min(Int(it, "JobLevel"), job.MaxJobLevel);
            if (it.Children.TryGetValue(new YamlScalarNode("Requires"), out var r) && r is YamlSequenceNode reqs)
                foreach (var req in reqs.Children.OfType<YamlMappingNode>())
                {
                    if (Str(req, "Name") is not { } reqName) return;
                    var reqId = skills.IdOf(reqName);
                    if (reqId == 0) return;
                    var lv = Math.Min(Int(req, "Level"), skills.Get(reqId)!.MaxLevel);
                    if (lv == 0) { entry.Need.Remove(reqId); continue; }
                    entry.Need[reqId] = lv;
                }
            if (Has(it, "Exclude")) entry.ExcludeInherit = Bool(it, "Exclude");
            tree.Skills[skillId] = entry;
        }
    }

    // Ported from rathena src/map/pc.cpp:13632-13700 (commit 1c33058), GPL-3.0
    private void Finish(JobDb jobs)
    {
        var added = new Dictionary<int, Dictionary<int, SkillTreeEntry>>();
        foreach (var (jobId, tree) in _trees)
        {
            if (tree.Inherit.Count == 0) continue;
            var job = jobs.Get(jobId);
            var merged = new Dictionary<int, SkillTreeEntry>();
            foreach (var inheritJob in tree.Inherit)
            {
                if (!_trees.TryGetValue(inheritJob, out var from)) continue;
                foreach (var (id, e) in from.Skills)
                {
                    if (e.ExcludeInherit || tree.Skills.ContainsKey(id)) continue;
                    merged[id] = e;
                    if (job is not null)
                    {
                        if (e.BaseLevel > job.MaxBaseLevel) e.BaseLevel = job.MaxBaseLevel;
                        if (e.JobLevel > job.MaxJobLevel) e.JobLevel = job.MaxJobLevel;
                    }
                }
            }
            if (merged.Count > 0) added[jobId] = merged;
        }
        foreach (var (jobId, merged) in added)
            foreach (var (id, e) in merged)
                _trees[jobId].Skills.TryAdd(id, e);
        foreach (var tree in _trees.Values)
            foreach (var id in tree.Skills.Where(kv => kv.Value.MaxLevel == 0).Select(kv => kv.Key).ToList())
                tree.Skills.Remove(id);
    }
}
