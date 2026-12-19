// Wave 0 P0-3 / P0-4 (918-code-review-and-refactor-plan.md §2): script variables are marked saved only after the
// transaction commits; PlayerStore forgets a character's save queue, gate and written sequence on Unload; an economy
// commit never writes a snapshot older than the one already in the database.
using RoServer.Core.Units;
using RoServer.Modules.Persistence;
using RoServer.Scripting.Runtime;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class Wave0PersistenceTests(ServerFixture f)
{
    private sealed class NullClient : RoServer.Core.IClient
    {
        public void Send(RoServer.Protocol.IPacket packet) { }
        public void Disconnect() { }
    }

    private async Task<(Player P, PlayerStore Store, Db Db, CharStore Chars)> OfflinePlayerAsync(ScriptVariables? vars = null)
    {
        var user = "w" + Guid.NewGuid().ToString("N")[..10];
        var aid = await f.Server.Accounts.CreateAsync(user, "secret", 'M', f.Config.PasswordIterations);
        var cid = await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "W" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "prontera", LastX = 156, LastY = 191, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M",
        }, []);
        var db = new Db(f.Config.Database);
        var chars = new CharStore(db);
        var store = new PlayerStore(db, chars);
        if (vars is not null) store.ScriptVars = new ScriptVarStore(db, vars);
        var p = new Player(new NullClient(), aid, 0, (await chars.GetAsync(cid))!);
        await store.LoadAsync(p);
        return (p, store, db, chars);
    }

    private ScriptVariables FreshVars(Func<int, int> accountOf) => new(f.Server.Npcs!.Environment.Str, _ => true, accountOf);

    [Fact]
    public async Task ARolledBackSaveWritesTheScriptVariablesAgainNextTime()
    {
        var aid = 0;
        var vars = FreshVars(_ => aid);
        var (p, store, db, _) = await OfflinePlayerAsync(vars);
        aid = p.AccountId;
        Assert.True(vars.SetNum(p.CharId, "W0_Var", 11));
        Assert.True(vars.SetNum(p.CharId, "#W0_ACC", 12));

        store.Faults.Arm(1); // the economy commit fails before COMMIT
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveManyAsync([new SaveSnapshot(p)]));
        await store.SaveAsync(new SaveSnapshot(p)); // nothing changed since: before Wave 0 the variables were skipped

        var check = FreshVars(_ => p.AccountId);
        await using (var c = await db.OpenAsync()) await new ScriptVarStore(db, check).LoadCharAsync(c, p.CharId, p.AccountId);
        Assert.Equal(11, check.GetNum(p.CharId, "W0_Var"));
        Assert.Equal(12, check.GetNum(p.CharId, "#W0_ACC"));
    }

    [Fact]
    public async Task UnloadForgetsTheSaveStateAndALaterSaveStillWorks()
    {
        var (p, store, _, chars) = await OfflinePlayerAsync();
        await store.SaveAsync(new SaveSnapshot(p));
        Assert.True(store.Tracks(p.CharId));
        store.Unload(p.CharId);
        Assert.False(store.Tracks(p.CharId)); // before Wave 0 the queue, gate and sequence stayed for good

        p.Character.Zeny = 4321;
        await store.SaveAsync(new SaveSnapshot(p));
        Assert.Equal(4321, (await chars.GetAsync(p.CharId))!.Zeny);
    }

    [Fact]
    public async Task UnloadWhileASaveIsQueuedKeepsTheScriptVariablesForThatSave()
    {
        // code review round 4 R4-1: Unload dropped the variables before it looked at the queue, so the queued save
        // found them gone (ScriptVarStore.SaveCharAsync skips a character that is not loaded) and wrote none
        var aid = 0;
        var vars = FreshVars(_ => aid);
        var (p, store, db, _) = await OfflinePlayerAsync(vars);
        aid = p.AccountId;
        Assert.True(vars.SetNum(p.CharId, "W0_Queued", 21));
        Assert.True(vars.SetNum(p.CharId, "#W0_QACC", 22));
        Task saved;
        using (await store.HoldSavesAsync())
        {
            saved = store.SaveAsync(new SaveSnapshot(p));
            store.Unload(p.CharId); // the save is queued: the save state and the variables stay
            Assert.True(store.Tracks(p.CharId));
            Assert.True(vars.IsLoaded(p.CharId));
        }
        await saved;
        var check = FreshVars(_ => p.AccountId);
        await using (var c = await db.OpenAsync()) await new ScriptVarStore(db, check).LoadCharAsync(c, p.CharId, p.AccountId);
        Assert.Equal(21, check.GetNum(p.CharId, "W0_Queued"));
        Assert.Equal(22, check.GetNum(p.CharId, "#W0_QACC"));
        store.Unload(p.CharId); // nothing queued now: everything goes
        Assert.False(store.Tracks(p.CharId));
        Assert.False(vars.IsLoaded(p.CharId));
    }

    [Fact]
    public async Task AnEconomyCommitDoesNotWriteAnOlderSnapshotOverANewerOne()
    {
        var (p, store, _, chars) = await OfflinePlayerAsync();
        p.Character.Zeny = 100;
        var older = new SaveSnapshot(p);
        p.Character.Zeny = 200;
        await store.SaveAsync(new SaveSnapshot(p));
        await store.SaveManyAsync([older]);
        Assert.Equal(200, (await chars.GetAsync(p.CharId))!.Zeny);
    }
}
