// New content (docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #22, #31, §6.6): the contract between
// content written in C# (RoServer.Content and other content assemblies) and the content host
// (RoServer.Scripting/ContentHost). Content only declares what it adds; the host places the
// NPCs, opens a dialog session per click (§5.7, the same path as rAthena NPCs), keeps the
// subscriptions and timers, and removes all of it again when the content is reloaded.
// Handlers are delegates: registration is not an API call (P2 applies to the operations the
// handlers make, which all go through IGameApi).
namespace RoServer.GameApi;

/// <summary>
/// A unit of new content. The content host creates every public, non-abstract class with a public
/// parameterless constructor that implements this interface and calls Register once per load.
/// Register only declares; game state is changed by the handlers, through the Game API.
/// </summary>
public interface IContentModule
{
    void Register(IContentRegistry content);
}

/// <summary>
/// An NPC added by content. Name follows rAthena's npc_parsename: "Display::Unique" gives the
/// unique name after "::", otherwise the whole name is unique ("Guide#ct1" shows as "Guide").
/// The unique name may not be used by an rAthena NPC script too (checked at load).
/// Dir is rAthena's 0..7; Sprite is the class (a JT_* number or a mob id), as in an NPC line.
/// </summary>
public sealed record ContentNpcSpec(string Name, string Map, int X, int Y, int Dir, int Sprite);

/// <summary>
/// A player clicked a content NPC. Context carries Caller (Content, with the NPC id), Subject
/// (the player) and Session (the open dialog session): pass it to every Game API call.
/// </summary>
public sealed record ContentClick(int NpcId, int CharId, CallContext Context);

/// <summary>What a module declares while it is registered; everything lives until the content is unloaded.</summary>
public interface IContentRegistry
{
    /// <summary>The Game API the handlers use (with Caller kind Content, §5.11).</summary>
    IGameApi Api { get; }

    /// <summary>
    /// Places an NPC. onClick runs on the player's map queue with a dialog session already open; when it
    /// returns, the session ends without telling the client (like a script that reaches end), so finish
    /// the dialog with Dialog.Close. A waiting step answers Cancelled when the player leaves, warps or
    /// disconnects, or when the content is reloaded.
    /// </summary>
    void Npc(ContentNpcSpec npc, Func<ContentClick, ValueTask> onClick);

    /// <summary>Subscribes to a game event (§5.5) for as long as the content is loaded.</summary>
    void On<T>(Action<T> handler) where T : GameEvent;

    /// <summary>Calls tick every interval (first call after one interval) for as long as the content is loaded.</summary>
    void Every(TimeSpan interval, Func<ValueTask> tick);

    /// <summary>Writes to the server log.</summary>
    void Log(string message);
}

/// <summary>
/// Thrown by content helpers when a dialog step answers Cancelled or SessionClosed (§5.7): the player
/// left, cancelled the menu, or the content was reloaded. The content host ends the click quietly;
/// use try/finally in a handler for clean-up.
/// </summary>
public sealed class DialogEndedException(ResultCode code) : Exception($"dialog ended: {code}")
{
    public ResultCode Code { get; } = code;
}
