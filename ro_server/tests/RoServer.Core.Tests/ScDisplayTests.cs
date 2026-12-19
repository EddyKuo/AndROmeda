using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// sc_display at rathena commit 1c33058 (Status/ScDisplay.cs): the DisplayPc / DisplayNpc statuses of a player go to whoever
/// comes to see it as ZC_EFST_SET_ENTER (clif_efst_status_change_sub, clif.cpp:6597-6658), after the unit's appear packet
/// (clif_getareachar_unit 5082, clif_spawn 1725). Live batch 47 (cu): rathena showed a Royal Guard's Banding to a player
/// it walked back to; ro_server sent nothing.
/// </summary>
public sealed class ScDisplayTests
{
    private static int Id(SkillEnv env, string name) => env.Data.StatusChanges.IdOf(name);
    private static int Icon(SkillEnv env, string name) => env.Data.StatusChanges.Get(Id(env, name))!.Icon;

    private static void Start(SkillEnv env, Player p, string name, int val1, long tick) =>
        Assert.True(env.Run(() => StatusChange.Start(env.Map, p, p, Id(env, name), 10000, val1, 0, 0, 0, tick)));

    private static List<IPacket> AfterAppearOf(FakeClient c, Unit u)
    {
        List<IPacket> sent;
        lock (c.Sent) sent = [.. c.Sent];
        var i = sent.FindIndex(x => x is ZcNotifyStandentry s && s.Aid == (uint)u.Id || x is ZcNotifyNewentry n && n.Aid == (uint)u.Id
            || x is ZcNotifyMoveentry m && m.Aid == (uint)u.Id);
        Assert.True(i >= 0, "no appear packet");
        return sent[(i + 1)..];
    }

