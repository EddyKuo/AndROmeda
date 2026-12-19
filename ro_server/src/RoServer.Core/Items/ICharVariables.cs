// Permanent character variables (rathena pc_readreg2 / pc_setreg2 on char_reg_num) for Core systems that keep a
// copy of one (roulette points: ROULETTE_*_VAR, pc.hpp:54-56). Core cannot reference the script layer, so
// RoServer.Host connects this to the NPC runtime's variable store (Scripting/Runtime/ScriptVariables.cs), which
// the persistence layer loads and saves with the character (char_var). Written for ro_server.
namespace RoServer.Core.Items;

public interface ICharVariables
{
    /// <summary>Whether the character's variables are loaded (pc_reg_received has run).</summary>
    bool IsLoaded(int charId);

    /// <summary>pc_readreg2: the number variable of a loaded character, 0 when unset or not loaded.</summary>
    long GetNum(int charId, string name);

    /// <summary>pc_setreg2; false when the character's variables are not loaded.</summary>
    bool SetNum(int charId, string name, long value);
}
