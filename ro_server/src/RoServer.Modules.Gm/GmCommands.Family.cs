// @marry, @divorce and @adopt (Core/Social/Family.cs through the Game API Family group). Arguments and messages as
// rathena src/map/atcommand.cpp:6696-6713 getring, 6719-6771 ACMD_FUNC(marry), 6777-6790 ACMD_FUNC(divorce), 11034-11068
// ACMD_FUNC(adopt), and conf/msg_conf/map_msg.conf 435, 744-748, 1172-1176 (commit 1c33058), GPL-3.0.
// Left out: the red MSI_CANT_GET_ITEM_BECAUSE_COUNT / _WEIGHT messages of @marry (clif_msg_color); a full
// inventory or weight answers "@marry failed." only. @marry on oneself is refused (Family.Marry), rathena allows it.
using RoServer.GameApi;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private const int WeddingRingM = 2634, WeddingRingF = 2635, SpSex = 21;

    /// <summary>ACMD_FUNC(marry): pc_marriage with the named online character, the wedding effect, then both rings (getring).</summary>
    private Result Marry(CallContext ctx, string message)
    {
        var name = message.Split('\n')[0];
        if (name.Length == 0) return new(false, M(1172)); // Usage: @marry <char name>
        if (name.Length > 23) name = name[..23];
        if (api.Player.GetByName(ctx, name) is not { Ok: true, Value: { } partner }) return new(false, M(3)); // Character not found.
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3));
        // pc_inventoryblank on both sides; the weight test reads "w = itemdb_weight(...) && w + weight > max_weight" with
        // w still 0, so in effect it only refuses a character already over its maximum weight
        foreach (var who in new[] { me, partner })
        {
            var c = ctx with { Subject = who.CharId };
            if (api.Inventory.CheckWeight(c, [new ItemAmount(Ring(c, who.CharId), 1)]) is not { Ok: true, Value: { } w }
                || w.FreeSlots == 0 || w.Weight > w.MaxWeight) return new(false, "");
        }
        if (!api.Family.Marry(ctx, partner.Name).Ok)
            return new(false, M(1174)); // The two cannot wed because one is either a baby or already married.
        api.Family.WeddingEffect(ctx, partner.AccountId); // clif_wedding_effect(*pl_sd)
        if (partner.Position.Map != me.Position.Map) api.Family.WeddingEffect(ctx, me.AccountId);
        GetRing(ctx with { Subject = me.CharId }, me.CharId, partner.CharId);
        GetRing(ctx with { Subject = partner.CharId }, partner.CharId, me.CharId);
        return new(true, M(1173)); // They are married... wish them well.
    }

    private int Ring(CallContext ctx, int charId) =>
        api.Player.ReadParam(ctx, charId, SpSex) is { Ok: true, Value: 1 } ? WeddingRingM : WeddingRingF; // sex 1 = male

    /// <summary>getring: the wedding ring of the character's sex, forged with the partner's char id in card 2 and 3.</summary>
    private void GetRing(CallContext ctx, int charId, int partnerId) =>
        api.Unit.GiveItem(ctx, new ItemGrant(Ring(ctx, charId), 1,
            new ItemDetails(1, 0, 0, Card0Forge, 0, partnerId & 0xFFFF, (partnerId >> 16) & 0xFFFF)));

    /// <summary>ACMD_FUNC(divorce): pc_divorce of the caller.</summary>
    private async Task<Result> DivorceCommand(CallContext ctx)
    {
        var name = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } me } ? me.Name : "";
        var r = await api.Family.Divorce(ctx);
        if (r.Code == ResultCode.NoSubject) return new(false, M(3));
        return r.Ok
            ? new(true, F(1176, name)) // '%s' and his/her partner are now divorced.
            : new(false, F(1175, name)); // '%s' is not married.
    }

    /// <summary>ACMD_FUNC(adopt): pc_try_adopt with the caller, the caller's partner and the named baby; asks the baby when allowed.</summary>
    private Result AdoptCommand(CallContext ctx, string message, string typed)
    {
        var name = message.Split('\n')[0];
        if (name.Length == 0) return new(false, F(435, typed)); // Please enter a player name (usage: %s <char name>).
        if (name.Length > 23) name = name[..23];
        if (api.Player.GetByName(ctx, name) is not { Ok: true, Value: { } baby }) return new(false, M(3)); // Character not found.
        var r = api.Family.Adopt(ctx, ctx.Subject, baby.CharId);
        if (!r.Ok) return new(false, r.Code == ResultCode.NotFound ? M(3) : "");
        var response = r.Value;
        if (response == 0) return new(true, ""); // ADOPT_ALLOWED: the baby got ZC_REQ_BABY
        // "No displaymessage for client-type responses" (ADOPT_MORE_CHILDREN and later)
        return new(false, response < 6 ? M(744 + response - 1) : "");
    }
}
