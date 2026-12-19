// The authoring model for new NPCs (docs/2-dev/22-server/227-csharp-server-prd.md §6.6; how-to in
// docs/2-dev/23-story/232-content-npc-howto.md). A content NPC is a class: where it stands, what it looks
// like, and an async OnClick that talks to the player through the Game API only (F1: this project
// references RoServer.GameApi and nothing else).
using RoServer.GameApi;

namespace RoServer.Content.Authoring;

/// <summary>
/// One NPC written in C#. Public, non-abstract and with a parameterless constructor, it is found and
/// placed by the content host. Clicks open a dialog session exactly like an rAthena NPC's.
/// </summary>
public abstract class ContentNpc : IContentModule
{
    private IGameApi? _api;

    /// <summary>
    /// Name ("Display#suffix" or "Display::Unique", as in an NPC script line), map, position, direction (0..7)
    /// and sprite (a JT_* number from upstream/rathena/src/map/npc.hpp or a mob id).
    /// </summary>
    protected abstract ContentNpcSpec Spec { get; }

    /// <summary>The player clicked. Runs on the player's map queue; finish with talk.Close().</summary>
    protected abstract Task OnClick(Talk talk);

    /// <summary>Events and timers this NPC needs (content.On, content.Every). Called once per load.</summary>
    protected virtual void Setup(IContentRegistry content) { }

    /// <summary>The Game API, for event handlers and timers (use talk.Api inside OnClick).</summary>
    protected IGameApi Api => _api ?? throw new InvalidOperationException("the NPC is not registered yet");

    /// <summary>A context for calls outside a dialog (events, timers): Caller is this content, Subject the player or 0.</summary>
    protected static CallContext ContextFor(int charId) => new(new Caller(CallerKind.Content), charId, 0, ApiVersion.Current);

    public void Register(IContentRegistry content)
    {
        _api = content.Api;
        var api = content.Api;
        content.Npc(Spec, click => new ValueTask(OnClick(new Talk(api, click))));
        Setup(content);
    }
}
