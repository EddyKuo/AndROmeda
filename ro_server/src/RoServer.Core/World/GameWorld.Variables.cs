// The script variable stores behind the Game API's Variables group (Api/IVariableStore.cs). Set by RoServer.Host;
// null makes the group answer Unavailable (tests, a server without the NPC runtime).
namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    /// <summary>Script variables for IGameApi.Variables; null when no variable store is connected.</summary>
    public Api.IVariableStore? Variables { get; set; }
}
