// The Pet service of the Game API (IPetApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Pet.cs:
// The Pet group of the Game API (PRD §5.4, M5). The work is done by Units/PetPort.cs; this file checks permissions
// and arguments and runs on the subject's map queue.
// Ported from rathena src/map/script.cpp:12654-12697 (catchpet), 12873-12886 (birthpet), 11115-11133 (makepet),
// 15960-15990 (getpetinfo) and src/map/atcommand.cpp:3281-3346 (@petfriendly, @pethungry) (commit 1c33058), GPL-3.0:
// the checks that are not about the script stack or the GM's message lines.
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class PetApiService : ApiServiceBase, IPetApi
{
    internal PetApiService(GameApiFacade api) : base(api) { }

    ApiResult IPetApi.StartCapture(CallContext ctx, int lureItemId, PetCatchMode mode)
    {
        if (Denied(ctx, "Pet.StartCapture")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Items.Get(lureItemId) is null) return ResultCode.NotFound; // Invalid lure item ID
        if (mode is < PetCatchMode.Normal or > PetCatchMode.UniversalAll) return ResultCode.InvalidArgument;
        return OnMapSync(p, () =>
        {
            PetPort.CatchStart(p, lureItemId, (PetCatchFlag)mode);
            return ApiResult.Success;
        });
    }

    ApiResult IPetApi.OpenEggList(CallContext ctx)
    {
        if (Denied(ctx, "Pet.OpenEggList")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => PetPort.BirthPet(p, _world.Data) ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult IPetApi.Make(CallContext ctx, int mobId)
    {
        if (Denied(ctx, "Pet.Make")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Pets.Get(mobId) is null) return ResultCode.NotFound; // failed to create a pet with mob id
        return OnMapSync(p, () => PetPort.MakePet(p, _world.Data, mobId) ? ApiResult.Success : ResultCode.NotFound);
    }

    ApiResult IPetApi.CreateEgg(CallContext ctx, int eggItemId)
    {
        if (Denied(ctx, "Pet.CreateEgg")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Pets.Search(eggItemId, PetItemType.Egg) is null) return ResultCode.NotFound;
        return OnMapSync(p, () => PetPort.CreateEgg(p, _world.Data, eggItemId) ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult<PetInfo> IPetApi.GetInfo(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Pet.GetInfo")) return ResultCode.NotPermitted;
        // A pet bonus script asks while its owner's status is being calculated, maybe before the owner is online.
        if (StatusCalcPort.Calculating(charId) is { } calc) return Info(calc);
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync(p, () => Info(p));
    }

    private static ApiResult<PetInfo> Info(Player p)
    {
        if (PetPort.PetOf(p) is not { } pd) return ResultCode.NotFound;
        var r = pd.Record;
        return ApiResult<PetInfo>.Success(new PetInfo(r.PetId, r.Class, r.Name, r.Intimate, r.Hungry, r.RenameFlag, r.Level,
            pd.Id, r.EggId, pd.Db.FoodItem, r.Equip, r.Autofeed, new MapPosition((pd.Map ?? p.Map ?? p.PendingMap)?.Name ?? "", pd.X, pd.Y)));
    }

    ApiResult IPetApi.Command(CallContext ctx, PetCommand command)
    {
        if (Denied(ctx, "Pet.Command")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (command is < PetCommand.Status or > PetCommand.Unequip) return ResultCode.InvalidArgument;
        return OnMapSync(p, () => p.Map is { } map && PetPort.Menu(map, p, (int)command, _world.Data)
            ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult IPetApi.SetIntimacy(CallContext ctx, int value)
    {
        if (Denied(ctx, "Pet.SetIntimacy")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (value is < 0 or > PetLevels.IntimateMax) return ResultCode.InvalidArgument;
        return OnMapSync(p, () =>
        {
            if (PetPort.PetOf(p) is not { } pd) return ResultCode.NotFound; // Sorry, but you have no pet.
            if (value != pd.Record.Intimate) // msg 183: already at that value; nothing changes
            {
                PetPort.SetIntimate(pd, value, _world.Data);
                PetPort.SendPetStatus(p, pd, _world.Data);
            }
            return ApiResult.Success;
        });
    }

    ApiResult IPetApi.SetHunger(CallContext ctx, int value)
    {
        if (Denied(ctx, "Pet.SetHunger")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (value is < 0 or > PetLevels.HungryStuffed) return ResultCode.InvalidArgument;
        return OnMapSync(p, () =>
        {
            if (PetPort.PetOf(p) is not { } pd || PetOwnerState.Of(p).PetId == 0) return ResultCode.NotFound;
            if (value != pd.Record.Hungry)
            {
                pd.Record.Hungry = value;
                PetPort.SendPetStatus(p, pd, _world.Data);
            }
            return ApiResult.Success;
        });
    }
}
