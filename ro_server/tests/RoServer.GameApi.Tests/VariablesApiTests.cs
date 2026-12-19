// The Variables group (PRD §5.4): scopes by prefix, names, number/text, arrays, subjects and permissions, on an
// in-memory IVariableStore (RoServer.Host connects the script layer's stores; the integration tests cover that).
using RoServer.Core.Api;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

/// <summary>Keys like ScriptVariables: the owner the prefix picks (character, account or server) and the lowercase name.</summary>
public sealed class MemoryVariableStore : IVariableStore
{
    public HashSet<int> Loaded { get; } = [];
    public Dictionary<(string Owner, string Name, uint Index), object> Values { get; } = [];

    private static string Owner(int charId, string name) => name[0] switch
    {
        '$' => "server",
        '#' when name.Length > 1 && name[1] == '#' => $"global-account-of-{charId}",
        '#' => $"account-of-{charId}",
        '@' => $"temp-{charId}",
        _ => $"char-{charId}",
    };

    private bool Ok(int charId, string name) => name[0] == '$' || Loaded.Contains(charId);
    public bool IsLoaded(int charId) => Loaded.Contains(charId);

    public long GetNum(int charId, string name, uint index) =>
        Values.TryGetValue((Owner(charId, name), name.ToLowerInvariant(), index), out var v) ? (long)v : 0;

    public byte[] GetStr(int charId, string name, uint index) =>
        Values.TryGetValue((Owner(charId, name), name.ToLowerInvariant(), index), out var v) ? (byte[])v : [];

    public bool SetNum(int charId, string name, uint index, long value)
    {
        if (!Ok(charId, name)) return false;
        var key = (Owner(charId, name), name.ToLowerInvariant(), index);
        if (value == 0) Values.Remove(key); else Values[key] = value;
        return true;
    }

    public bool SetStr(int charId, string name, uint index, byte[] value)
    {
        if (!Ok(charId, name)) return false;
        var key = (Owner(charId, name), name.ToLowerInvariant(), index);
        if (value.Length == 0) Values.Remove(key); else Values[key] = value;
        return true;
    }

    public uint ArraySize(int charId, string name)
    {
        var (owner, lower) = (Owner(charId, name), name.ToLowerInvariant());
        var keys = Values.Keys.Where(k => k.Owner == owner && k.Name == lower).Select(k => k.Index).ToList();
        return keys.Count == 0 ? 0 : keys.Max() + 1;
    }
}

