// The pet table (db/migrations/0006_pets.sql): rathena's inter-server pet calls (src/char/int_pet.cpp
// inter_pet_tosql / inter_pet_fromsql / inter_pet_delete, commit 1c33058) over PostgreSQL. A save also keeps
// char.pet_id in step: the pet that is out of its egg, NULL when it went back (map_session_data status.pet_id).
// Written for ro_server.
using Dapper;
using Npgsql;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class PetStore(Db db) : IPetStorage
{
    private sealed record PetRow(int PetId, int Class, string Name, int? AccountId, int? CharId, short Level, int EggId, int Equip,
        short Intimate, short Hungry, bool RenameFlag, bool Incubate, bool Autofeed, long Version)
    {
        public PetRecord ToRecord() => new()
        {
            PetId = PetId, Class = Class, Name = Name, AccountId = AccountId ?? 0, CharId = CharId ?? 0, Level = Level, EggId = EggId,
            Equip = Equip, Intimate = Intimate, Hungry = Hungry, RenameFlag = RenameFlag, Incubate = Incubate, Autofeed = Autofeed,
            Version = Version,
        };
    }

    private const string Select =
        """
        SELECT p.pet_id AS PetId, p.class AS Class, p.name AS Name, p.account_id AS AccountId, p.char_id AS CharId, p.level AS Level,
               p.egg_id AS EggId, p.equip AS Equip, p.intimate AS Intimate, p.hungry AS Hungry, p.rename_flag AS RenameFlag,
               p.incubate AS Incubate, p.autofeed AS Autofeed, p.version AS Version
        FROM pet p
        """;

    private static object Args(PetRecord p) => new
    {
        p.PetId, p.Class, p.Name, AccountId = p.AccountId == 0 ? (int?)null : p.AccountId, CharId = p.CharId == 0 ? (int?)null : p.CharId,
        Level = (short)p.Level, p.EggId, p.Equip, Intimate = (short)Math.Clamp(p.Intimate, 0, 1000), Hungry = (short)Math.Clamp(p.Hungry, 0, 100),
        p.RenameFlag, p.Incubate, p.Autofeed, p.Version,
    };

    public async Task<int> CreateAsync(PetRecord pet)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteScalarAsync<int>(
            """
            INSERT INTO pet (class, name, account_id, char_id, level, egg_id, equip, intimate, hungry, rename_flag, incubate, autofeed, version)
            VALUES (@Class, @Name, @AccountId, @CharId, @Level, @EggId, @Equip, @Intimate, @Hungry, @RenameFlag, @Incubate, @Autofeed, @Version)
            RETURNING pet_id
            """, Args(pet));
    }

    // rathena's inter-server messages arrive in order; here the calls of one pet wait for each other in call order
    // (the gate is taken before the first await), so a load after a save reads what was saved.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SemaphoreSlim> Gates = new();

    private static async Task<T> InOrder<T>(int petId, Func<Task<T>> job)
    {
        var gate = Gates.GetOrAdd(petId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try { return await job(); }
        finally { gate.Release(); }
    }

    public Task<PetRecord?> LoadAsync(int petId) => InOrder(petId, async () =>
    {
        await using var c = await db.OpenAsync();
        return (await c.QuerySingleOrDefaultAsync<PetRow>($"{Select} WHERE p.pet_id = @petId", new { petId }))?.ToRecord();
    });

    public Task SaveAsync(PetRecord pet) => InOrder(pet.PetId, async () =>
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await WriteAsync(c, tx, pet);
        await tx.CommitAsync();
        return true;
    });

    public Task DeleteAsync(int petId) => InOrder(petId, async () =>
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("DELETE FROM pet WHERE pet_id = @petId", new { petId }); // char.pet_id: ON DELETE SET NULL
        Gates.TryRemove(petId, out _);
        return true;
    });

    /// <summary>
    /// inter_pet_tosql for an existing pet, inside a character save (chrif_save saves the pet that is out). Only a copy
    /// newer than the row is applied (pet.version, 0010_pet_version.sql): an autosave snapshot taken before the pet went
    /// back into its egg reaches the database after that save and would otherwise mark the pet hatched again. The
    /// UPDATE's row lock orders two writers; the loser sees the newer version and changes nothing, char.pet_id included.
    /// </summary>
    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, PetRecord pet)
    {
        var n = await c.ExecuteAsync(
            """
            UPDATE pet SET class = @Class, name = @Name, account_id = @AccountId, char_id = @CharId, level = @Level, egg_id = @EggId,
                   equip = @Equip, intimate = @Intimate, hungry = @Hungry, rename_flag = @RenameFlag, incubate = @Incubate, autofeed = @Autofeed,
                   version = @Version
            WHERE pet_id = @PetId AND version < @Version
            """, Args(pet), tx);
        if (n == 0) return; // deleted meanwhile (its intimacy ran out), or a newer copy is written already
        if (pet.Incubate)
            await c.ExecuteAsync("""UPDATE "char" SET pet_id = NULL WHERE pet_id = @PetId""", new { pet.PetId }, tx);
        else if (pet.CharId != 0)
            await c.ExecuteAsync("""UPDATE "char" SET pet_id = @PetId WHERE char_id = @CharId""", new { pet.PetId, pet.CharId }, tx);
    }

    /// <summary>
    /// pc_authok -> intif_request_petdata(status.pet_id): the pet that was out when the character logged out, kept
    /// for the first load end (PetPort.LoadEnd). Also points the player's pet calls at this store.
    /// </summary>
    public async Task LoadActiveAsync(NpgsqlConnection c, Player p)
    {
        var st = PetOwnerState.Of(p);
        st.Storage = this;
        var row = await c.QuerySingleOrDefaultAsync<PetRow>(
            $"""{Select} JOIN "char" ch ON ch.pet_id = p.pet_id WHERE ch.char_id = @cid""", new { cid = p.CharId });
        // mapif_load_pet: a hatched pet loads only for its owner (a pet in its egg is never char.pet_id: WriteAsync)
        if (row is not null && !row.Incubate && row.CharId == p.CharId) st.Pending = row.ToRecord();
    }
}
