// Map loop timings (src/RoServer.Core/World/MapLoopStats.cs; PRD §8, §3.2 #14).
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class MapLoopStatsTests
{
    [Fact]
    public void PumpsThatRanWorkAreTimedIdleOnesAreNot()
    {
        var actor = new MapActor("prontera", new ManualClock());
        actor.Pump();
        Assert.Equal(0, actor.LoopStats.Take(reset: false).Pumps);
        actor.Post(() => Thread.Sleep(20));
        actor.Post(() => { });
        actor.Pump();
        var s = actor.LoopStats.Take(reset: false);
        Assert.Equal(1, s.Pumps);
        Assert.Equal(2, s.Jobs);
        Assert.InRange(s.MaxMs, 15, 5000);
        Assert.Equal(s.MaxMs, s.P95Ms);
        Assert.Equal("prontera", s.Map);
    }

    [Fact]
    public void ResetStartsANewWindow()
    {
        var stats = new MapLoopStats("izlude");
        for (var i = 1; i <= 100; i++) stats.Record(i, 1);
        var s = stats.Take(reset: true);
        Assert.Equal((100, 50.0, 95.0, 99.0, 100.0, 50.5), (s.Pumps, s.P50Ms, s.P95Ms, s.P99Ms, s.MaxMs, s.MeanMs));
        var empty = stats.Take(reset: false);
        Assert.Equal((0L, 0.0, 0.0), (empty.Pumps, empty.P95Ms, empty.MaxMs));
    }

    [Fact]
    public void PercentilesUseTheNewestWindowOfSamples()
    {
        var stats = new MapLoopStats("geffen");
        for (var i = 0; i < MapLoopStats.Window; i++) stats.Record(1000, 1);
        for (var i = 0; i < MapLoopStats.Window; i++) stats.Record(1, 1);
        var s = stats.Take(reset: false);
        Assert.Equal(2L * MapLoopStats.Window, s.Pumps);
        Assert.Equal(1, s.P99Ms);
        Assert.Equal(1000, s.MaxMs); // max and mean still cover every sample since the reset
    }

    [Fact] // LOH churn (acceptance batch 13): a full window is 512 KB, so it is only grown as the samples come
    public void TheWindowGrowsWithTheSamples()
    {
        var stats = new MapLoopStats("payon");
        Assert.Equal(0, stats.WindowLength);
        for (var i = 1; i <= 300; i++) stats.Record(i, 1);
        Assert.Equal(512, stats.WindowLength);
        var s = stats.Take(reset: true);
        Assert.Equal((300L, 150.0, 300.0), (s.Pumps, s.P50Ms, s.MaxMs));
        for (var i = 0; i < 10; i++) stats.Record(7, 1); // after a reset the kept window is reused
        Assert.Equal(512, stats.WindowLength);
        Assert.Equal(7, stats.Take(reset: false).P99Ms);
    }
}
