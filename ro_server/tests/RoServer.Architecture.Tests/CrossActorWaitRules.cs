// Review I1 (src/RoServer.Core/World/MapActor.cs header): a map actor never waits for another actor; only the NPC event
// actor (WaitsOnMaps) and threads outside every actor may wait for a map. MapActor.Ask catches a violation when it happens
// (throws in Debug, logs in Release); this static audit (perf48, 05-rathena-diff §7.4) finds the code that could do it:
//  1. a member of src/ that blocks on an actor's answer (Ask or the Game API's OnMap, then GetAwaiter().GetResult(),
//     .Result or .Wait()), and
//  2. a call of the Game API helpers that block that way for any map (RunOn, OnMapOf),
// unless the member checks first whether it may wait (MayWait, MapActor.InAnyActor or WaitsOnMaps). Every other one is in
// Reviewed below with the reason it cannot run on another map's actor; a new one fails until it is guarded or reviewed.
// The text is read without comments and string literals; a member is the nearest declaration above at 4 or 8 spaces.
using System.Text;
using System.Text.RegularExpressions;

namespace RoServer.Architecture.Tests;

public sealed partial class CrossActorWaitRules
{
    private const string Subject = "waits on the subject player's map: a script runs on its attached player's map actor (IsCurrent), " +
        "a script without a player on the NPC event actor (may wait); GM commands and MCP run outside every actor";

    /// <summary>"file:member" (file relative to src/, '/' separated) -> why it cannot wait from another map's actor.</summary>
    private static readonly Dictionary<string, string> Reviewed = new(StringComparer.Ordinal)
    {
        ["RoServer.Core/Api/AdminApiService.cs:Who"] = "GM @who and MCP list_sessions only: they run outside every actor",
        ["RoServer.Core/Api/ApiServiceBase.cs:OnMapOf"] = "the helper itself: its callers are checked here (rule 2)",
        ["RoServer.Core/Api/ApiServiceBase.cs:RunOn"] = "the helper itself: its callers are checked here (rule 2)",
        ["RoServer.Core/Api/ApiServiceBase.cs:OnMapSync"] = Subject,
        ["RoServer.Core/Api/ApiServiceBase.cs:WithSubject"] = Subject,
        ["RoServer.Core/Api/CastleApiService.cs:ICastleApi.GuardianInfo"] = "guardianinfo: castle NPCs stand on the castle map (IsCurrent) and the WoE scripts run on the NPC event actor",
        ["RoServer.Core/Api/CastleApiService.cs:ICastleApi.RespawnGuild"] = "maprespawnguildid: the WoE scripts (OnAgitStart/End, the Emperium's OnAgitBreak on the castle map) run on the NPC event actor or the castle map",
        ["RoServer.Core/Api/CastleApiService.cs:ICastleApi.SpawnGuardian"] = "guardian: the WoE scripts run on the NPC event actor; the steward hiring a guardian stands on the castle map",
        ["RoServer.Core/Api/FamilyApiService.cs:IFamilyApi.WeddingEffect"] = "wedding_effect: the priest's script and the couple are on the same map; GM @marry runs outside every actor",
        ["RoServer.Core/Api/GuildApiService.cs:IGuildApi.OpenStorage"] = Subject,
        ["RoServer.Core/Api/InventoryApiService.cs:CheckWeight"] = Subject,
        ["RoServer.Core/Api/InventoryApiService.cs:Count"] = Subject,
        ["RoServer.Core/Api/InventoryApiService.cs:Give"] = Subject,
        ["RoServer.Core/Api/InventoryApiService.cs:IStorageApi.Items"] = "no caller in src/ (content modules and tests outside every actor)",
        ["RoServer.Core/Api/InventoryApiService.cs:Take"] = Subject,
        ["RoServer.Core/Api/MonsterApiService.cs:IMonsterApi.CountByEvent"] = "the synchronous form is for MCP and content modules; the mobcount command uses CountByEventAsync (Request, nobody waits)",
        ["RoServer.Core/Api/MonsterApiService.cs:IMonsterApi.KillAll"] = "GM @killmonster and MCP only: outside every actor",
        ["RoServer.Core/Api/MonsterApiService.cs:IMonsterApi.List"] = "MCP only: outside every actor",
        ["RoServer.Core/Api/MovementApiService.cs:SetSavePoint"] = Subject,
        ["RoServer.Core/Api/QuestApiService.cs:IQuestApi.Get"] = "MCP only: outside every actor",
        ["RoServer.Core/Api/WorldApiService.cs:IWorldApi.UsersInArea"] = "the synchronous form is for MCP and content modules; getareausers uses the async form",
        ["RoServer.Core/World/Spawner.cs:ReloadFile"] = "called from NpcSetup.NpcFile, which runs on the NPC event actor (WaitsOnMaps: it may wait for maps)",
    };

