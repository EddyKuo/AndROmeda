// Pet group (§5.4 Pet, M5): taming, eggs and the pet that follows a player, as rathena's pet.cpp runs them.
// Values and the interface only; RoServer.Core implements them (Core/Units/PetPort.cs, Core/Api/PetApiService.cs).
using System.Text.Json.Serialization;

namespace RoServer.GameApi;

/// <summary>e_pet_catch_flag (rathena src/map/pet.hpp:68-73): which monsters a lure may tame.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PetCatchMode>))]
public enum PetCatchMode { Normal = 0, UniversalNoBoss = 1, UniversalAll = 2 }

/// <summary>The pet menu (CZ_COMMAND_PET, pet_menu).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PetCommand>))]
public enum PetCommand { Status = 0, Feed = 1, Performance = 2, ReturnToEgg = 3, Unequip = 4 }

/// <summary>
/// The pet that is out of its egg (getpetinfo's PETINFO_* values, s_pet). Intimacy is 0..1000 and hunger 0..100;
/// BlockId is the pet unit's id on the map; FoodId the item it eats.
/// </summary>
public sealed record PetInfo(int PetId, int Class, string Name, int Intimacy, int Hunger, bool Renamed, int Level,
    int BlockId, int EggId, int FoodId, int Equip, bool Autofeed, MapPosition Position);

/// <summary>Pets (rathena catchpet, birthpet, makepet, getpetinfo, @petfriendly and @pethungry).</summary>
public interface IPetApi
{
    /// <summary>
    /// catchpet / pet: starts taming with the lure item (the client then picks a monster). NotFound when the item
    /// does not exist, InvalidArgument for a flag outside PetCatchMode.
    /// </summary>
    ApiResult StartCapture(CallContext ctx, int lureItemId, PetCatchMode mode);
    /// <summary>birthpet / bpet: opens the egg list. Unavailable when a pet is out already (nothing is sent).</summary>
    ApiResult OpenEggList(CallContext ctx);
    /// <summary>makepet: puts the egg of a new pet of monster mobId into the inventory. NotFound when the monster is no pet.</summary>
    ApiResult Make(CallContext ctx, int mobId);
    /// <summary>pet_create_egg: eggItemId is the egg of a pet in pet_db; a new pet is made and its egg given.
    /// NotFound when the item is no pet egg, Unavailable when the egg could not be made (no free inventory slot).</summary>
    ApiResult CreateEgg(CallContext ctx, int eggItemId);
    /// <summary>getpetinfo: the subject's pet. NotFound when no pet is out.</summary>
    ApiResult<PetInfo> GetInfo(CallContext ctx, int charId);
    /// <summary>The pet menu for the subject's pet (feed, perform, return to egg ...). Unavailable when there is no pet to command.</summary>
    ApiResult Command(CallContext ctx, PetCommand command);
    /// <summary>@petfriendly: sets the intimacy (0..1000). NotFound without a pet, InvalidArgument out of range.</summary>
    ApiResult SetIntimacy(CallContext ctx, int value);
    /// <summary>@pethungry: sets the hunger (0..100). NotFound without a pet, InvalidArgument out of range.</summary>
    ApiResult SetHunger(CallContext ctx, int value);
}
