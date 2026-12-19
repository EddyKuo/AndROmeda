// Core's permanent character variables (Core/Items/ICharVariables.cs: roulette points) on the script variable store,
// which ScriptVarStore loads and saves with the character (char_reg_num).
using RoServer.Core.Items;
using RoServer.Scripting.Runtime;

namespace RoServer.Bootstrap;

public sealed class CharVariablesBridge(ScriptVariables vars) : ICharVariables
{
    public bool IsLoaded(int charId) => vars.IsLoaded(charId);
    public long GetNum(int charId, string name) => vars.GetNum(charId, name);
    public bool SetNum(int charId, string name, long value) => vars.SetNum(charId, name, value);
}
