// The smaller M5 systems of the world: achievements, clans (PRD §7 M5).
namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    private RoServer.Core.Achievements.AchievementSystem? _achievements;
    /// <summary>achievement.cpp over GameData.Achievements (Achievements/AchievementPort.cs).</summary>
    public RoServer.Core.Achievements.AchievementSystem Achievements =>
        LazyInitializer.EnsureInitialized(ref _achievements, () => new RoServer.Core.Achievements.AchievementSystem(Data.Achievements, this));

    private Social.ClanService? _clans;
    /// <summary>clan.cpp: the clans read from the database at start and their online members (Social/ClanService.cs).</summary>
    public Social.ClanService Clans => LazyInitializer.EnsureInitialized(ref _clans, () => new Social.ClanService(this));

    /// <summary>
    /// The database side of a divorce whose partner is offline (chrif_divorce -> char_divorce_char_sql); null without a
    /// database (tests), then only the online side is changed.
    /// </summary>
    public Social.IFamilyStore? FamilyStore { get; set; }
}
