// A10: the public surface of RoServer.GameApi as text, compared with the copy
// in git. Changing the surface without raising ApiVersion fails here.
using System.Reflection;
using System.Text;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class SnapshotTests
{
    private static string Surface()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"version {ApiVersion.Current}");
        foreach (var t in typeof(ApiVersion).Assembly.GetExportedTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            sb.AppendLine($"{(t.IsInterface ? "interface" : t.IsEnum ? "enum" : t.IsValueType ? "struct" : "class")} {t.FullName}");
            if (t.IsEnum)
            {
                foreach (var n in Enum.GetNames(t)) sb.AppendLine($"  {n}");
                continue;
            }
            var members = t.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => m is not MethodInfo { IsSpecialName: true } && m.Name != "<Clone>$")
                .Select(m => m switch
                {
                    MethodInfo mi => $"  {mi.ReturnType.Name} {mi.Name}({string.Join(", ", mi.GetParameters().Select(p => p.ParameterType.Name))})",
                    PropertyInfo pi => $"  {pi.PropertyType.Name} {pi.Name}",
                    FieldInfo fi => $"  field {fi.FieldType.Name} {fi.Name}",
                    ConstructorInfo ci => $"  ctor({string.Join(", ", ci.GetParameters().Select(p => p.ParameterType.Name))})",
                    _ => $"  {m.MemberType} {m.Name}",
                })
                .Order(StringComparer.Ordinal);
            foreach (var m in members) sb.AppendLine(m);
        }
        return sb.ToString().ReplaceLineEndings("\n");
    }

    [Fact]
    public void PublicSurfaceMatchesTheSnapshot()
    {
        var file = Path.Combine(Shared.ServerRoot, "tests", "RoServer.GameApi.Tests", "api-surface.txt");
        var now = Surface();
        if (!File.Exists(file) || Environment.GetEnvironmentVariable("RO_UPDATE_API_SNAPSHOT") == "1")
        {
            File.WriteAllText(file, now);
            if (Environment.GetEnvironmentVariable("RO_UPDATE_API_SNAPSHOT") != "1") Assert.Fail("snapshot created; commit api-surface.txt");
            return;
        }
        var saved = File.ReadAllText(file).ReplaceLineEndings("\n");
        if (saved == now) return;
        var savedVersion = saved.Split('\n')[0];
        Assert.True(savedVersion != $"version {ApiVersion.Current}",
            "The Game API surface changed but ApiVersion did not. Raise Minor (additions) or Major (changes), then run with RO_UPDATE_API_SNAPSHOT=1.");
        Assert.Fail("ApiVersion was raised; refresh the snapshot with RO_UPDATE_API_SNAPSHOT=1 and commit it.");
    }

    [Fact]
    public void CallContextDefaultsToTheCurrentVersion()
    {
        Assert.Equal(ApiVersion.Current, new CallContext(Caller.System).ApiVersion);
        Assert.Equal("0.1", new CallContext(Caller.System, ApiVersion: "0.1").ApiVersion);
        Assert.Equal(ApiVersion.Current, (new CallContext(Caller.System, 5) with { Subject = 6 }).ApiVersion);
    }
}
