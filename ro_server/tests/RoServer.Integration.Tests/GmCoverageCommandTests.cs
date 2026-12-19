// GM commands the NPC coverage walks lean on (docs/2-dev/23-story/235-npc-quest-walkthrough-tests.md): @jobchange's refusals
// that looked like an intermittent server failure in the Eden walks, @npcmove, @shownpc and @hidenpc.
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class GmCoverageCommandTests(ServerFixture f)
{
    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private async Task<(TestClient Client, int CharId)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        await c.Map!.DrainAsync(0.3);
        return (c, cid);
    }

    private int Class(int cid) => f.Server.Api.Player.Get(new CallContext(Caller.System, cid), cid).Value!.Class;

    /// <summary>
    /// pc_jobchange returns false when the class does not change (pc.cpp:10873-10874), and ACMD_FUNC(jobchange) then
    /// answers "You are unable to change your job." (atcommand.cpp:1249-1256). The eden.json walk asked for the same
    /// job twice in a row (Gunslinger, Summoner) and a male Dancer, which pc_mapid2jobid turns into the Bard it already
    /// was (pc.cpp:10867-10870): the same refusal every run, not an intermittent server failure.
    /// </summary>
    [Fact]
    public async Task JobChangeToTheCurrentJobIsRefusedAsRathenaDoes()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;
        var first = await Gm(cid, "@job 24"); // Gunslinger
        Assert.True(first.Ok);
        Assert.Equal("Your job has been changed.", first.Message);
        Assert.Equal(24, Class(cid));
        var again = await Gm(cid, "@job 24");
        Assert.False(again.Ok);
        Assert.StartsWith("You are unable to change your job.", again.Message); // then "@job failed." (is_atcommand)
        Assert.Equal(24, Class(cid));

        Assert.True((await Gm(cid, "@job 4218")).Ok); // Summoner, from a Gunslinger
        Assert.Equal(4218, Class(cid));
        Assert.False((await Gm(cid, "@job 4218")).Ok);

        Assert.True((await Gm(cid, "@job 19")).Ok); // Bard
        var dancer = await Gm(cid, "@job 20"); // a male Dancer is a Bard: nothing to change
        Assert.False(dancer.Ok);
        Assert.StartsWith("You are unable to change your job.", dancer.Message);
        Assert.Equal(19, Class(cid));
    }

    [Fact]
    public async Task NpcMoveMovesAnNpcByItsUniqueName()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;
        Assert.StartsWith("Usage: @npcmove <X> <Y> <npc_name>", (await Gm(cid, "@npcmove 150")).Message);
        Assert.StartsWith("This NPC doesn't exist.", (await Gm(cid, "@npcmove 150 150 Nobody#nowhere")).Message);
        var nd = f.Server.World.Npcs.ByExName("Shorty#fgtg01")!; // izlude 1,1 (npc/re/quests/HelpMeShorty.txt:279)
        try
        {
            var moved = await Gm(cid, "@npcmove 130 110 Shorty#fgtg01");
            Assert.True(moved.Ok);
            Assert.Equal("NPC moved.", moved.Message);
            Assert.Equal((130, 110), (nd.X, nd.Y));
        }
        finally
        {
            await Gm(cid, "@npcmove 1 1 Shorty#fgtg01");
        }
        Assert.Equal((1, 1), (nd.X, nd.Y));
    }

    /// <summary>
    /// ACMD_FUNC(shownpc) / ACMD_FUNC(hidenpc) (atcommand.cpp:5302-5352): npc_enable by the unique name. Etinifni#iz is
    /// disabled by its own OnInit and shown only in the middle of Mom#iz's talk (npc/re/jobs/novice/academy.txt:5646-5714).
    /// </summary>
    [Fact]
    public async Task ShowNpcAndHideNpcEnableAnNpcByItsUniqueName()
    {
        var (c, cid) = await EnterAsync();
        await using var _c = c;
        Assert.StartsWith("Please enter a NPC name (usage: @enablenpc <NPC_name>).", (await Gm(cid, "@shownpc")).Message);
        Assert.StartsWith("Please enter a NPC name (usage: @hidenpc <NPC_name>).", (await Gm(cid, "@hidenpc")).Message);
        Assert.StartsWith("This NPC doesn't exist.", (await Gm(cid, "@shownpc Nobody#nowhere")).Message);
        var nd = f.Server.World.Npcs.ByExName("Etinifni#iz")!;
        await TestWait.Until(() => nd.IsInvisible); // OnInit ran
        Assert.True(nd.IsInvisible);
        try
        {
            var shown = await Gm(cid, "@shownpc Etinifni#iz");
            Assert.True(shown.Ok);
            Assert.Equal("NPC Enabled.", shown.Message);
            await TestWait.Until(() => !nd.IsInvisible);
            Assert.False(nd.IsInvisible);
        }
        finally
        {
            var hidden = await Gm(cid, "@hidenpc Etinifni#iz");
            Assert.Equal("NPC Disabled.", hidden.Message);
        }
        await TestWait.Until(() => nd.IsInvisible);
        Assert.True(nd.IsInvisible);
    }
}
