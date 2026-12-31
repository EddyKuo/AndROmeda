// The storage the login, char and map servers use, as interfaces (code review §6.2 Wave 1 Step 2): the network code does
// not name the PostgreSQL classes (Persistence/), so the persistence module can be built and swapped on its own.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Scripting.Runtime;

namespace RoServer.Bootstrap;

/// <summary>A row of table account (rathena login table, db/migrations/0001).</summary>
public sealed record AccountRow(
    int AccountId, string Userid, byte[] PasswordHash, byte[] PasswordSalt, int PasswordIter,
    string Sex, int GroupId, int State, DateTime? UnbanTime, DateTime? ExpirationTime,
    short CharacterSlots);

/// <summary>An item a new character starts with.</summary>
public sealed record StartItem(int NameId, int Amount, int EquipPos);

/// <summary>Accounts (login server, --add-account).</summary>
public interface IAccountStore
{
    Task<AccountRow?> FindAsync(string userid);
    Task<AccountRow?> GetAsync(int accountId);
    Task<int> CreateAsync(string userid, string password, char sex, int iterations, int groupId = 0, int? accountId = null);
    Task RecordLoginAsync(int accountId, string ip);
    /// <summary>logchrif_parse_requpdaccstate (loginchrif.cpp:311-346): the new state; false when it already was that.</summary>
    Task<bool> SetStateAsync(int accountId, int state);
    /// <summary>
    /// logchrif_parse_reqbanacc (loginchrif.cpp:356-400): seconds added to a running ban, else to now; the new unban time,
    /// or null when the account is unknown or the result is not in the future (no change).
    /// </summary>
    Task<DateTime?> BanAsync(int accountId, int seconds, DateTime now);
}

/// <summary>Characters (table "char"): the char server's list, create and delete, the map server's load.</summary>
public interface ICharStore
{
    Task<List<CharacterRow>> ListAsync(int accountId);
    Task<CharacterRow?> GetAsync(int charId);
    Task<bool> NameTakenAsync(string name);
    /// <summary>chmapif_parse_fwlog_changestatus's lookup (char_mapif.cpp:768-781): the account and character of a name.</summary>
    Task<(int AccountId, int CharId)?> FindByNameAsync(string name);
    Task<int> CreateAsync(CharacterRow ch, IEnumerable<StartItem> items, int? charId = null);
    Task SetLastLoginAsync(int charId);
    Task SetDeleteDateAsync(int charId, DateTime? when);
    Task DeleteAsync(int charId);
}

/// <summary>A copy of what a save writes, taken on the player's map queue (IPlayerStore.Capture).</summary>
public interface IPlayerSnapshot
{
    /// <summary>Call on the player's map queue after the save: live items take the row ids the save gave them.</summary>
    void Apply();
}

/// <summary>What a player carries, loaded on entering and saved on autosave, map change and logout.</summary>
public interface IPlayerStore
{
    Task LoadAsync(Player p);
    /// <summary>Call on the player's map queue. lastMap: the map the player was just taken off (logout).</summary>
    IPlayerSnapshot Capture(Player p, MapInstance? lastMap = null);
    /// <summary>Writes a snapshot; never one older than a snapshot of the character already written.</summary>
    Task SaveAsync(IPlayerSnapshot snapshot);
    /// <summary>The character left and its last save is done: per-character save state and script variables go.</summary>
    void Unload(int charId);
    /// <summary>Test hook: the per-character saves wait until the handle is disposed.</summary>
    Task<IDisposable> HoldSavesAsync();
    /// <summary>Rows of table item the character holds (tests).</summary>
    Task<int> CountItemsAsync(int charId);
}

/// <summary>The autotrade shops and buying stores kept over a restart (do_init_vending_autotrade).</summary>
public interface IAutotradeStore
{
    /// <summary>
    /// The stored shops that open again. Their rows stay until the save of the open shop replaces them, or RemoveShopAsync;
    /// every other row goes (load false: all of them).
    /// </summary>
    Task<List<AutotradeShop>> LoadShopsAsync(bool load);
    /// <summary>The same for the buying stores.</summary>
    Task<List<AutotradeBuyingStore>> LoadBuyingStoresAsync(bool load);
    /// <summary>A stored shop that cannot open again.</summary>
    Task RemoveShopAsync(int id);
    /// <summary>A stored buying store that cannot open again.</summary>
    Task RemoveBuyingStoreAsync(int id);
}

/// <summary>Script variables in the database: char / account ones with the character save, '$' ones on their own.</summary>
public interface IScriptVarStore
{
    ScriptVariables Vars { get; }
    /// <summary>script_load_mapreg.</summary>
    Task LoadServerAsync();
    /// <summary>script_save_mapreg, when they changed.</summary>
    Task SaveServerAsync();
}
