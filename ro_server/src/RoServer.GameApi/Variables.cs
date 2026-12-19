// Variables group (docs/2-dev/22-server/227-csharp-server-prd.md §5.4): rAthena's script variables for callers outside the
// script layer (new content, GMs, the server MCP). The name picks the scope by its prefix, as rathena's get_val_
// does (src/map/script.cpp:2685-2835), and the same stores scripts use are read and written, so a value set here
// is the value an NPC script sees and is saved with the character (char_var / account_var / server_var).
namespace RoServer.GameApi;

/// <summary>
/// Script variables by name. Scopes by prefix: <c>name</c> character (saved), <c>@name</c> character (temporary),
/// <c>$name</c> server (saved), <c>$@name</c> server (temporary), <c>#name</c> account (saved), <c>##name</c> account,
/// all servers (saved). A name ending in <c>$</c> holds text (GetText / SetText), others numbers. Names are
/// case-insensitive (§5.4). <c>.name</c>, <c>.@name</c> and <c>'name</c> (NPC, script run and instance) stay inside the
/// script layer: InvalidArgument here.
/// Character and account scopes act on ctx.Subject: NoSubject without one, NotFound while that character is not
/// online (its variables are not loaded). InvalidArgument for a bad name, a negative index, a number/text mismatch
/// or text longer than 254 bytes; Unavailable when the server has no variable store.
/// </summary>
public interface IVariablesApi
{
    /// <summary>A number variable (0 when unset).</summary>
    ApiResult<long> Get(CallContext ctx, string name, int index = 0);

    /// <summary>Sets a number variable; 0 deletes it, as in rathena.</summary>
    ApiResult Set(CallContext ctx, string name, long value, int index = 0);

    /// <summary>A text variable (empty when unset), raw bytes as stored (§5.9).</summary>
    ApiResult<TextBytes> GetText(CallContext ctx, string name, int index = 0);

    /// <summary>Sets a text variable; empty deletes it.</summary>
    ApiResult SetText(CallContext ctx, string name, TextBytes value, int index = 0);

    /// <summary>Every element of a number array from index 0 to getarraysize - 1 (unset elements are 0).</summary>
    ApiResult<IReadOnlyList<long>> GetArray(CallContext ctx, string name);

    /// <summary>setarray: values go to start, start + 1, ...</summary>
    ApiResult SetArray(CallContext ctx, string name, int start, IReadOnlyList<long> values);
}
