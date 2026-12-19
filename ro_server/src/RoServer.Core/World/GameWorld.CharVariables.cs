// Where Core reads and writes permanent character variables (Items/ICharVariables.cs). Set by RoServer.Host;
// null keeps the values only in the copies Core holds (tests, a server without the NPC runtime).
namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    /// <summary>pc_readreg2 / pc_setreg2 for Core systems (roulette points); null when no variable store is connected.</summary>
    public Items.ICharVariables? CharVariables { get; set; }
}