    [GeneratedRegex(@"\.GetAwaiter\(\)\.GetResult\(\)|\)\.Result\b|\.Wait\(")]
    private static partial Regex Blocking();

    [GeneratedRegex(@"\.Ask\s*(<[^>()]*>)?\(|\bOnMap\(")]
    private static partial Regex ActorAnswer();

    [GeneratedRegex(@"\b(RunOn|OnMapOf)\(")]
    private static partial Regex WaitingHelper();

    [GeneratedRegex(@"\bMayWait|\bInAnyActor\b|\bWaitsOnMaps\b")]
    private static partial Regex Guard();

    // A member declaration: modifiers, a return type (or a tuple), the name (an explicit interface member has a dot) and '('.
    [GeneratedRegex(@"^( {4}| {8})(?!(?:return|await|throw|new|else|case|yield|using|if|var|foreach|for|while|lock|switch|catch|goto)\b)" +
        @"(?:\[[^\]]*\]\s*)*(?:(?:public|private|protected|internal|static|async|override|virtual|sealed|readonly|unsafe|extern|new|partial)\s+)*" +
        @"(?:\([^()]*\)\??|[\w.]+(?:<[^()]*?>)?(?:\[\])?\??)\s+(?<name>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)?)\s*(?:<[^()]*?>)?\(", RegexOptions.Multiline)]
    private static partial Regex MemberDeclaration();

    private static string Src() => Path.Combine(ReferenceRules.ServerRoot(), "src");

