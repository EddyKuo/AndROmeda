// The Variables service of the Game API (IVariablesApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Variables.cs:
// Game API: the Variables group (PRD §5.4) on the script variable stores (IVariableStore, set by RoServer.Host).
// Name rules follow rathena (commit 1c33058, GPL-3.0): the prefix picks the store like get_val_
// (src/map/script.cpp:2685-2835), names are identifiers as skip_word reads them (script.cpp:892-930), at most
// 32 bytes and text values at most 254 bytes (script_check_RegistryVariableLength, script.cpp:662-676).
// RegDb locks itself, so no map queue is needed.
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class VariablesApiService : ApiServiceBase, IVariablesApi
{
    internal VariablesApiService(GameApiFacade api) : base(api) { }

    /// <summary>Longest name (key varchar(32) in rathena's char_reg_num and friends).</summary>
    public const int MaxVariableName = 32;

    /// <summary>Longest text value in bytes.</summary>
    public const int MaxVariableText = 254;

    /// <summary>Most elements GetArray returns or SetArray writes in one call.</summary>
    public const int MaxVariableArray = 4096;

    private enum VarKind { Character, Account, Server }

    /// <summary>The scope of a name the API may use, or null (bad name, or a scope that stays in the script layer).</summary>
    private static VarKind? VariableKind(string name, out bool text)
    {
        text = name.EndsWith('$');
        if (name.Length is 0 or > MaxVariableName) return null;
        int start;
        VarKind kind;
        if (name.StartsWith("$@")) (start, kind) = (2, VarKind.Server);
        else if (name[0] == '$') (start, kind) = (1, VarKind.Server);
        else if (name.StartsWith("##")) (start, kind) = (2, VarKind.Account);
        else if (name[0] == '#') (start, kind) = (1, VarKind.Account);
        else if (name[0] == '@') (start, kind) = (1, VarKind.Character);
        else (start, kind) = (0, VarKind.Character); // '.', '.@' and '\'' fail the identifier check below
        var end = text ? name.Length - 1 : name.Length;
        // after a prefix skip_word reads ISALNUM, digits first too: npc/quests/quests_geffen.txt:251 reads
        // $050908_minus1_yagu (script.cpp:908-929). A bare word that starts with a digit is a number in a script.
        if (end <= start || !(char.IsAsciiLetter(name[start]) || name[start] == '_' || (start > 0 && char.IsAsciiDigit(name[start])))) return null;
        for (var i = start + 1; i < end; i++)
            if (!(char.IsAsciiLetterOrDigit(name[i]) || name[i] == '_')) return null;
        return kind;
    }

    /// <summary>Common checks; on success the store and the character id to read with (0 for '$' names).</summary>
    private ResultCode VariableAccess(CallContext ctx, string op, string name, bool wantText, out IVariableStore store, out int charId)
    {
        store = null!;
        charId = 0;
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (name is null || VariableKind(name, out var text) is not { } kind || text != wantText) return ResultCode.InvalidArgument;
        if (_world.Variables is not { } s) return ResultCode.Unavailable;
        store = s;
        if (kind == VarKind.Server) return ResultCode.Ok;
        if (ctx.Subject == 0) return ResultCode.NoSubject;
        if (_world.OnlineByChar(ctx.Subject) is null || !s.IsLoaded(ctx.Subject)) return ResultCode.NotFound;
        charId = ctx.Subject;
        return ResultCode.Ok;
    }

    ApiResult<long> IVariablesApi.Get(CallContext ctx, string name, int index)
    {
        if (VariableAccess(ctx, "Variables.Get", name, false, out var store, out var cid) is var rc and not ResultCode.Ok) return rc;
        if (index < 0) return ResultCode.InvalidArgument;
        return ApiResult<long>.Success(store.GetNum(cid, name, (uint)index));
    }

    ApiResult IVariablesApi.Set(CallContext ctx, string name, long value, int index)
    {
        if (VariableAccess(ctx, "Variables.Set", name, false, out var store, out var cid) is var rc and not ResultCode.Ok) return rc;
        if (index < 0) return ResultCode.InvalidArgument;
        return store.SetNum(cid, name, (uint)index, value) ? ApiResult.Success : ResultCode.NotFound;
    }

    ApiResult<TextBytes> IVariablesApi.GetText(CallContext ctx, string name, int index)
    {
        if (VariableAccess(ctx, "Variables.GetText", name, true, out var store, out var cid) is var rc and not ResultCode.Ok) return rc;
        if (index < 0) return ResultCode.InvalidArgument;
        return ApiResult<TextBytes>.Success(new TextBytes(store.GetStr(cid, name, (uint)index).ToArray()));
    }

    ApiResult IVariablesApi.SetText(CallContext ctx, string name, TextBytes value, int index)
    {
        if (VariableAccess(ctx, "Variables.SetText", name, true, out var store, out var cid) is var rc and not ResultCode.Ok) return rc;
        if (index < 0 || value is null || value.Bytes.Length > MaxVariableText || value.Bytes.AsSpan().Contains((byte)0))
            return ResultCode.InvalidArgument;
        return store.SetStr(cid, name, (uint)index, value.Bytes.ToArray()) ? ApiResult.Success : ResultCode.NotFound;
    }

    ApiResult<IReadOnlyList<long>> IVariablesApi.GetArray(CallContext ctx, string name)
    {
        if (VariableAccess(ctx, "Variables.GetArray", name, false, out var store, out var cid) is var rc and not ResultCode.Ok) return rc;
        var size = store.ArraySize(cid, name);
        if (size > MaxVariableArray) return ResultCode.Unavailable;
        var values = new long[size];
        for (uint i = 0; i < size; i++) values[i] = store.GetNum(cid, name, i);
        return ApiResult<IReadOnlyList<long>>.Success(values);
    }

    ApiResult IVariablesApi.SetArray(CallContext ctx, string name, int start, IReadOnlyList<long> values)
    {
        if (VariableAccess(ctx, "Variables.SetArray", name, false, out var store, out var cid) is var rc and not ResultCode.Ok) return rc;
        if (start < 0 || values is null || values.Count > MaxVariableArray) return ResultCode.InvalidArgument;
        for (var i = 0; i < values.Count; i++)
            if (!store.SetNum(cid, name, (uint)start + (uint)i, values[i])) return ResultCode.NotFound;
        return ApiResult.Success;
    }
}
