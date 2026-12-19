namespace RoServer.Protocol.Tests;

/// <summary>Finds files in the ro-research checkout from the test's working directory.</summary>
internal static class RepoPaths
{
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "protocol", "packets.yaml"))) return dir.FullName;
        throw new InvalidOperationException("ro-research root (protocol/packets.yaml) not found above " + AppContext.BaseDirectory);
    }

    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);
}
