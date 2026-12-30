using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;
using Xunit.Abstractions;

namespace RoServer.Scripting.Tests;

/// <summary>What the map server places from the Renewal NPC files (M3-2) and what M3-1 enables.</summary>
public sealed class NpcPlacementTests(ITestOutputHelper output)
{
    private static readonly Lazy<NpcLoadResult> Load = new(() => ScriptCheck.Load(TestPaths.RathenaRoot, TestPaths.ImportRoot));

    /// <summary>The adapters M3-1 added; without them the report shows the numbers before M3-1.</summary>
    private static readonly string[] M31Commands =
    [
        "mes", "next", "close", "close2", "close3", "select", "menu", "prompt", "input", "cutin", "strcharinfo",
        "npctalk", "emotion", "getitem", "delitem", "countitem", "warp", "readparam",
    ];

    [Fact]
    public void DialogCommandsEnableTownNpcs()
    {
        var all = CommandRegistry.CreateDefault();
        var before = new CommandRegistry();
        foreach (var name in all.Names.Except(M31Commands)) before.Add(all.Find(name)!);
        var withOut = ScriptCheck.Report(Load.Value, before, ScriptMode.Dev);
        var with = ScriptCheck.Report(Load.Value, all, ScriptMode.Dev);
        output.WriteLine($"script NPCs {with.NpcsChecked}: enabled {withOut.NpcsChecked - withOut.NpcsDisabled} before M3-1, {with.NpcsChecked - with.NpcsDisabled} now");
        output.WriteLine($"commands used and adapted: {withOut.CommandsUsedAdapted} before, {with.CommandsUsedAdapted} now");
        Assert.True(with.NpcsDisabled < withOut.NpcsDisabled);

        // every Kafra in prontera uses callfunc "F_Kafra", which needs more; the plain guides work
        var placements = NpcPlacements.Build(Load.Value, with);
        var prontera = placements.Where(p => p.Map == "prontera" && p.Kind == NpcPlacementKind.Script).ToList();
        output.WriteLine($"prontera scripts {prontera.Count}, enabled {prontera.Count(p => p.Enabled)}");
        foreach (var p in prontera.Where(p => p.Enabled)) output.WriteLine($"  enabled: {p.ExName} {p.X},{p.Y} ({p.Definition.File}:{p.Definition.Line})");
        Assert.Contains(prontera, p => p.Enabled);
    }

    [Fact]
    public void PlacementsFollowTheDefinitions()
    {
        var report = ScriptCheck.Report(Load.Value, CommandRegistry.CreateDefault(), ScriptMode.Dev);
        var placements = NpcPlacements.Build(Load.Value, report);
        foreach (var map in new[] { "prontera", "prt_fild08" })
        {
            var defs = Load.Value.Parser.Definitions.Where(d => d.Counted && d.Map == map && d.Kind != NpcKind.Monster).ToList();
            var here = placements.Where(p => p.Map == map).ToList();
            Assert.Equal(defs.Count(d => d.Effective == NpcKind.Warp), here.Count(p => p.Kind == NpcPlacementKind.Warp));
            Assert.Equal(defs.Count(d => d.Effective == NpcKind.Script), here.Count(p => p.Kind == NpcPlacementKind.Script));
            Assert.Equal(defs.Count(d => d.Effective == NpcKind.Shop && (d.Source ?? d).Type is "shop" or "cashshop" or "marketshop"), here.Count(p => p.Kind == NpcPlacementKind.Shop));
        }

        // prontera.gat,156,22,0 warp prt_fild08,170,375 (npc/re/warps/cities/prontera.txt)
        var south = placements.Single(p => p.Kind == NpcPlacementKind.Warp && p.Map == "prontera" && p.WarpMap == "prt_fild08" && p.Y < 40);
        Assert.Equal(NpcPlacements.WarpClass, south.Class);
        Assert.True(south.Xs >= 1 && south.Ys >= 1);

        // a tool dealer: "shop" with -1 prices
        var shop = placements.First(p => p.Kind == NpcPlacementKind.Shop && p.Map == "prontera");
        Assert.NotEmpty(shop.ShopItems);
        Assert.True(shop.Class is not null || shop.ViewName is not null);

        // npc_parse_shop: a floating marketshop keeps its stock (",<id>:<price>:<qty>") and is placed so callshop and
        // npcshopupdate find it (npc/re/merchants/eden_market.txt); no cashshop is in the Renewal scripts loaded here
        var market = placements.Where(p => p.Kind == NpcPlacementKind.Shop && p.ShopType == "marketshop").ToList();
        Assert.Equal(45, market.Count);
        Assert.All(market, m => Assert.Equal((NpcPlacements.FloatingMap, -1, m.ShopItems.Count), (m.Map, m.Class, m.ShopQty.Count)));
        Assert.DoesNotContain(placements, p => p.ShopType == "cashshop");
    }

    /// <summary>
    /// npc.cpp:4479-4501 and 4653-4656. In the maze of Oz (npc/re/instances/MazeofOz.txt) Miriam waits at one place only,
    /// script(DISABLED) at all others, and who comes with her is a duplicate of a script(CLOAKED).
    /// </summary>
    [Fact]
    public void ThePeopleBeginInTheStateThatTheScriptGivesThem()
    {
        var placements = NpcPlacements.Build(Load.Value, ScriptCheck.Report(Load.Value, CommandRegistry.CreateDefault(), ScriptMode.Dev));
        NpcView State(string name) => placements.Single(p => p.ExName == name).State;
        Assert.Equal(NpcView.Enable, State("Miriam#ozmd1"));
        Assert.Equal(NpcView.Disable, State("Miriam#ozmd2"));
        Assert.Equal(NpcView.CloakOn, State("Maggi#ozmd1"));
    }

    [Fact]
    public void ShopAndViewParsing()
    {
        var env = ScriptTestEnv.Env;
        var def = new NpcDefinition
        {
            Kind = NpcKind.Shop, Type = "shop", File = "t", Line = 1, W1 = "", W2 = "", W3 = "", W4 = "4_M_01,501:-1,502:50",
        };
        Assert.Equal((null, "4_M_01_NOT_A_CONSTANT"), NpcPlacements.ParseView("4_M_01_NOT_A_CONSTANT,1,1", env, def, _ => { }));
        Assert.Equal((83, (string?)null), NpcPlacements.ParseView("83,501:-1", env, def, _ => { }));
        Assert.Equal((0x6f, (string?)null), NpcPlacements.ParseView("0x6f", env, def, _ => { }));
        Assert.Equal(((int?)NpcPlacements.WarpClass, (string?)null), NpcPlacements.ParseView("WARPNPC,1,1", env, def, _ => { }));
    }
}
