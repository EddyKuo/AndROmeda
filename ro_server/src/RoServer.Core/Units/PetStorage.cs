// Where pet rows live (rathena's inter server: intif_create_pet, intif_request_petdata, intif_save_petdata,
// intif_delete_petdata; src/char/int_pet.cpp). Core only sees this interface; the Host implements it over
// PostgreSQL (Persistence/PetStore.cs). Calls are asynchronous like rathena's inter-server messages: the
// answer comes back on the owner's map queue. Written for ro_server.
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using RoServer.Core.World;

namespace RoServer.Core.Units;

public interface IPetStorage
{
    /// <summary>inter_pet_tosql(-1, p): inserts a new pet and returns its pet_id.</summary>
    Task<int> CreateAsync(PetRecord pet);
    /// <summary>inter_pet_fromsql; null when there is no such pet.</summary>
    Task<PetRecord?> LoadAsync(int petId);
    /// <summary>inter_pet_tosql(pet_id, p), and char.pet_id of the owner (set while hatched, cleared in the egg).</summary>
    Task SaveAsync(PetRecord pet);
    /// <summary>inter_pet_delete.</summary>
    Task DeleteAsync(int petId);
}

/// <summary>Pets in memory (tests and servers without a database).</summary>
public sealed class InMemoryPetStorage : IPetStorage
{
    /// <summary>The default for players the Host did not give a storage (tests, servers without a database).</summary>
    public static InMemoryPetStorage Shared { get; } = new();

    private readonly ConcurrentDictionary<int, PetRecord> _pets = new();
    private int _next;

    public IReadOnlyCollection<PetRecord> All => _pets.Values.Select(p => p.Clone()).ToList();

    public Task<int> CreateAsync(PetRecord pet)
    {
        var id = Interlocked.Increment(ref _next);
        var copy = pet.Clone();
        copy.PetId = id;
        _pets[id] = copy;
        return Task.FromResult(id);
    }

    public Task<PetRecord?> LoadAsync(int petId) => Task.FromResult(_pets.TryGetValue(petId, out var p) ? p.Clone() : null);

    /// <summary>Like PetStore: an existing pet only takes a newer version (PetRecord.ForWrite).</summary>
    public Task SaveAsync(PetRecord pet)
    {
        var copy = pet.Clone();
        _pets.AddOrUpdate(pet.PetId, copy, (_, old) => old.Version < copy.Version ? copy : old);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int petId)
    {
        _pets.TryRemove(petId, out _);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The pet side of map_session_data: sd->pd, the pet loaded at login before it is placed, the egg-list menu
/// (menuskill_id SA_TAMINGMONSTER) and the taming in progress (pet_catchprocesses). Kept beside Player so the
/// Player class needs no pet fields.
/// </summary>
public sealed class PetOwnerState
{
    private static readonly ConditionalWeakTable<Player, PetOwnerState> States = new();

    public static PetOwnerState Of(Player p) => States.GetValue(p, _ => new PetOwnerState());

    /// <summary>Where this player's pets are read and written; the Host points it at the database at login.</summary>
    public IPetStorage Storage { get; set; } = InMemoryPetStorage.Shared;
    /// <summary>sd->pd.</summary>
    public Pet? Pet { get; internal set; }
    /// <summary>sd->status.pet_id.</summary>
    public int PetId { get; internal set; }
    /// <summary>The hatched pet read at login (pc_authok -> intif_request_petdata), placed at the first load end.</summary>
    public PetRecord? Pending { get; set; }
    /// <summary>menuskill_id == SA_TAMINGMONSTER and menuskill_val == -1 (clif_sendegg).</summary>
    internal bool EggMenuOpen;
    /// <summary>s_pet_catch_process: the lure and flag of the taming started by pet_catch_process_start.</summary>
    internal (int Item, int Flag)? Catch;
}
