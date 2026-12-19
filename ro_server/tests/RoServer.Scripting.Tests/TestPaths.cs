namespace RoServer.Scripting.Tests;

/// <summary>Locations of ro_server, the rathena junction (F10) and build/ (F8).</summary>
internal static class TestPaths
{
    public static string ServerRoot { get; } = FindServerRoot();
    public static string RathenaRoot => Path.Combine(ServerRoot, "rathena");
    public static string ImportRoot => Path.Combine(ServerRoot, "data", "import");
    public static string BuildDir => Path.Combine(Path.GetDirectoryName(ServerRoot)!, "build", "script-check");

    private static string FindServerRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ro_server", "RoServer.slnx");
            if (File.Exists(candidate)) return Path.GetDirectoryName(candidate)!;
        }
        throw new DirectoryNotFoundException("ro_server/RoServer.slnx not found");
    }
}
