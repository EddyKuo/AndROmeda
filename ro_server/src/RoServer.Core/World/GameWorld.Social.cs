// Parties, friends and chat rooms of the world (Social/SocialHub.cs).
namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    private RoServer.Core.Social.SocialHub? _social;
    /// <summary>Parties and friend lists (party.cpp + int_party.cpp, the clif.cpp friend handlers), created on first use.</summary>
    public RoServer.Core.Social.SocialHub Social => LazyInitializer.EnsureInitialized(ref _social, () => new RoServer.Core.Social.SocialHub(this));
}
