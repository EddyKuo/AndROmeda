// Runs an M5 economy change (cash purchase, bank, achievement reward) through Items/EconomyCommit.cs so it
// is written in one transaction with the player's zeny and items, and puts back the parts EconomyCommit
// does not know about (account points, bank vault, achievement entries) when the change or the write failed.
// With mail rows to write (an achievement reward), the change goes through Items/MarketStore.cs Market.Run
// instead, which writes the players and the mails in one transaction.
using RoServer.Core.Achievements;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Economy;

public static class EconomyWrite
{
    public static bool Run(GameWorld world, Player p, Func<bool> change, MarketWrites? mails = null)
    {
        var points = AccountPoints.Of(world, p).Copy();
        var log = AchievementLog.Of(p);
        var entries = log.Entries.ConvertAll(e => e.Clone());
        var incomplete = log.IncompleteCount;
        if (mails is null ? EconomyCommit.Run(world.Economy, [p], change) : Market.Run(world, [p], mails, change)) return true;
        AccountPoints.Of(world, p).Restore(points);
        log.Entries.Clear();
        log.Entries.AddRange(entries);
        log.IncompleteCount = incomplete;
        return false;
    }
}
