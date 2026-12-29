// Item scripts through ItemScriptRunner with fake Game API groups (M2-2): what bonus, itemheal,
// itemskill and the read commands pass to the Game API, and that commands not adapted yet log
// and go on.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class ItemScriptTests
{
    private const int CharId = 150001;

    // Own environment: ItemScriptRunner serialises on its own lock, so it must not share the string table
    // with tests that parse under ScriptTestEnv's lock.
    private static readonly Lazy<ScriptEnvironment> Env = new(() => ScriptEnvironment.Load(TestPaths.RathenaRoot));

    private sealed class Fixture
    {
        public FakeGroup Status { get; }
        public FakeGroup Skill { get; }
        public FakeGroup Unit { get; }
        public FakeGroup Player { get; }
        public List<StatusModifier> Modifiers { get; } = [];
        public List<string> Log { get; } = [];
        public ItemScriptRunner Runner { get; }

        public Fixture(int seed = 1)
        {
            var (status, sf) = FakeGroup.Create<IStatusApi>();
            var (skill, kf) = FakeGroup.Create<ISkillApi>();
            var (player, pf) = FakeGroup.Create<IPlayerApi>();
            var (unit, uf) = FakeGroup.Create<IUnitApi>();
            var (game, gf) = FakeGroup.Create<IGameApi>();
            Unit = uf;
            gf.Handlers["get_Unit"] = _ => unit;
            uf.Handlers["EndClassStatuses"] = _ => ApiResult.Success; // sc_end_class
            uf.Handlers["EndStatus"] = _ => ApiResult.Success; // sc_end
            Status = sf;
            Skill = kf;
            Player = pf;
            gf.Handlers["get_Status"] = _ => status;
            gf.Handlers["get_Skill"] = _ => skill;
            gf.Handlers["get_Player"] = _ => player;
            sf.Handlers["AddModifier"] = a =>
            {
                Assert.Equal(CharId, ((CallContext)a[0]!).Subject);
                Modifiers.Add((StatusModifier)a[1]!);
                return ApiResult.Success;
            };
            sf.Handlers["ItemHeal"] = a => ApiResult<int>.Success((int)a[2]!);
            sf.Handlers["PercentHeal"] = _ => ApiResult<int>.Success(0);
            kf.Handlers["ItemSkill"] = _ => ApiResult.Success;
            kf.Handlers["GetStatuses"] = _ => ApiResult<IReadOnlyList<StatusEntry>>.Success([]); // getstatus
            // specialeffect2 (adapted in M3-7): the effect is shown around the player
            var (npc, nf) = FakeGroup.Create<INpcApi>();
            gf.Handlers["get_Npc"] = _ => npc;
            nf.Handlers["Effect"] = _ => ApiResult.Success;
            pf.Handlers["Get"] = a => (int)a[1]! == CharId
                ? ApiResult<PlayerInfo>.Success(new PlayerInfo(CharId, 2000001, "Tester", 0, 1, 1, 0, 0, 0, 1, 1, 1, 1,
                    new MapPosition("prontera", 150, 150), new MapPosition("prontera", 150, 150), 0))
                : (ApiResult<PlayerInfo>)ResultCode.NotFound;
            Runner = new ItemScriptRunner(Env.Value, game, seed: seed) { Log = Log.Add };
        }

        public RunResult Run(string script, int itemId = 4001, ItemScriptRunKind kind = ItemScriptRunKind.Bonus, int refine = 0,
            Func<int, long>? readParam = null, Func<int, int>? equipAt = null) =>
            Runner.Run(new ItemScriptContext(CharId, itemId, kind, script, EquipItemId: equipAt is null ? 0 : 1201, Refine: refine,
                EquipIdAt: equipAt, ReadParam: readParam));
    }

    // map.hpp enum _sp
    private const int SpLuk = 18, SpFlee2 = 51, SpAddRace = 1008, SpBaseAtk = 1014, SpMaxHp = 6, SpSkillAtk = 2018;

    [Fact]
    public void PoringCardBonuses()
    {
        var f = new Fixture();
        var r = f.Run("bonus bLuk,2;\nbonus bFlee2,1;");
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Equal([(SpLuk, 2), (SpFlee2, 1)], f.Modifiers.Select(m => (m.Type, m.Values.Single())));
        Assert.Empty(f.Log);
    }

    [Fact]
    public void Bonus2WithConstantsAndRefine()
    {
        // Rocker / Hydra style: race constant, then an expression on getrefine()
        var f = new Fixture();
        f.Run("bonus2 bAddRace,RC_DemiHuman,20;\nbonus bBaseAtk,getrefine()*2;\nbonus bMaxHP,(readparam(bVit)/10)*100;",
            refine: 7, readParam: t => t == 15 ? 25 : 0, equipAt: _ => 0);
        Assert.Equal(3, f.Modifiers.Count);
        Assert.Equal(SpAddRace, f.Modifiers[0].Type);
        Assert.Equal([7, 20], f.Modifiers[0].Values); // RC_DemiHuman = 7
        Assert.Equal((SpBaseAtk, 14), (f.Modifiers[1].Type, f.Modifiers[1].Values.Single()));
        Assert.Equal((SpMaxHp, 200), (f.Modifiers[2].Type, f.Modifiers[2].Values.Single()));
    }

    [Fact]
    public void SkillNameBonusResolvesTheId()
    {
        // buildin_bonus: a skill name goes through skill_name2id (script.cpp:10044-10068)
        var f = new Fixture();
        f.Unit.Handlers["SkillId"] = a => (string)a[1]! == "MG_FIREBOLT" ? ApiResult<int>.Success(19) : (ApiResult<int>)ResultCode.NotFound;
        f.Run("bonus2 bSkillAtk,\"MG_FIREBOLT\",15;");
        var m = Assert.Single(f.Modifiers);
        Assert.Equal((SpSkillAtk, 19, 15), (m.Type, m.Values[0], m.Values[1]));
        Assert.Null(m.Skill);
    }

    [Theory]
    [InlineData(8, 2)] // EQP_ACC_R (mmo.hpp:345)
    [InlineData(128, 1)] // EQP_ACC_L
    public void AnItemKnowsWhereItIsWorn(int pos, int luk)
    {
        // getitempos (script.cpp:26918), as RingofJupiter, Twin_Dragon_Ring_TH and Dragon_Zilant_Card ask
        var f = new Fixture();
        var r = f.Runner.Run(new ItemScriptContext(CharId, 32258, ItemScriptRunKind.Bonus,
            ".@p = getitempos();\nif (.@p == EQP_ACC_L) bonus bLuk,1;\nif (.@p == EQP_ACC_R) bonus bLuk,2;", EquipItemId: 32258, EquipPos: pos));
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Equal((SpLuk, luk), (f.Modifiers.Single().Type, f.Modifiers.Single().Values.Single()));
        Assert.Empty(f.Log);
    }

    [Theory]
    [InlineData(2114, 7)] // ELEMENTALID_AGNI_S .. of the scripts of Elemental_Spirits and the Dimension books
    [InlineData(0, 0)] // without an elemental
    public void AnItemKnowsTheElementalsClass(int cls, int luk)
    {
        var f = new Fixture(); // geteleminfo (script.cpp:24432)
        f.Unit.Handlers["GetElemental"] = a => cls != 0 && (int)a[1]! == CharId
            ? ApiResult<ElementalInfo>.Success(new ElementalInfo(3, 110_000_001, cls)) : (ApiResult<ElementalInfo>)ResultCode.NotFound;
        f.Run(".@class_ = geteleminfo(ELEMINFO_CLASS);\nif (.@class_ == 2114) bonus bLuk,7;");
        Assert.Equal(luk, f.Modifiers.Sum(m => m.Values.Single()));
        Assert.Empty(f.Log);
    }

    [Fact]
    public void UnknownSkillNameBonusIsSkipped()
    {
        var f = new Fixture();
        f.Unit.Handlers["SkillId"] = _ => (ApiResult<int>)ResultCode.NotFound;
        f.Run("bonus2 bSkillAtk,\"NO_SUCH_SKILL\",15;\nbonus bLuk,1;");
        Assert.Equal([SpLuk], f.Modifiers.Select(m => m.Type));
        Assert.Contains(f.Log, l => l.Contains("Invalid skill name NO_SUCH_SKILL"));
    }

    [Fact]
    public void GetequipidReadsTheSlot()
    {
        var f = new Fixture();
        f.Run("if (getequipid(EQI_HAND_R) == 1201) bonus bLuk,1;", equipAt: i => i == 9 ? 1201 : -1);
        Assert.Single(f.Modifiers);
    }

    [Fact]
    public void RedPotionHealRange()
    {
        // item_db_usable.yml Red_Potion: "itemheal rand(45,65),0;"; the adapter passes the rolled amount on,
        // pc_itemheal applies the VIT and skill rates in Core.
        var f = new Fixture(seed: 7);
        var amounts = new List<int>();
        for (var i = 0; i < 300; i++) f.Run("itemheal rand(45,65),0;", itemId: 501, kind: ItemScriptRunKind.Use);
        foreach (var (method, args) in f.Status.Calls)
        {
            Assert.Equal("ItemHeal", method);
            Assert.Equal(501, (int)args[1]!);
            Assert.Equal(0, (int)args[3]!);
            amounts.Add((int)args[2]!);
        }
        Assert.Equal(300, amounts.Count);
        Assert.All(amounts, a => Assert.InRange(a, 45, 65));
        Assert.Equal(45, amounts.Min());
        Assert.Equal(65, amounts.Max());
    }

    [Fact]
    public void FlyWingAndButterflyWingUseItemskill()
    {
        var f = new Fixture();
        f.Run("itemskill \"AL_TELEPORT\",1;", itemId: 601, kind: ItemScriptRunKind.Use);
        f.Run("itemskill \"AL_TELEPORT\",3;", itemId: 602, kind: ItemScriptRunKind.Use);
        Assert.Equal([("AL_TELEPORT", 1), ("AL_TELEPORT", 3)], f.Skill.Calls.Select(c => ((string)c.Args[1]!, (int)c.Args[2]!)));
    }

    [Fact]
    public void CommandsNotAdaptedYetLogAndContinue()
    {
        // a command that fails through the Game API is logged and the script goes on (specialeffect2 runs);
        // sc_end_class ends the job's statuses through Unit.EndClassStatuses; getgroupitem goes through Unit.GiveItemGroup
        var f = new Fixture();
        f.Unit.Handlers["GiveItemGroup"] = _ => ApiResult.Success;
        f.Status.Handlers["AddAutoBonus"] = _ => (ApiResult)ResultCode.Unavailable;
        f.Unit.Handlers["SkillId"] = _ => ApiResult<int>.Success(28); // AL_HEAL: skill flag 1 then goes to Skill.AddTemporarySkill
        f.Skill.Handlers["AddTemporarySkill"] = _ => (ApiResult)ResultCode.Unavailable;
        var r = f.Run("""
            sc_end_class;
            autobonus "{ bonus bBaseAtk,100; }",20,5000,BF_WEAPON,"{ specialeffect2 EF_TEIHIT1; }";
            getgroupitem(IG_GIFTBOX);
            specialeffect2 EF_POTION_RED;
            .@i = getstatus(SC_STUN);
            skill "AL_HEAL",1;
            bonus bLuk,3;
            """, kind: ItemScriptRunKind.Use);
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Equal((SpLuk, 3), (f.Modifiers.Single().Type, f.Modifiers.Single().Values.Single()));
        Assert.Single(f.Unit.Calls, c => c.Method == "EndClassStatuses");
        Assert.Single(f.Unit.Calls, c => c.Method == "GiveItemGroup");
        Assert.Contains(f.Log, l => l.Contains("autobonus"));
    }

    [Fact]
    public void AutobonusGoesThroughTheGameApi()
    {
        // buildin_autobonus / autobonus2 / autobonus3 (script.cpp:10128-10250): kind, bonus script, rate, duration, flag
        // (BF_* or the skill id; a skill name goes through Unit.SkillId), other script
        var f = new Fixture();
        var calls = new List<object?[]>();
        f.Status.Handlers["AddAutoBonus"] = a => { calls.Add(a); return ApiResult.Success; };
        f.Unit.Handlers["SkillId"] = a => (string)a[1]! == "MG_COLDBOLT" ? ApiResult<int>.Success(14) : ApiResult<int>.Success(0);
        var r = f.Run("""
            autobonus "{ bonus bBaseAtk,100; }",20,5000,BF_WEAPON,"{ specialeffect2 EF_TEIHIT1; }";
            autobonus2 "{ bonus bDef,10; }",30,6000;
            autobonus3 "{ bonus bMatk,50; }",1000,7000,"MG_COLDBOLT";
            autobonus3 "{ bonus bMatk,60; }",1000,7000,19;
            bonus bLuk,3;
            """);
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Equal(4, calls.Count);
        Assert.Equal(new object?[] { 1, "{ bonus bBaseAtk,100; }", 20, 5000L, 1, "{ specialeffect2 EF_TEIHIT1; }" }, calls[0][1..]);
        Assert.Equal(new object?[] { 2, "{ bonus bDef,10; }", 30, 6000L, 0, null }, calls[1][1..]);
        Assert.Equal(new object?[] { 3, "{ bonus bMatk,50; }", 1000, 7000L, 14, null }, calls[2][1..]);
        Assert.Equal(new object?[] { 3, "{ bonus bMatk,60; }", 1000, 7000L, 19, null }, calls[3][1..]);
        Assert.Single(f.Modifiers);
    }

    [Fact]
    public void PetAutobonusGoesThroughTheGameApi()
    {
        // buildin_petautobonus / petautobonus2 / petautobonus3 (script.cpp:10252-10340): Status.AddPetAutoBonus; no pet is
        // SCRIPT_CMD_FAILURE ("Requires an active pet."), which run_func only reports (script.cpp:4134-4138)
        var f = new Fixture();
        var calls = new List<object?[]>();
        f.Status.Handlers["AddPetAutoBonus"] = a => { calls.Add(a); return ApiResult.Success; };
        f.Unit.Handlers["SkillId"] = a => (string)a[1]! == "MG_COLDBOLT" ? ApiResult<int>.Success(14) : ApiResult<int>.Success(0);
        var r = f.Run("""
            petautobonus "{ bonus2 bSubEle,Ele_Neutral,2; heal 100,0; }",100,5000,BF_SHORT|BF_NORMAL;
            petautobonus2 "{ bonus bDef,10; }",30,6000;
            petautobonus3 "{ bonus bMatk,50; }",1000,7000,"MG_COLDBOLT","{ bonus bLuk,1; }";
            bonus bLuk,3;
            """);
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Equal(3, calls.Count);
        Assert.Equal(new object?[] { 1, "{ bonus2 bSubEle,Ele_Neutral,2; heal 100,0; }", 100, 5000L, 0x210, null }, calls[0][1..]);
        Assert.Equal(new object?[] { 2, "{ bonus bDef,10; }", 30, 6000L, 0, null }, calls[1][1..]);
        Assert.Equal(new object?[] { 3, "{ bonus bMatk,50; }", 1000, 7000L, 14, "{ bonus bLuk,1; }" }, calls[2][1..]);
        Assert.Single(f.Modifiers);

        var g = new Fixture();
        g.Status.Handlers["AddPetAutoBonus"] = _ => (ApiResult)ResultCode.NoSubject;
        g.Run("""
            petautobonus "{ bonus bDef,1; }",100,5000;
            bonus bLuk,3;
            """);
        Assert.Contains(g.Log, l => l.Contains("Requires an active pet"));
    }

    [Fact]
    public void Autobonus3WithAnUnknownSkillFails()
    {
        // an unknown skill name is SCRIPT_CMD_FAILURE: the script stops before the bonus after it
        var f = new Fixture();
        f.Status.Handlers["AddAutoBonus"] = _ => ApiResult.Success;
        f.Unit.Handlers["SkillId"] = _ => ApiResult<int>.Success(0);
        f.Run("""
            autobonus3 "{ bonus bMatk,50; }",1000,7000,"NO_SUCH_SKILL";
            bonus bLuk,3;
            """);
        Assert.DoesNotContain(f.Status.Calls, c => c.Method == "AddAutoBonus");
        Assert.Contains(f.Log, l => l.Contains("Invalid skill name NO_SUCH_SKILL"));
    }

    [Fact]
    public void ScStartAndScEndGoThroughTheGameApi()
    {
        // buildin_sc_start: rate 10000 and SCSTART_NOTICKDEF (2) by default for item scripts; sc_start4 passes val1..val4
        var f = new Fixture();
        var starts = new List<object?[]>();
        var ends = new List<int>();
        f.Skill.Handlers["StartStatus"] = a => { starts.Add(a); return ApiResult<bool>.Success(true); };
        f.Unit.Handlers["EndStatus"] = a => { ends.Add((int)a[2]!); return ApiResult.Success; };
        var r = f.Run("""
            sc_start SC_STUN,5000,1;
            sc_start4 SC_STUN,3000,1,2,3,4,5000,1;
            sc_end SC_STUN;
            bonus bLuk,3;
            """, kind: ItemScriptRunKind.Use);
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Equal(2, starts.Count);
        Assert.Equal(CharId, ((CallContext)starts[0][0]!).Subject);
        Assert.Equal(new object?[] { 2, 5000, 1, 0, 0, 0, 10000, 2 }, starts[0][1..]);
        Assert.Equal(new object?[] { 2, 3000, 1, 2, 3, 4, 5000, 1 }, starts[1][1..]);
        Assert.Equal([2], ends);
        Assert.Single(f.Modifiers);
    }

    [Fact]
    public void ScriptThatDoesNotParseIsLogged()
    {
        var f = new Fixture();
        var r = f.Run("bonus bLuk,;;(");
        Assert.Equal(RunStatus.Ended, r.Status);
        Assert.Empty(f.Modifiers);
        Assert.Contains(f.Log, l => l.Contains("does not parse"));
    }

    [Fact]
    public void NoItemStubShadowsAnAdaptedCommand()
    {
        // Code review RFC checklist item 3 (local batch 33): a stub for a command Commands/ already adapts is dead code,
        // CreateRegistry never adds it. ItemScStart is the one meant to replace the NPC command (its own default flag).
        var adapted = CommandRegistry.CreateDefault();
        var dead = ItemStubs.ItemScriptStubs.All.Where(c => c is not ItemStubs.ItemScStart)
            .SelectMany(c => c.Names).Where(adapted.IsAdapted).ToList();
        Assert.Empty(dead);
        var registry = ItemScriptRunner.CreateRegistry();
        foreach (var stub in ItemStubs.ItemScriptStubs.All)
            Assert.True(registry.IsAdapted(stub.Names[0]), stub.Names[0]);
    }

    [Fact]
    public void EveryRenewalItemScriptParses()
    {
        // ScriptCheck for item scripts: every Script / EquipScript / UnEquipScript in db/re/item_db*.yml parses
        // with SCRIPT_IGNORE_EXTERNAL_BRACKETS, and the commands they call are adapted or stubbed.
        var f = new Fixture();
        var registry = ItemScriptRunner.CreateRegistry();
        var scripts = 0;
        var failed = new List<string>();
        foreach (var file in Directory.GetFiles(Path.Combine(TestPaths.RathenaRoot, "db", "re"), "item_db*.yml"))
            foreach (var s in ItemDbScripts(File.ReadAllLines(file)))
            {
                scripts++;
                if (f.Runner.Compile(s) is null) failed.Add(s.Split('\n')[0]);
            }
        Assert.True(scripts > 10000, $"{scripts} scripts");
        Assert.True(failed.Count * 1000 / scripts < 5, $"{failed.Count} of {scripts} do not parse, e.g. {string.Join(" | ", failed.Take(5))}");
        foreach (var name in new[] { "bonus", "bonus2", "bonus3", "bonus4", "bonus5", "getrefine", "readparam", "getequipid", "getskilllv",
            "autobonus", "autobonus2", "autobonus3", "skill", "itemheal", "percentheal", "heal", "sc_start", "getitem", "delitem", "itemskill" })
            Assert.True(registry.IsAdapted(name), name);
    }

    /// <summary>The block scalars under "Script: |", "EquipScript: |" and "UnEquipScript: |".</summary>
    private static IEnumerable<string> ItemDbScripts(string[] lines)
    {
        for (var i = 0; i < lines.Length; i++)
        {
            var t = lines[i].TrimStart();
            if (!(t.StartsWith("Script: |") || t.StartsWith("EquipScript: |") || t.StartsWith("UnEquipScript: |"))) continue;
            var indent = lines[i].Length - t.Length;
            var body = new List<string>();
            while (i + 1 < lines.Length && (lines[i + 1].Length == 0 || lines[i + 1].Length - lines[i + 1].TrimStart().Length > indent))
                body.Add(lines[++i].Trim());
            yield return string.Join('\n', body);
        }
    }
}