    /// <summary>"file:member" of every unguarded wait, with the line of its first one.</summary>
    internal static SortedDictionary<string, int> UnguardedWaits()
    {
        var found = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(Src(), "*.cs", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Src(), path).Replace('\\', '/');
            if (rel.Contains("/obj/", StringComparison.Ordinal) || rel.Contains("/bin/", StringComparison.Ordinal)) continue;
            var code = Strip(File.ReadAllText(path));
            var members = MemberDeclaration().Matches(code).Select(m => (m.Index, Name: m.Groups["name"].Value)).ToList();
            if (members.Count == 0) continue;
            for (var i = 0; i < members.Count; i++)
            {
                var start = members[i].Index;
                var end = i + 1 < members.Count ? members[i + 1].Index : code.Length;
                var body = code[start..end];
                if (Guard().IsMatch(body)) continue;
                var at = -1;
                if (ActorAnswer().IsMatch(body) && Blocking().Match(body) is { Success: true } b) at = b.Index;
                if (WaitingHelper().Match(body) is { Success: true } h && (at < 0 || h.Index < at)) at = h.Index;
                if (at < 0) continue;
                var key = $"{rel}:{members[i].Name}";
                if (!found.ContainsKey(key)) found[key] = Line(code, start + at);
            }
        }
        return found;
    }

    [Fact]
    public void EveryWaitOnAnActorIsGuardedOrReviewed()
    {
        var found = UnguardedWaits();
        var unreviewed = found.Where(f => !Reviewed.ContainsKey(f.Key)).Select(f => $"{f.Key} (line {f.Value})").ToList();
        Assert.True(unreviewed.Count == 0,
            "a map actor must not wait for another actor (review I1): check MayWait / MapActor.InAnyActor first, or add the member " +
            "to CrossActorWaitRules.Reviewed with the reason it never runs on another map's actor:\n" + string.Join("\n", unreviewed));
    }

    [Fact]
    public void TheReviewedListHasNoStaleEntries()
    {
        var found = UnguardedWaits();
        var stale = Reviewed.Keys.Where(k => !found.ContainsKey(k)).ToList();
        Assert.True(stale.Count == 0, "guarded or gone, take them out of CrossActorWaitRules.Reviewed:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void TheAuditFindsAnUnguardedWait()
    {
        // the rule itself: an unguarded RunOn and a blocked Ask are found, a guarded one is not
        const string sample = """
            public sealed class Sample
            {
                public int A(MapInstance map) => RunOn(map, () => 1);
                public int B(MapInstance map) => map.Actor.Ask(() => 1).GetAwaiter().GetResult();
                public int C(MapInstance map) => MayWait(map) ? map.Actor.Ask(() => 1).Result : 0;
                public Task<int> D(MapInstance map) => map.Actor.Ask(() => 1);
            }
            """;
        var code = Strip(sample);
        var names = MemberDeclaration().Matches(code).Select(m => m.Groups["name"].Value).ToList();
        Assert.Equal(["A", "B", "C", "D"], names);
        var body = (string n) => code[code.IndexOf(" " + n + "(", StringComparison.Ordinal)..];
        Assert.Matches(WaitingHelper(), body("A").Split('\n')[0]);
        Assert.Matches(ActorAnswer(), body("B").Split('\n')[0]);
        Assert.Matches(Blocking(), body("B").Split('\n')[0]);
        Assert.Matches(Guard(), body("C").Split('\n')[0]);
        Assert.DoesNotMatch(Blocking(), body("D").Split('\n')[0]);
    }

    private static int Line(string code, int index) => code.AsSpan(0, index).Count('\n') + 1;

    /// <summary>The code with comments and the insides of string and char literals blanked (same length, newlines kept).</summary>
    internal static string Strip(string s)
    {
        var o = new StringBuilder(s);
        var i = 0;
        void Blank(int from, int to)
        {
            for (var k = from; k < to && k < o.Length; k++) if (o[k] != '\n') o[k] = ' ';
        }
        while (i < s.Length)
        {
            if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                var e = s.IndexOf('\n', i);
                if (e < 0) e = s.Length;
                Blank(i, e);
                i = e;
            }
            else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                var e = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                e = e < 0 ? s.Length : e + 2;
                Blank(i, e);
                i = e;
            }
            else if (s[i] == '"' && i + 2 < s.Length && s[i + 1] == '"' && s[i + 2] == '"')
            {
                var e = s.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
                e = e < 0 ? s.Length : e + 3;
                Blank(i + 1, e - 1);
                i = e;
            }
            else if (s[i] == '"' || (s[i] is '@' or '$' && i + 1 < s.Length && (s[i + 1] == '"' || s[i + 1] is '@' or '$' && i + 2 < s.Length && s[i + 2] == '"')))
            {
                var verbatim = false;
                while (s[i] != '"') { verbatim |= s[i] == '@'; i++; }
                var j = i + 1;
                while (j < s.Length)
                {
                    if (verbatim && s[j] == '"' && j + 1 < s.Length && s[j + 1] == '"') { j += 2; continue; }
                    if (!verbatim && s[j] == '\\') { j += 2; continue; }
                    if (s[j] == '"' || (!verbatim && s[j] == '\n')) break;
                    j++;
                }
                Blank(i + 1, j);
                i = j + 1;
            }
            else if (s[i] == '\'')
            {
                var j = i + 1;
                while (j < s.Length && s[j] != '\'' && s[j] != '\n') j += s[j] == '\\' ? 2 : 1;
                Blank(i + 1, j);
                i = j + 1;
            }
            else i++;
        }
        return o.ToString();
    }
}
