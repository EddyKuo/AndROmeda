// The command line of the ro_server tools: "--name value" options, "--flag" switches and positional arguments, plus
// the search for repo files (the packet length table, the MCP info file) from the working or the program folder up.
namespace RoServer.Tooling;

public sealed class CliArgs(string[] args)
{
    /// <summary>The packet length table, relative to the ro_server folder.</summary>
    public static readonly string LengthsTable = Path.Combine("protocol", "packet_lengths_20260219.txt");

    public IReadOnlyList<string> All => args;

    /// <summary>The value after name (its first occurrence), or fallback when name is missing or last.</summary>
    public string Get(string name, string fallback)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }

    public int GetInt(string name, int fallback)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? int.Parse(args[i + 1]) : fallback;
    }

    /// <summary>name is on the command line (a switch, or an option given with or without its value).</summary>
    public bool Has(string name) => Array.IndexOf(args, name) >= 0;

    /// <summary>The value after name, or null when it is empty or not given.</summary>
    public string? GetOrNull(string name) => Get(name, "") is { Length: > 0 } v ? v : null;

    /// <summary>The comma-separated values of name, trimmed, empty ones left out.</summary>
    public IReadOnlyList<string> GetList(string name) =>
        Get(name, "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>The arguments that are neither options (--x) nor the value of one of withValue.</summary>
    public List<string> Positionals(IReadOnlyCollection<string> withValue)
    {
        var positional = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (withValue.Contains(args[i])) { i++; continue; }
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) positional.Add(args[i]);
        }
        return positional;
    }

    /// <summary>--lengths, or the length table found up from the working folder, then the program folder.</summary>
    public string LengthsFile(bool programFolderFirst = false) => Get("--lengths", FindUp(LengthsTable, programFolderFirst));

    /// <summary>
    /// relative under the nearest folder that has it, going up from the working folder and then from the program folder
    /// (programFolderFirst: the other way round); relative itself when neither has it.
    /// </summary>
    public static string FindUp(string relative, bool programFolderFirst = false)
    {
        var starts = programFolderFirst
            ? new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() }
            : new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (var start in starts)
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate)) return candidate;
            }
        return relative;
    }
}
