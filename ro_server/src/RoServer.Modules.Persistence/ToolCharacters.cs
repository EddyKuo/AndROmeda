// --add-char (Host/Program.cs): a test character made from the command line, not through the client's character
// window. Its stats (5 each) and items (knife and cotton shirt, worn) are the tool's own, not CharConf's start: the gates
// rely on them (tools/gate/crash_test.py, g4_mcp.py). The name is stored as the client's bytes like CharServer.OnMake
// (ClientText, R6-5), so a Chinese name given here shows as typed in game.
using RoServer.Bootstrap;
using RoServer.Core.Primitives;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public static class ToolCharacters
{
    public static readonly StartItem[] Items = [new(1201, 1, 2), new(2301, 1, 16)];

    /// <summary>The new character's id, or null when every one of the account's maxCharacters slots is taken.</summary>
    public static async Task<int?> AddAsync(ICharStore store, AccountRow account, string name, string map, short x, short y, int maxCharacters)
    {
        var existing = await store.ListAsync(account.AccountId);
        var slot = Enumerable.Range(0, maxCharacters).Where(n => existing.All(c => c.CharNum != n)).Select(n => (int?)n).FirstOrDefault();
        if (slot is null) return null;
        var row = new CharacterRow
        {
            AccountId = account.AccountId, CharNum = (short)slot.Value,
            Name = ClientText.FromText(name), Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = map, LastX = x, LastY = y, SaveMap = map, SaveX = x, SaveY = y, Sex = account.Sex == "F" ? "F" : "M",
        };
        return await store.CreateAsync(row, Items);
    }
}
