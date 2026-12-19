// What a map keeps for parties and chat rooms: the chat rooms on it (rathena map_addiddb of
// BL_CHAT objects, chat.cpp) and whether its party position timer runs (party_send_xy_timer).
namespace RoServer.Core.World;

public sealed partial class MapInstance
{
    private RoServer.Core.Social.SocialHub? _social;

    /// <summary>The world's social services; tests without a world set their own.</summary>
    public RoServer.Core.Social.SocialHub? Social { get => _social ?? World?.Social; set => _social = value; }

    /// <summary>Chat rooms on this map by id (map actor only).</summary>
    internal Dictionary<int, RoServer.Core.Social.ChatRoom> ChatRooms { get; } = new();

    /// <summary>party_send_xy_timer runs for this map (Social/PartyService.cs).</summary>
    internal bool PartyTimerStarted { get; set; }
}
