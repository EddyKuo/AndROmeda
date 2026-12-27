// ro_server's own NPC that changes to the fourth job without the quest (data/import/npc/fourth_job_tw.txt), run over fake
// Game API groups: whom it takes, what it asks for and what it does. Conditions: docs/5-research/53-server/536. Not in twRO or rAthena
// (227-csharp-server-prd.md 「刻意不同」).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class FourthJobNpcTests
{
    private const int Necklace = 490087;
    private const long Upper = 0x100000, Third = 0x1000; // EAJL_UPPER, EAJL_THIRD
    private const int Riding = 0x20, Madogear = 0x00400000, WugRider = 0x00200000, Dragon = 0x00080000, Falcon = 0x10;

    /// <summary>Class now, class after, base level, job level (the third jobs of the TaeKwon line go by their own).</summary>
    public static TheoryData<int, int, int, int> Changes => new()
    {
        { 4060, 4252, 200, 70 }, // Rune Knight → Dragon Knight
        { 4073, 4258, 200, 70 }, // Royal Guard → Imperial Guard
        { 4061, 4255, 200, 70 }, // Warlock → Arch Mage
        { 4074, 4261, 200, 70 }, // Sorcerer → Elemental Master
        { 4062, 4257, 200, 70 }, // Ranger → Windhawk
        { 4075, 4263, 200, 70 }, // Minstrel → Troubadour
        { 4076, 4264, 200, 70 }, // Wanderer → Trouvere
        { 4063, 4256, 200, 70 }, // Arch Bishop → Cardinal
        { 4077, 4262, 200, 70 }, // Sura → Inquisitor
        { 4064, 4253, 200, 70 }, // Mechanic → Meister
        { 4078, 4259, 200, 70 }, // Genetic → Biolo
        { 4065, 4254, 200, 70 }, // Guillotine Cross → Shadow Cross
        { 4079, 4260, 200, 70 }, // Shadow Chaser → Abyss Chaser
        { 4239, 4302, 200, 70 }, // Star Emperor → Sky Emperor
        { 4240, 4303, 200, 70 }, // Soul Reaper → Soul Ascetic
        { 4211, 4304, 200, 70 }, // Kagerou → Shinkiro
        { 4212, 4305, 200, 70 }, // Oboro → Shiranui
        { 4215, 4306, 200, 70 }, // Rebellion → Night Watch
        { 4190, 4307, 200, 70 }, // Expanded Super Novice → Hyper Novice
        { 4218, 4308, 200, 60 }, // Summoner → Spirit Handler
        { 4047, 4239, 99, 50 }, // Star Gladiator → Star Emperor
        { 4049, 4240, 99, 50 }, // Soul Linker → Soul Reaper
    };

    private static readonly Lazy<string> Body = new(() =>
    {
        var file = Path.Combine(TestPaths.ImportRoot, "npc", "fourth_job_tw.txt");
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(file)).Replace("\r\n", "\n"); // a script holds bytes
        return text[text.IndexOf("4_F_VALKYRIE2,{", StringComparison.Ordinal)..]["4_F_VALKYRIE2,".Length..].TrimEnd();
    });

    private sealed class Visitor
    {
        public CommandEnv Env { get; } = new();
        public int Class, Base = 200, Job = 70, Points, Options;
        public bool Mounting, Room = true;
        public List<int> Became { get; } = [];
        public List<ItemAmount> Got { get; } = [];

        public Visitor(int job)
        {
            Class = job;
            PlayerInfo Info() => Env.T.Info() with { Class = Class, BaseLevel = Base, JobLevel = Job };
            Env.On("Player", "Get", _ => ApiResult<PlayerInfo>.Success(Info()));
            Env.On("Player", "GetDetail", _ => ApiResult<PlayerDetail>.Success(new PlayerDetail(Info(), 9, 8, 7, 6, 5, 4, 0, Points, 0, false, 120, 2400, [])));
            Env.On("Unit", "Options", _ => ApiResult<PlayerOptions>.Success(new PlayerOptions(Options, true, Mounting)));
            // pc_jobid2mapid, as far as the script asks: a third job, reborn or not
            Env.On("World", "JobMapId", a => ApiResult<long>.Success((int)a[1]! switch { >= 4060 and <= 4065 or >= 4073 and <= 4079 => Upper | Third, >= 4054 and <= 4072 => Third, _ => 0L }));
            Env.On("Inventory", "FindItem", a => (string)a[1]! == "490087" ? ApiResult<int>.Success(Necklace) : (ApiResult<int>)ResultCode.NotFound);
            Env.On("Inventory", "CheckWeight", _ => ApiResult<WeightCheck>.Success(new WeightCheck(Room, 120, 2400, Room ? 50 : 0)));
            Env.On("Inventory", "Give", a => { Got.Add((ItemAmount)a[1]!); return ApiResult.Success; });
            Env.On("Skill", "JobChange", a => { Class = (int)a[1]!; Became.Add(Class); return ApiResult.Success; });
            Env.Ok("Npc", "Effect");
        }

        public IEnumerable<string> Said => Env.T.Dialog.Log.Select(l => Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(l)));

        public Visitor Click() { Env.Click(Body.Value); return this; }

        /// <summary>Reads on to the question; the whole talk has one.</summary>
        public Visitor ToTheQuestion()
        {
            Click();
            while (Env.T.Dialog.Waiting == "next") Env.T.Answer(ApiResult.Success);
            Assert.Equal("menu", Env.T.Dialog.Waiting);
            return this;
        }

        public void Refused(params string[] why)
        {
            Click();
            while (Env.T.Dialog.Waiting == "next") Env.T.Answer(ApiResult.Success);
            Assert.Equal("close", Env.T.Dialog.Waiting);
            foreach (var part in why) Assert.Contains(Said, l => l.Contains(part, StringComparison.Ordinal));
            Assert.Empty(Became);
            Assert.Empty(Got);
            Assert.Empty(Env.Errors);
        }
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void AfterOneQuestionItChangesTheJob(int from, int to, int baseLevel, int jobLevel)
    {
        var v = new Visitor(from) { Base = baseLevel, Job = jobLevel }.ToTheQuestion();
        Assert.Single(v.Said, l => l == "menu 是，現在就轉職:我再想想");
        Assert.Empty(v.Became);
        v.Env.T.Answer(ApiResult<int>.Success(1));
        Assert.Equal([to], v.Became);
        Assert.Equal(to >= 4252 ? [new ItemAmount(Necklace, 1)] : [], v.Got); // the quests of the two third jobs give nothing
        Assert.Equal("close", v.Env.T.Dialog.Waiting);
        Assert.Empty(v.Env.Errors);
    }

    [Theory]
    [MemberData(nameof(Changes))]
    public void OneLevelShortIsNotEnough(int from, int to, int baseLevel, int jobLevel)
    {
        _ = to;
        new Visitor(from) { Base = baseLevel - 1, Job = jobLevel }.Refused($"基本等級要 {baseLevel}，你現在是 {baseLevel - 1}");
        new Visitor(from) { Base = baseLevel, Job = jobLevel - 1 }.Refused($"職業等級要 {jobLevel}，你現在是 {jobLevel - 1}");
    }

    [Fact]
    public void EverythingThatIsMissingIsSaidAtOnce() =>
        new Visitor(4060) { Base = 150, Job = 60, Points = 7, Options = Dragon, Room = false }
            .Refused("基本等級要 200", "職業等級要 70", "還有 7 點", "要先下坐騎", "背包要空一格");

    [Theory]
    [InlineData(Riding)]
    [InlineData(Dragon)]
    [InlineData(Madogear)]
    [InlineData(WugRider)]
    public void ARiderHasToDismount(int option) => new Visitor(4060) { Options = option }.Refused("要先下坐騎");

    [Fact]
    public void AMountOfAnyJobCountsToo() => new Visitor(4063) { Mounting = true }.Refused("要先下坐騎");

    /// <summary>Only what one rides: twRO's quests let falcon, warg and cart stay.</summary>
    [Fact]
    public void AFalconAndACartMayStay() => new Visitor(4062) { Options = Falcon }.ToTheQuestion();

    [Theory]
    [InlineData(4054, "轉生過")] // Rune Knight that was not reborn
    [InlineData(4072, "轉生過")]
    [InlineData(4252, "已經是四轉")]
    [InlineData(4308, "已經是四轉")]
    [InlineData(0, "基本等級 200")]
    [InlineData(4008, "基本等級 200")]
    public void OthersAreToldWhomItTakes(int job, string words) => new Visitor(job).Refused(words);

    [Fact]
    public void WhoeverThinksItOverStaysWhatHeIs()
    {
        var v = new Visitor(4065).ToTheQuestion();
        v.Env.T.Answer(ApiResult<int>.Success(2));
        Assert.Equal("close", v.Env.T.Dialog.Waiting);
        Assert.Empty(v.Became);
        Assert.Empty(v.Got);
    }

    /// <summary>The question may stay open for minutes: what was asked for is looked at again.</summary>
    [Fact]
    public void WhatChangedWhileTheQuestionWasOpenCounts()
    {
        foreach (Action<Visitor> meanwhile in new Action<Visitor>[] { v => v.Room = false, v => v.Points = 1, v => v.Options = Dragon, v => v.Class = 4252 })
        {
            var v = new Visitor(4060).ToTheQuestion();
            meanwhile(v);
            v.Env.T.Answer(ApiResult<int>.Success(1));
            Assert.Empty(v.Became);
            Assert.Empty(v.Got);
            Assert.Contains(v.Said, l => l.Contains("不一樣了", StringComparison.Ordinal));
        }
    }
}