public sealed class VariablesApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    private readonly MemoryVariableStore _store = new();
    private readonly IVariablesApi _vars;

    public VariablesApiTests()
    {
        _w.World.Variables = _store;
        _vars = _w.Api.Variables;
    }

    public void Dispose() => _w.Dispose();

    private Core.Units.Player Loaded(string name)
    {
        var p = _w.AddPlayer(name);
        _store.Loaded.Add(p.CharId);
        return p;
    }

    [Fact]
    public void ACharacterNumberIsReadBackWhateverTheCase()
    {
        var p = Loaded("VarsCase");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.Ok, _vars.Set(ctx, "Greeted", 7).Code);
        Assert.Equal(7, _vars.Get(ctx, "GREETED").Value);
        Assert.Equal(7, _vars.Get(ctx, "greeted").Value);
        Assert.Equal(0, _vars.Get(ctx, "greeted", 1).Value); // other index
        Assert.Equal(ResultCode.Ok, _vars.Set(ctx, "greeted", 0).Code); // 0 deletes, as in rathena
        Assert.Empty(_store.Values);
    }

    [Fact]
    public void ThePrefixPicksTheStore()
    {
        var p = Loaded("VarsScopes");
        var ctx = TestWorld.Npc(p);
        foreach (var name in new[] { "q", "@q", "#q", "##q", "$q", "$@q" }) Assert.True(_vars.Set(ctx, name, 1).Ok, name);
        Assert.Equal(
            new[] { "account-of-", "char-", "global-account-of-", "server", "server", "temp-" },
            _store.Values.Keys.Select(k => k.Owner.Replace(p.CharId.ToString(), "")).Order().ToArray());
    }

    [Fact]
    public void TextNamesEndInADollarSignAndHoldBytes()
    {
        var p = Loaded("VarsText");
        var ctx = TestWorld.Npc(p);
        var big5 = new TextBytes([0xA7, 0x41, 0xA6, 0x6E]); // 你好 in Big5, stored as given
        Assert.Equal(ResultCode.Ok, _vars.SetText(ctx, "Motto$", big5).Code);
        Assert.Equal(big5, _vars.GetText(ctx, "motto$").Value);
        Assert.Equal(ResultCode.InvalidArgument, _vars.Get(ctx, "motto$").Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.SetText(ctx, "motto", big5).Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.SetText(ctx, "motto$", new TextBytes(new byte[255])).Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.SetText(ctx, "motto$", new TextBytes([0x41, 0, 0x42])).Code);
        Assert.Equal(ResultCode.Ok, _vars.SetText(ctx, "motto$", new TextBytes(Enumerable.Repeat((byte)'a', 254).ToArray())).Code);
    }

    [Theory]
    [InlineData(".npcvar")]
    [InlineData(".@scope")]
    [InlineData("'instance")]
    [InlineData("")]
    [InlineData("$")]
    [InlineData("##")]
    [InlineData("9lives")]
    [InlineData("has space")]
    [InlineData("a-b")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456")] // 33 bytes; the key column is 32
    public void NamesTheApiCannotUseAreRefused(string name)
    {
        var ctx = TestWorld.Npc(Loaded("VarsBad" + Math.Abs(name.GetHashCode() % 1000)));
        Assert.Equal(ResultCode.InvalidArgument, _vars.Get(ctx, name).Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.Set(ctx, name, 1).Code);
        Assert.Empty(_store.Values);
    }

    [Fact] // skip_word (script.cpp:908-929) reads ISALNUM after the prefix: Nia#yagu's record is $050908_minus1_yagu
    public void APrefixedNameMayStartWithADigit()
    {
        var ctx = TestWorld.Npc(Loaded("VarsDigit"));
        Assert.Equal(ResultCode.Ok, _vars.Set(ctx, "$050908_minus1_yagu", -1).Code);
        Assert.Equal(-1, _vars.Get(ctx, "$050908_minus1_yagu").Value);
        Assert.Equal(ResultCode.Ok, _vars.SetText(ctx, "$050908_minus1_yagu$", new TextBytes([0x41])).Code);
        Assert.Equal(ResultCode.Ok, _vars.Set(ctx, "#2nd", 2).Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.Set(ctx, "2nd", 2).Code); // a bare word: a number in a script
    }

    [Fact]
    public void CharacterScopesNeedALoadedSubjectServerScopesDoNot()
    {
        var npc = new CallContext(Caller.Npc(1));
        Assert.Equal(ResultCode.NoSubject, _vars.Get(npc, "q").Code);
        Assert.Equal(ResultCode.NoSubject, _vars.Set(npc, "#q", 1).Code);
        Assert.Equal(ResultCode.Ok, _vars.Set(npc, "$Event_Round", 3).Code);
        Assert.Equal(3, _vars.Get(npc, "$event_round").Value);

        Assert.Equal(ResultCode.NotFound, _vars.Get(new CallContext(Caller.Npc(1), 987654), "q").Code); // offline
        var unloaded = _w.AddPlayer("VarsUnloaded"); // online, variables not loaded yet
        Assert.Equal(ResultCode.NotFound, _vars.Set(TestWorld.Npc(unloaded), "q", 1).Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.Get(TestWorld.Npc(Loaded("VarsIndex")), "q", -1).Code);
    }

    [Fact]
    public void WithoutAStoreTheGroupIsUnavailable()
    {
        var p = Loaded("VarsNoStore");
        _w.World.Variables = null;
        Assert.Equal(ResultCode.Unavailable, _vars.Get(TestWorld.Npc(p), "q").Code);
        Assert.Equal(ResultCode.Unavailable, _vars.Set(TestWorld.Npc(p), "$q", 1).Code);
    }

    [Fact]
    public void ArraysAreWrittenFromAStartIndexAndReadUpToTheHighestKey()
    {
        var ctx = TestWorld.Npc(Loaded("VarsArray"));
        Assert.Empty(_vars.GetArray(ctx, "Scores").Value!);
        Assert.Equal(ResultCode.Ok, _vars.SetArray(ctx, "Scores", 2, [5, 6]).Code);
        Assert.Equal([0L, 0, 5, 6], _vars.GetArray(ctx, "scores").Value!);
        Assert.Equal(6, _vars.Get(ctx, "SCORES", 3).Value);
        Assert.Equal(ResultCode.InvalidArgument, _vars.GetArray(ctx, "names$").Code);
        Assert.Equal(ResultCode.InvalidArgument, _vars.SetArray(ctx, "scores", -1, [1]).Code);
    }

    [Fact]
    public void ReadsAreOpenWritesFollowTheScriptGmControlRule()
    {
        var p = Loaded("VarsPerm");
        Assert.True(_vars.Set(TestWorld.Npc(p), "q", 4).Ok);
        CallContext As(Caller c) => new(c, p.CharId);
        Assert.Equal(4, _vars.Get(As(Caller.McpTool(McpLevel.Observe)), "q").Value);
        Assert.Equal(4, _vars.Get(As(Caller.Gm(1, 0)), "q").Value);
        Assert.Equal(ResultCode.NotPermitted, _vars.Set(As(Caller.McpTool(McpLevel.Observe)), "q", 5).Code);
        Assert.Equal(ResultCode.NotPermitted, _vars.SetText(As(Caller.Gm(1, 0)), "q$", TextBytes.From("x")).Code);
        Assert.Equal(ResultCode.NotPermitted, _vars.SetArray(As(Caller.Gm(1, 0)), "q", 0, [1]).Code);
        Assert.True(_vars.Set(As(new Caller(CallerKind.Content)), "q", 5).Ok);
        Assert.True(_vars.Set(As(Caller.Gm(1, 10)), "q", 6).Ok);
        Assert.True(_vars.Set(As(Caller.McpTool(McpLevel.Control)), "q", 7).Ok);
        Assert.Equal(7, _vars.Get(As(Caller.System), "q").Value);
    }
}
