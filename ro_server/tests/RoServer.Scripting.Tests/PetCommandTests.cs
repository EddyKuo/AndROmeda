// Pet commands through ItemScriptRunner with a fake Pet group (M5): what pet / catchpet, bpet, makepet and
// getpetinfo pass to the Game API, and the Poring's pet_db bonus script reading the intimacy.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class PetCommandTests
{
    private const int CharId = 150001;
    private static readonly Lazy<ScriptEnvironment> Env = new(() => ScriptEnvironment.Load(TestPaths.RathenaRoot));

    private sealed class Fixture
    {
        public FakeGroup Pet { get; }
        public List<StatusModifier> Modifiers { get; } = [];
        public List<string> Log { get; } = [];
        public ItemScriptRunner Runner { get; }
        public PetInfo? Info { get; set; }

        public Fixture()
        {
            var (pet, pf) = FakeGroup.Create<IPetApi>();
            var (status, sf) = FakeGroup.Create<IStatusApi>();
            var (game, gf) = FakeGroup.Create<IGameApi>();
            Pet = pf;
            gf.Handlers["get_Pet"] = _ => pet;
            gf.Handlers["get_Status"] = _ => status;
            sf.Handlers["AddModifier"] = a =>
            {
                Modifiers.Add((StatusModifier)a[1]!);
                return ApiResult.Success;
            };
            pf.Handlers["StartCapture"] = a => (int)a[1]! == 99 ? ResultCode.NotFound : ApiResult.Success;
            pf.Handlers["OpenEggList"] = _ => ApiResult.Success;
            pf.Handlers["Make"] = a => (int)a[1]! == 1002 ? ApiResult.Success : ResultCode.NotFound;
            pf.Handlers["GetInfo"] = _ => Info is { } i ? ApiResult<PetInfo>.Success(i) : ResultCode.NotFound;
            Runner = new ItemScriptRunner(Env.Value, game, seed: 1) { Log = Log.Add };
        }

        public RunResult Run(string script, int itemId = 619, ItemScriptRunKind kind = ItemScriptRunKind.Use) =>
            Runner.Run(new ItemScriptContext(CharId, itemId, kind, script));
    }

    private static PetInfo Poring(int intimacy) =>
        new(7, 1002, "Poring", intimacy, 100, false, 1, 110_000_123, 9001, 531, 0, false, new MapPosition("prontera", 150, 150));

    [Fact]
    public void PetUsesTheItemBeingUsedAsTheLure()
    {
        var f = new Fixture();
        Assert.Equal(RunStatus.Ended, f.Run("pet;").Status);
        Assert.Equal(RunStatus.Ended, f.Run("catchpet 620,1;").Status);
        var calls = f.Pet.Calls.Where(c => c.Method == "StartCapture").ToList();
        Assert.Equal((CharId, 619, PetCatchMode.Normal), (((CallContext)calls[0].Args[0]!).Subject, (int)calls[0].Args[1]!, (PetCatchMode)calls[0].Args[2]!));
        Assert.Equal((620, PetCatchMode.UniversalNoBoss), ((int)calls[1].Args[1]!, (PetCatchMode)calls[1].Args[2]!));
        // an unknown lure is an error (SCRIPT_CMD_FAILURE)
        f.Run("pet 99;");
        Assert.Contains(f.Log, l => l.Contains("Invalid lure item ID 99"));
    }

    [Fact]
    public void BpetAndMakepet()
    {
        var f = new Fixture();
        Assert.Equal(RunStatus.Ended, f.Run("bpet;", itemId: 643).Status);
        Assert.Single(f.Pet.Calls, c => c.Method == "OpenEggList");
        f.Run("makepet 1002;");
        Assert.Equal(1002, (int)f.Pet.Calls.Single(c => c.Method == "Make").Args[1]!);
        f.Run("makepet 1001;");
        Assert.Contains(f.Log, l => l.Contains("failed to create a pet with mob id 1001"));
    }

    [Fact]
    public void GetpetinfoReadsThePetOrGivesZeroAndNull()
    {
        var f = new Fixture();
        f.Run("""
            .@i = getpetinfo(PETINFO_INTIMATE);
            .@n$ = getpetinfo(PETINFO_NAME);
            if (.@i == 0 && .@n$ == "null") bonus bLuk,1;
            """, kind: ItemScriptRunKind.Bonus);
        Assert.Equal(1, f.Modifiers.Single().Values.Single());
        f.Modifiers.Clear();
        f.Info = Poring(900);
        f.Run("""
            if (getpetinfo(PETINFO_ID) == 7 && getpetinfo(PETINFO_CLASS) == 1002 && getpetinfo(PETINFO_NAME) == "Poring"
                && getpetinfo(PETINFO_HUNGRY) == 100 && getpetinfo(PETINFO_EGGID) == 9001 && getpetinfo(PETINFO_FOODID) == 531
                && getpetinfo(PETINFO_BLOCKID) == 110000123 && getpetinfo(PETINFO_LEVEL) == 1 && getpetinfo(PETINFO_RENAMED) == 0)
                bonus bLuk,2;
            """, kind: ItemScriptRunKind.Bonus);
        Assert.Equal(2, f.Modifiers.Single().Values.Single());
    }

    [Theory]
    [InlineData(500, 0)]   // below Cordial: nothing
    [InlineData(800, 2)]   // Cordial: bCritical 1, bLuk 2
    [InlineData(950, 3)]   // Loyal: bCritical 1, bLuk 3
    public void PoringPetBonusFollowsIntimacy(int intimacy, int luk)
    {
        var script = File.ReadAllText(Path.Combine(TestPaths.RathenaRoot, "db", "re", "pet_db.yml")).Replace("\r\n", "\n");
        var start = script.IndexOf("  - Mob: PORING\n", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var body = script[(script.IndexOf("Script: >", start, StringComparison.Ordinal) + "Script: >".Length)..script.IndexOf("    Evolution:", start, StringComparison.Ordinal)];
        var f = new Fixture { Info = Poring(intimacy) };
        Assert.Equal(RunStatus.Ended, f.Run(body, itemId: 0, kind: ItemScriptRunKind.Bonus).Status);
        const int SpLuk = 18;
        Assert.Equal(luk, f.Modifiers.Where(m => m.Type == SpLuk).Sum(m => m.Values.Single()));
    }
}
