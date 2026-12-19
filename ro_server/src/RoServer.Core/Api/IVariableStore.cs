// Where the Game API's Variables group (VariablesApiService.cs, PRD §5.4) reads and writes script variables.
// Core cannot reference the script layer, so RoServer.Host connects this to the NPC runtime's stores
// (Scripting/Runtime/ScriptVariables.cs), which ScriptVarStore loads and saves with the character (char_var,
// account_var) and on its own ('$' in server_var). Names arrive validated, with their prefix (get_val_ picks the
// store by it, rathena script.cpp:2685-2835). Written for ro_server.
namespace RoServer.Core.Api;

public interface IVariableStore
{
    /// <summary>Whether the character's stores are loaded (pc_reg_received has run); '$' names need no character.</summary>
    bool IsLoaded(int charId);

    long GetNum(int charId, string name, uint index);
    byte[] GetStr(int charId, string name, uint index);

    /// <summary>pc_setreg / mapreg_setreg; false when the store is not loaded.</summary>
    bool SetNum(int charId, string name, uint index, long value);
    bool SetStr(int charId, string name, uint index, byte[] value);

    /// <summary>script_array_highest_key: highest used index + 1, 0 for an unset array.</summary>
    uint ArraySize(int charId, string name);
}
