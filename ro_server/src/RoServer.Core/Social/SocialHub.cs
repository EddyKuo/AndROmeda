// The world-level home of parties and friend lists. rathena splits them between
// the map server (party.cpp, clif.cpp friends) and the char server (int_party.cpp,
// char.cpp friends); ro_server runs both halves here. Chat rooms live on their
// map (ChatRooms.cs). Database writes are queued in order like the char server's
// single SQL connection does them.
using RoServer.Core.World;

namespace RoServer.Core.Social;

public sealed class SocialHub
{
    private readonly Lock _writeGate = new();
    private Task _tail = Task.CompletedTask;

    public SocialHub(GameWorld world)
    {
        World = world;
        Parties = new PartyService(this);
        Friends = new FriendService(this);
    }

    public GameWorld World { get; }
    /// <summary>Where parties and friend lists are saved; Host sets the PostgreSQL store.</summary>
    public ISocialStore Store { get; set; } = new InMemorySocialStore();
    public PartyService Parties { get; }
    public FriendService Friends { get; }
    public Action<string> Log { get; set; } = m => Console.Error.WriteLine(m);

    /// <summary>Queues a write after the ones before it; failures are logged (the game state stays as it is).</summary>
    internal void Write(Func<ISocialStore, Task> op)
    {
        lock (_writeGate)
        {
            var store = Store;
            _tail = _tail.ContinueWith(async _ =>
            {
                try { await op(store); }
                catch (Exception ex) { Log($"social: write failed: {ex.Message}"); }
            }, TaskScheduler.Default).Unwrap();
        }
    }

    /// <summary>Waits for the writes queued so far (tests, shutdown).</summary>
    public Task Flush()
    {
        lock (_writeGate) return _tail;
    }

    /// <summary>pc_authok: friend list, /refuse setting and party (party_member_joined). Before EnterSequence.Authok.</summary>
    public async Task LoginAsync(Units.Player p)
    {
        try
        {
            SocialState.Of(p).DisablePartyInvite = await Store.GetDisablePartyInviteAsync(p.CharId);
            await Friends.LoadAsync(p);
        }
        catch (Exception ex) { Log($"social: login {p.Character.Name}: {ex.Message}"); }
        await Parties.LoginAsync(p);
    }

    /// <summary>map_quit: party_send_logout and the friends' offline toggle.</summary>
    public void Logout(Units.Player p)
    {
        Parties.OnLogout(p);
        Friends.OnLogout(p);
    }

    /// <summary>clif_parse_LoadEndAck for parties and friends; on the map's queue after the player was added.</summary>
    public void LoadEnd(MapInstance map, Units.Player p, bool connectNew)
    {
        Parties.OnLoadEnd(map, p, connectNew);
        if (connectNew) Friends.OnLoadEnd(p);
    }
}
