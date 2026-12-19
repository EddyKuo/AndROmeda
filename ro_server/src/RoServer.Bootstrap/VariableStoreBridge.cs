// The Game API's Variables group (Core/Api/IVariableStore.cs) on the script variable stores, the same ones NPC and
// item scripts use and ScriptVarStore saves: char_var / account_var with the character, server_var for '$'.
using RoServer.Core.Api;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Bootstrap;

public sealed class VariableStoreBridge(ScriptVariables vars) : IVariableStore
{
    public bool IsLoaded(int charId) => vars.IsLoaded(charId);

    // '$' names live in mapreg_db and need no character (ScriptVariables.StoreFor wants one that is loaded)
    private RegDb? Store(int charId, string name) => name.StartsWith('$') ? vars.Server : vars.StoreFor(charId, name);

    public long GetNum(int charId, string name, uint index) => Store(charId, name)?.GetNum(vars.Uid(name, index)) ?? 0;

    public byte[] GetStr(int charId, string name, uint index) => Store(charId, name)?.GetStr(vars.Uid(name, index)) ?? [];

    public bool SetNum(int charId, string name, uint index, long value)
    {
        if (Store(charId, name) is not { } db) return false;
        db.SetNum(vars.Uid(name, index), value);
        return true;
    }

    public bool SetStr(int charId, string name, uint index, byte[] value)
    {
        if (Store(charId, name) is not { } db) return false;
        db.SetStr(vars.Uid(name, index), value);
        return true;
    }

    public uint ArraySize(int charId, string name) =>
        Store(charId, name)?.HighestKey(vars.Strings.Add(name), name.EndsWith('$')) ?? 0;
}
