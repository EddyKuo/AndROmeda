// One dialog session with a player (docs/2-dev/22-server/227-csharp-server-prd.md §5.7), wrapped for C#
// content: text goes out as UTF-8 (the client shows dialog text as UTF-8; new content writes
// Chinese directly, §5.9), and a step that answers Cancelled or SessionClosed throws
// DialogEndedException so the handler unwinds; the content host ends the click quietly.
using System.Text;
using RoServer.GameApi;

namespace RoServer.Content.Authoring;

public sealed class Talk
{
    internal Talk(IGameApi api, ContentClick click)
    {
        Api = api;
        Context = click.Context;
        CharId = click.CharId;
        NpcId = click.NpcId;
    }

    /// <summary>The whole Game API; pass Context to every call.</summary>
    public IGameApi Api { get; }
    /// <summary>Caller = this NPC (Content), Subject = the player, Session = this dialog.</summary>
    public CallContext Context { get; }
    public int CharId { get; }
    public int NpcId { get; }

    /// <summary>Dialog text: UTF-8 bytes, as written.</summary>
    public static TextBytes Text(string text) => new(Encoding.UTF8.GetBytes(text));

    // ---------------------------------------------------------------- dialog (§5.7)

    /// <summary>mes: one line in the dialog window.</summary>
    public void Say(string line) => Step(Api.Dialog.Say(Context, Text(line)).Code, "Say");

    /// <summary>next: shows the next button and waits for it.</summary>
    public async Task Next() => Step((await Api.Dialog.Next(Context)).Code, "Next");

    /// <summary>select: shows a menu and returns the chosen option, 1-based. Cancelling the menu ends the dialog.</summary>
    public async Task<int> Choose(params string[] options)
    {
        if (options.Length == 0) throw new ArgumentException("a menu needs at least one option", nameof(options));
        if (options.Any(o => o.Contains(':', StringComparison.Ordinal)))
            throw new ArgumentException("menu options are separated by ':' and cannot contain it", nameof(options));
        var r = await Api.Dialog.Choose(Context, Text(string.Join(':', options)));
        Step(r.Code, "Choose");
        return r.Value;
    }

    /// <summary>input with a number.</summary>
    public async Task<int> InputNumber()
    {
        var r = await Api.Dialog.InputNumber(Context);
        Step(r.Code, "InputNumber");
        return r.Value;
    }

    /// <summary>input with a string (the bytes the client sent, read as UTF-8).</summary>
    public async Task<string> InputText()
    {
        var r = await Api.Dialog.InputText(Context);
        Step(r.Code, "InputText");
        return r.Value is null ? "" : Encoding.UTF8.GetString(r.Value.Bytes);
    }

    /// <summary>close: shows the close button and waits; the dialog is over afterwards.</summary>
    public async Task Close() => Step((await Api.Dialog.Close(Context)).Code, "Close");

    /// <summary>end after next / close2: removes the window without a button.</summary>
    public void End() => Step(Api.Dialog.End(Context).Code, "End");

    /// <summary>cutin: an image beside the dialog (position 255 removes it).</summary>
    public void Cutin(string image, int position) => Step(Api.Dialog.Cutin(Context, TextBytes.From(image), position).Code, "Cutin");

    // ---------------------------------------------------------------- the player

    /// <summary>The player's current values (name, level, zeny, position...).</summary>
    public PlayerInfo Player => Api.Player.Get(Context, CharId) is { Ok: true, Value: { } p } ? p : throw new DialogEndedException(ResultCode.NotFound);

    /// <summary>countitem.</summary>
    public int Count(int itemId) => Api.Inventory.Count(Context, itemId).Value;

    /// <summary>getitem: Ok, Overweight, InventoryFull or NotFound (nothing given unless Ok).</summary>
    public ResultCode Give(int itemId, int amount = 1) => Api.Inventory.Give(Context, new ItemAmount(itemId, amount)).Code;

    /// <summary>delitem: Ok or NotEnoughItems (nothing taken).</summary>
    public ResultCode Take(int itemId, int amount = 1) => Api.Inventory.Take(Context, new ItemAmount(itemId, amount)).Code;

    /// <summary>warp: ends this dialog (the session is cancelled when the player changes map).</summary>
    public async Task<ResultCode> Warp(string map, int x, int y) => (await Api.Movement.Warp(Context, new MapPosition(map, x, y))).Code;

    // ---------------------------------------------------------------- variables (IVariablesApi, PRD §5.4)

    /// <summary>A number variable of this player ("name" saved, "@name" temporary, "#name" account) or a server one
    /// ("$name"); null when it cannot be read (the player's variables are not loaded).</summary>
    public long? GetVar(string name, int index = 0) => Api.Variables.Get(Context, name, index) is { Ok: true } r ? r.Value : null;

    /// <summary>set: Ok, or why nothing was written (NotFound when the player's variables are not loaded).</summary>
    public ResultCode SetVar(string name, long value, int index = 0) => Api.Variables.Set(Context, name, value, index).Code;

    private static void Step(ResultCode code, string step)
    {
        switch (code)
        {
            case ResultCode.Ok: return;
            case ResultCode.Cancelled or ResultCode.SessionClosed: throw new DialogEndedException(code);
            default: throw new InvalidOperationException($"Dialog.{step}: {code}");
        }
    }
}
