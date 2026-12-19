// A collectible AssemblyLoadContext for content assemblies (PRD §3.2 #31). Assemblies are read
// into memory, so the build can overwrite the files while the server runs. RoServer.GameApi
// always comes from the server's own context: content and server must share its types.
using System.Reflection;
using System.Runtime.Loader;

namespace RoServer.Scripting.ContentHost;

internal sealed class ContentLoadContext(string folder) : AssemblyLoadContext($"content:{folder}", isCollectible: true)
{
    /// <summary>Assemblies content shares with the server; never loaded from the content folder.</summary>
    internal static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase) { "RoServer.GameApi" };

    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is null || Shared.Contains(name.Name)) return null;
        var file = Path.Combine(folder, name.Name + ".dll");
        return File.Exists(file) ? LoadFile(file) : null; // everything else from the server's context
    }

    internal Assembly LoadFile(string dll)
    {
        using var image = new MemoryStream(File.ReadAllBytes(dll));
        var pdb = Path.ChangeExtension(dll, ".pdb");
        if (!File.Exists(pdb)) return LoadFromStream(image);
        using var symbols = new MemoryStream(File.ReadAllBytes(pdb));
        return LoadFromStream(image, symbols);
    }
}
