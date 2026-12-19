// IPersistence on PostgreSQL (db/migrations, Dapper): the stores GameServer used to build itself before Wave 1 Step 3,
// with the same tables, transactions and order of reads at the start.
using RoServer.Bootstrap;
using RoServer.Core.World;
using RoServer.Scripting.Runtime;

namespace RoServer.Modules.Persistence;

public sealed class PostgresPersistence : IPersistence
{
    public PostgresPersistence(Db db)
    {
        Db = db;
        Accounts = new AccountStore(db);
        Chars = new CharStore(db);
        Players = new PlayerStore(db, Chars);
        Autotrade = new AutotradeTables(db);
        TestTools = new DbSnapshots(db);
        PluginValues = new PluginKvStore(db);
        _fame = new FameStore(db);
    }

    private readonly FameStore _fame;

    public Db Db { get; }
    public AccountStore Accounts { get; }
    public CharStore Chars { get; }
    public PlayerStore Players { get; }
    public AutotradeTables Autotrade { get; }
    public DbSnapshots TestTools { get; }
    /// <summary>The L2 plugins' values (table plugin_kv).</summary>
    public PluginKvStore PluginValues { get; }
    /// <summary>The script variables, once ScriptVariables was called.</summary>
    public ScriptVarStore? ScriptVars { get; private set; }

    IAccountStore IPersistence.Accounts => Accounts;
    ICharStore IPersistence.Chars => Chars;
    IPlayerStore IPersistence.Players => Players;
    IAutotradeStore IPersistence.Autotrade => Autotrade;
    IDbTestTools IPersistence.TestTools => TestTools;
    IDbFaults IPersistence.Faults => Players.Faults;
    RoServer.Scripting.ContentHost.IPluginKeyValues IPersistence.PluginValues => PluginValues;

    public void Attach(GameWorld world)
    {
        Players.World = world; // the homunculus and mercenary a load attaches (CompanionStore.cs)
        world.Economy = new EconomyStore(Players); // trade, storage and NPC shop changes: one transaction each (PRD §3.2 #8)
        world.Market = new MarketStore(Db, Players); // cart, vending, buying store, mail: one transaction each (MarketStore.cs)
        world.Guilds.Store = new GuildStore(Db); // guilds (M4): int_guild.cpp's tables, GuildStore.cs
        world.Guilds.StorageStore = new GuildStorageStore(Db, Players); // guild storage and its log, GuildStorageStore.cs
        world.Guilds.CastleStore = new CastleStore(Db); // guild_castle rows, CastleStore.cs
        world.Social.Store = new SocialStore(Db); // parties and friends (M4): int_party.cpp's table, SocialStore.cs
        world.MarketShops = new NpcMarketStore(Db); // marketshop stock (table market), Core/Economy/NpcMarket.cs
        world.BarterShops = new NpcBarterStore(Db); // barter stock (table barter), Core/Economy/NpcBarter.cs
        world.AtCommandLogStore = new AtCommandLogStore(Db); // the GM command log (table atcommandlog), Core/World/AtCommandLog.cs
        world.FamilyStore = new FamilyStore(Db); // marriage and adoption (M5), M5Persistence.cs
        world.Fame.Store = _fame; // the fame lists, FameStore.cs
    }

    public async Task LoadWorldAsync(GameWorld world)
    {
        world.Clans.Load(await M5Persistence.LoadClansAsync(Db));
        world.Fame.Load(await _fame.ReadAsync());
    }

    public IScriptVarStore ScriptVariables(ScriptVariables vars, Action<string> log)
    {
        ScriptVars = new ScriptVarStore(Db, vars, log);
        Players.ScriptVars = ScriptVars;
        return ScriptVars;
    }
}