    [Fact]
    public void APlayerWalkingIntoSightIsShownTheDisplayedStatusesAfterTheAppearPacket()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(5, 10, out _);
        Start(env, holder, "MOONSTAR", 3, 60_000);
        Start(env, holder, "BLESSING", 10, 60_000); // no DisplayPc: not in sc_display
        var viewer = env.AddPlayer(30, 10, out var vc);
        env.Advance(1000);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10)); // into AREA_SIZE (14) of the holder
        var efst = Assert.Single(AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>());
        Assert.Equal((uint)holder.Id, efst.TargetId);
        Assert.Equal((ushort)Icon(env, "MOONSTAR"), efst.Type);
        Assert.Equal(3, efst.Val1);
        Assert.Equal(59_000u, efst.Duration); // the time left to the status timer
        Assert.Equal(59_000u, efst.Duration2);
    }

    [Fact]
    public void APlayerWalkingIntoAnotherShowsItsOwnStatusesToIt()
    {
        var env = new SkillEnv();
        var viewer = env.AddPlayer(5, 10, out var vc);
        var holder = env.AddPlayer(30, 10, out _);
        Start(env, holder, "MOONSTAR", 2, 60_000);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(holder, 15, 10)); // clif_insight: the viewer now sees the holder
        var efst = Assert.Single(AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>());
        Assert.Equal((uint)holder.Id, efst.TargetId);
        Assert.Equal(2, efst.Val1);
    }

    [Fact]
    public void APlayerEnteringTheMapIsShownTheStatusesOfThoseAround()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(10, 10, out _);
        Start(env, holder, "MOONSTAR", 1, StatusChange.Infinite);
        var viewer = env.AddPlayer(12, 10, out var vc);
        var efst = Assert.Single(AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>());
        Assert.Equal(9999u, efst.Duration); // no timer: clif_efst_status_change sends 9999 (clif.cpp:6570-6571)
    }

    [Fact]
    public void ASpawnedPlayerShowsItsStatusesToTheAreaAndItself()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(10, 10, out var hc);
        Start(env, holder, "MOONSTAR", 1, 60_000);
        var viewer = env.AddPlayer(12, 10, out var vc);
        env.Run(() => env.Map.Remove(holder, VanishType.Teleport));
        hc.Clear();
        vc.Clear();
        env.Run(() => env.Map.Add(holder, spawned: true)); // clif_spawn: clif_efst_status_change_sub(bl, bl, AREA)
        Assert.Single(AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>(), e => e.TargetId == (uint)holder.Id);
        Assert.Single(hc.Of<ZcEfstSetEnter>(), e => e.TargetId == (uint)holder.Id);
    }

    [Fact]
    public void AnEndedStatusIsNotShownAndARestartedOneKeepsItsPlace()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(5, 10, out _);
        Start(env, holder, "MOONSTAR", 1, 60_000);
        Start(env, holder, "SUPER_STAR", 1, 60_000);
        Start(env, holder, "STRANGELIGHTS", 1, 60_000);
        Start(env, holder, "MOONSTAR", 5, 60_000); // status_display_add on an entry already there: new values, same place
        env.Run(() => StatusChange.End(env.Map, holder, Id(env, "SUPER_STAR")));
        var viewer = env.AddPlayer(30, 10, out var vc);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10));
        var efst = AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>().ToList();
        Assert.Equal([(ushort)Icon(env, "MOONSTAR"), (ushort)Icon(env, "STRANGELIGHTS")], efst.Select(e => e.Type));
        Assert.Equal(5, efst[0].Val1);
    }

    [Fact]
    public void AMonstersStatusesAreNotShownToLateViewers()
    {
        var env = new SkillEnv();
        var md = env.AddMob("PORING", 5, 10);
        Assert.True(env.Run(() => StatusChange.Start(env.Map, md, md, Id(env, "MOONSTAR"), 10000, 1, 0, 0, 0, 60_000)));
        var viewer = env.AddPlayer(30, 10, out var vc);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10));
        Assert.Empty(vc.Of<ZcEfstSetEnter>()); // status_display_add / clif_efst_status_change_sub: BL_PC and BL_NPC only
    }

    [Fact]
    public void ASphereOfALoadedPlayerGoesToTheViewersAreaButNotToTheViewerAndSoDoesWhatFollows()
    {
        // clif.cpp:6611, 6636-6643: spheres_sent = !connect_new turns the target into AREA_WOS around the viewer, and the
        // target is the function's own parameter, so the entries after the sphere go the same way
        var env = new SkillEnv();
        var holder = env.AddPlayer(5, 10, out _);
        holder.ConnectNew = false;
        Start(env, holder, "MOONSTAR", 1, 60_000);
        Start(env, holder, "SPHERE_1", 1, 60_000);
        Start(env, holder, "SUPER_STAR", 1, 60_000);
        var bystander = env.AddPlayer(25, 10, out var bc); // 20 cells from the holder, 8 from where the viewer goes
        var viewer = env.AddPlayer(30, 10, out var vc);
        vc.Clear();
        bc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 17, 10));
        Assert.Equal([(ushort)Icon(env, "MOONSTAR")], AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>().Select(e => e.Type));
        Assert.Equal([(ushort)Icon(env, "SPHERE_1"), (ushort)Icon(env, "SUPER_STAR")], bc.Of<ZcEfstSetEnter>().Select(e => e.Type));
    }

    [Fact]
    public void ACartIsShownToLateViewers()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(5, 10, out _);
        env.Run(() => Cart.Load(holder, env.Data, 2, []));
        var viewer = env.AddPlayer(30, 10, out var vc);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10));
        var efst = Assert.Single(AfterAppearOf(vc, holder).OfType<ZcEfstSetEnter>());
        Assert.Equal((ushort)Cart.EfstOnPushCart, efst.Type);
        Assert.Equal(2, efst.Val1); // sc_start(SC_PUSH_CART, type): val1 is the cart type
        env.Run(() => Cart.Load(holder, env.Data, 0, []));
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 30, 10));
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10));
        Assert.Empty(vc.Of<ZcEfstSetEnter>());
    }

    [Fact]
    public void ALoadedDisplayedStatusIsShownToThePlayerAndTheAreaInsteadOfAnIcon()
    {
        // status.cpp:13183: no icon for a loaded DisplayPc status; rathena's clif_spawn shows it from sc_display
        var env = new SkillEnv();
        var holder = env.AddPlayer(10, 10, out var hc);
        var viewer = env.AddPlayer(12, 10, out var vc);
        ScData.SetPending(holder, [new ScDataRow(Id(env, "MOONSTAR"), 30_000, 4, 0, 0, 0), new ScDataRow(Id(env, "BLESSING"), 30_000, 10, 0, 0, 0)]);
        hc.Clear();
        vc.Clear();
        env.Run(() => ScData.ApplyLoaded(env.Map, holder));
        var icon = (ushort)Icon(env, "MOONSTAR");
        Assert.DoesNotContain(hc.Of<ZcMsgStateChange3>(), s => s.Index == (short)icon);
        var mine = Assert.Single(hc.Of<ZcEfstSetEnter>());
        Assert.Equal(icon, mine.Type);
        Assert.Equal(4, mine.Val1);
        Assert.Single(vc.Of<ZcEfstSetEnter>(), e => e.TargetId == (uint)holder.Id && e.Type == icon);
    }

    [Fact]
    public void ADisplayNpcStatusSendsNoIconWhenItStartsAndShowsItsThreeValues()
    {
        // status.cpp:13183 reads (LOADED && DisplayPc) || DisplayNpc, so SC_CLAN_INFO never gets clif_status_change;
        // status.cpp:13096-13100 keeps val1..3 for it
        var env = new SkillEnv();
        var holder = env.AddPlayer(5, 10, out var hc);
        var clan = Id(env, "CLAN_INFO");
        hc.Clear();
        Assert.True(env.Run(() => StatusChange.Start(env.Map, holder, holder, clan, 10000, 0, 3, 7, 0, StatusChange.Infinite)));
        Assert.DoesNotContain(hc.Of<ZcMsgStateChange3>(), s => s.Index == (short)Icon(env, "CLAN_INFO"));
        var viewer = env.AddPlayer(30, 10, out var vc);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10));
        var efst = Assert.Single(vc.Of<ZcEfstSetEnter>());
        Assert.Equal((0, 3, 7), (efst.Val1, efst.Val2, efst.Val3));
    }
}
