// job_noenter_map.txt: jobs kept out of map zones (rathena s_job_info::noenter_map).
// Ported from rathena src/map/pc.cpp:14413-14446 pc_readdb_job_noenter_map and the sv_readdb call at 14621
// (db/re/ then db/import/, later lines win), commit 1c33058, GPL-3.0.
namespace RoServer.Core.Data;

public sealed class JobNoEnterMap
{
    public static readonly JobNoEnterMap Empty = new();

    private readonly Dictionary<int, (int Zone, int GroupLv)> _jobs = new();

    /// <summary>noenter_map of a job: zone bits (1 normal, 2 PvP, 4 GvG, 8 BG, 16 WoE:TE, the rest restricted zones) and the group level that bypasses it.</summary>
    public (int Zone, int GroupLv) Get(int jobId) => _jobs.GetValueOrDefault(jobId);

    public static JobNoEnterMap Load(RathenaPaths paths, JobDb jobs, IReadOnlyDictionary<string, int> jobConstants, Action<string>? log = null)
    {
        var db = new JobNoEnterMap();
        foreach (var rel in new[] { "db/re/job_noenter_map.txt", "db/import/job_noenter_map.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                var cols = line.Split(',');
                if (cols.Length < 3) continue; // sv_readdb: 3 columns
                var name = cols[0].Trim();
                int classId;
                if (name.Length > 0 && char.IsDigit(name[0])) classId = Atoi(name);
                else if (!jobConstants.TryGetValue(name.StartsWith("JOB_", StringComparison.Ordinal) ? name[4..] : name, out classId)
                    && !jobConstants.TryGetValue(name, out classId))
                {
                    log?.Invoke($"pc_readdb_job_noenter_map: Invalid job {name} specified.");
                    continue;
                }
                if (jobs.Get(classId) is null)
                {
                    log?.Invoke($"pc_readdb_job_noenter_map: Invalid job {classId} specified.");
                    continue;
                }
                db._jobs[classId] = (Atoi(cols[1]), Atoi(cols[2]));
            }
        }
        return db;
    }

    /// <summary>atoi: leading digits (with sign), 0 when none.</summary>
    private static int Atoi(string s)
    {
        s = s.Trim();
        var i = 0;
        var neg = false;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) neg = s[i++] == '-';
        long v = 0;
        while (i < s.Length && char.IsDigit(s[i]) && v < int.MaxValue) v = v * 10 + (s[i++] - '0');
        return (int)(neg ? -v : Math.Min(v, int.MaxValue));
    }
}
