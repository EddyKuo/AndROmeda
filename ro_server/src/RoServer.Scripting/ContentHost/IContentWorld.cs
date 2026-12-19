// What the content host needs from the server besides the Game API (written for ro_server).
// RoServer.Host implements it with the game world; tests use a fake. Kept out of IGameApi
// because placing and removing NPC units is the loader's job (like rAthena's npc_parse_script),
// not something a script or GM calls.
using RoServer.GameApi;

namespace RoServer.Scripting.ContentHost;

public interface IContentWorld
{
    /// <summary>Why the NPC cannot stand there (unknown map, outside it), or null when it can.</summary>
    string? CheckPlacement(ContentNpcSpec npc);

    /// <summary>"file:line" of the rAthena NPC that already uses this unique name, or null when it is free.</summary>
    string? LegacyNpc(string uniqueName);

    /// <summary>Registers the NPC unit and shows it on its map (at once when the map is loaded); returns the unit id.</summary>
    int PlaceNpc(ContentNpcSpec npc, byte[] displayName, string uniqueName, string source);

    /// <summary>Takes the NPC off its map (vanish) and out of the registry.</summary>
    void RemoveNpc(int npcId);

    /// <summary>
    /// Ends the player's dialog with the NPC, on the player's map queue, and returns when done: the client's
    /// dialog window is removed and a step that waits answers Cancelled.
    /// </summary>
    void CloseDialog(int charId, int npcId);
}
