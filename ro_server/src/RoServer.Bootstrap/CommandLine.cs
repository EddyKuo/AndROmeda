namespace RoServer.Bootstrap;

/// <summary>The options of ro_server (Host/Program.cs). A word that is none of them ends the program: until 2026-12-30 it was
/// ignored and the servers started on the database of conf/ro_server.json, which is how <c>--help</c> opened one.</summary>
public static class CommandLine
{
    public const string Usage = """
        ro_server [--config FILE] [--mcp]          run the login, char and map server (and the server MCP)
        ro_server ... --content-reload             reload the C# content and the plugins when their files change
        ro_server --migrate                        apply db/migrations and exit
        ro_server --add-account USER PASS M|F [GROUP]
        ro_server --add-char USER NAME [MAP X Y]   a novice like server/sql/03-test-account.sql
        ro_server --add-accounts PREFIX COUNT PASS [GROUP] [ITERATIONS]
                                                   PREFIX1..PREFIXCOUNT for the load bot (tools/RoServer.Bot);
                                                   those that exist are skipped
        ro_server --script-check [--script-mode dev|strict] [--json FILE]
                                                   parse every NPC file, print the report and exit; strict exits 1
                                                   when an NPC uses a command without an adapter
        ro_server --script-disasm OUTDIR [--rathena-log FILE] [--digest FILE]
                                                   write the disassembly of every script; with the log of a
                                                   map-server built with DEBUG_DISASM also compare (exit 1 on
                                                   differences), and write the digest fixture
        """;

    // With the most words that may follow each.
    private static readonly Dictionary<string, int> Options = new(StringComparer.Ordinal)
    {
        ["--config"] = 1, ["--mcp"] = 0, ["--content-reload"] = 0, ["--migrate"] = 0,
        ["--add-account"] = 4, ["--add-char"] = 5, ["--add-accounts"] = 5,
        ["--script-check"] = 0, ["--script-mode"] = 1, ["--json"] = 1,
        ["--script-disasm"] = 1, ["--rathena-log"] = 1, ["--digest"] = 1,
    };

    /// <summary>The first word that is no option and belongs to none; null when all are known.</summary>
    public static string? Unknown(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (!Options.TryGetValue(args[i], out var words)) return args[i];
            while (words-- > 0 && i + 1 < args.Count && !Options.ContainsKey(args[i + 1])) i++;
        }
        return null;
    }

    public static bool IsHelp(string word) => word is "--help" or "-h" or "-?" or "/?" or "/help";
}
