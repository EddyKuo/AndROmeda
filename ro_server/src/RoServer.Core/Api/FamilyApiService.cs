// The Family service of the Game API (IFamilyApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.M5.cs:
// Game API of the smaller M5 systems (GameApi/M5Systems.cs): achievements, cash points and the cash shop,
// the bank, clans, marriage and adoption. The work is in Core/Achievements, Core/Economy and Core/Social;
// this file checks permissions, finds the players and runs each change on the player's map queue.
using RoServer.Core.Achievements;
using RoServer.Core.Economy;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class FamilyApiService : ApiServiceBase, IFamilyApi
{
    internal FamilyApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Family

    ApiResult<FamilyInfo> IFamilyApi.Get(CallContext ctx)
    {
        if (Denied(ctx, "Family.Get")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var c = p.Character;
        var partner = c.PartnerId ?? 0;
        return ApiResult<FamilyInfo>.Success(new FamilyInfo(partner, c.Father ?? 0, c.Mother ?? 0, c.Child ?? 0,
            partner > 0 && _world.OnlineByChar(partner) is not null));
    }

    ApiResult IFamilyApi.Marry(CallContext ctx, string partnerName)
    {
        if (Denied(ctx, "Family.Marry")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.OnlineByName(partnerName) is not { } dst) return ResultCode.NotFound;
        var data = _world.Data;
        // pc_marriage: both checks first, then both sides (each on its own map queue)
        if (dst == p || !OnMapSync(p, () => Social.Family.CanMarry(p, data)) || !OnMapSync(dst, () => Social.Family.CanMarry(dst, data)))
            return ResultCode.Unavailable;
        OnMapSync(p, () => { Social.Family.Marry(p, dst.CharId, Ach); return true; });
        OnMapSync(dst, () => { Social.Family.Marry(dst, p.CharId, Ach); return true; });
        return ApiResult.Success;
    }

    async ValueTask<ApiResult> IFamilyApi.Divorce(CallContext ctx)
    {
        if (Denied(ctx, "Family.Divorce")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var partnerId = p.Character.PartnerId ?? 0;
        if (partnerId <= 0) return ResultCode.Unavailable;
        var data = _world.Data;
        if (_world.OnlineByChar(partnerId) is not { } partner)
        {
            // the char server divorces both rows (chrif_divorce); the online side is cleared when it is told
            if (_world.FamilyStore is { } store) await store.DivorceAsync(p.CharId, partnerId);
            OnMapSync(p, () => { Social.Family.Divorce(p, data, ""); return true; });
            return ApiResult.Success;
        }
        var pName = p.Character.Name;
        var partnerName = partner.Character.Name;
        OnMapSync(p, () => { Social.Family.Divorce(p, data, partnerName); return true; });
        OnMapSync(partner, () => { Social.Family.Divorce(partner, data, pName); return true; });
        return ApiResult.Success;
    }

    ApiResult IFamilyApi.WeddingEffect(CallContext ctx, int unitId)
    {
        if (Denied(ctx, "Family.WeddingEffect")) return ResultCode.NotPermitted;
        Unit? unit;
        if (unitId == 0)
        {
            if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
            unit = p;
        }
        else unit = _world.OnlineByAccount(unitId) ?? (Unit?)_world.Npcs.Get(unitId);
        if (unit?.Map is not { } map) return ResultCode.NotFound;
        return RunOn(map, () => { Social.Family.WeddingEffect(map, unit); return ApiResult.Success; });
    }

    ApiResult<int> IFamilyApi.Adopt(CallContext ctx, int parentCharId, int babyCharId)
    {
        if (Denied(ctx, "Family.Adopt")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(parentCharId) is not { } parent || _world.OnlineByChar(babyCharId) is not { } baby) return ResultCode.NotFound;
        var partner = parent.Character.PartnerId is > 0 and var pid ? _world.OnlineByChar(pid) : null;
        var response = Social.Family.TryAdopt(parent, partner, baby);
        if (response == AdoptResponse.Allowed) Social.Family.Request(baby, parent, partner!.AccountId);
        return ApiResult<int>.Success((int)response);
    }

    /// <summary>
    /// clif_parse_Adopt_reply (CZ_JOIN_BABY) for the baby: when accepted and the invite matches, pc_adoption changes the
    /// baby and both parents (each on its own map queue). Called by RoServer.Host.
    /// </summary>
    public bool AdoptReply(Player baby, int fatherAid, int motherAid, bool accepted)
    {
        var st = FamilyState.Of(baby);
        var invite = st.AdoptInvite;
        st.AdoptInvite = 0;
        if (!accepted) return false;
        if (_world.OnlineByAccount(fatherAid) is not { } father || _world.OnlineByAccount(motherAid) is not { } mother) return false;
        if (invite != father.AccountId) return false;
        if (Social.Family.TryAdopt(father, mother, baby) != AdoptResponse.Allowed) return false;
        var data = _world.Data;
        if (!OnMapSync(baby, () => Social.Family.BecomeBaby(baby, data, father.CharId, mother.CharId, Ach))) return false;
        OnMapSync(father, () => { Social.Family.BecomeParent(father, data, baby.CharId, Ach); return true; });
        OnMapSync(mother, () => { Social.Family.BecomeParent(mother, data, baby.CharId, Ach); return true; });
        return true;
    }
}
