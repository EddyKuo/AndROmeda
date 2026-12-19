// The fame lists of the world (Social/FameLists.cs, Social/Fame.cs).
namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    private Social.FameLists? _fame;

    /// <summary>
    /// smith_fame_list / chemist_fame_list / taekwon_fame_list (pc.cpp:92-94, char.cpp:58-60): one copy for every map
    /// actor, guarded by its own lock. The host sets its Store and loads it at start.
    /// </summary>
    public Social.FameLists Fame => LazyInitializer.EnsureInitialized(ref _fame, () =>
    {
        var f = new Social.FameLists();
        f.Configure(Data.Jobs);
        return f;
    });
}
