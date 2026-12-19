// The Dialog service of the Game API (IDialogApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.cs:
// Core's implementation of the Game API (PRD §5). Every operation checks the
// caller's permission (P8) and runs on the subject's map queue (P3); values
// handed back are immutable copies (P1).
//
// From GameApiImpl.Npc.cs:
// Game API: the Npc group and the dialog steps NPC scripts need beyond the M0 set.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:16193-16230 BUILDIN_FUNC(npctalk) (targets and message length),
//    13818-13836 BUILDIN_FUNC(emotion) (the range check)
//  - src/map/clif.cpp:9779-9802 clif_messagecolor_target (ZC_NPC_CHAT, RGB to BGR),
//    9411-9419 clif_emotion (AREA)
// ro_server loads maps when first used (GameWorld.Map); an NPC of a map not loaded yet has no Map. rathena loads every
// map, so map_id2bl finds such an NPC and clif_send AREA/ALL_SAME_MAP reaches nobody: the command succeeds and sends
// nothing (found by the G6 load run: timers of NPCs on unloaded maps logged "Unknown game ID" / npctalk failures).
// The area sends run on the NPC's map actor through Apply (GameApiImpl.Script.cs): a script on another map's actor
// posts them instead of waiting (map actors never wait on each other, review I1).
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Api;

internal sealed partial class DialogApiService : ApiServiceBase, IDialogApi
{
    internal DialogApiService(GameApiFacade api) : base(api) { }

    // ---- Dialog ----

    ApiResult<long> IDialogApi.Open(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "Dialog.Open")) return ResultCode.NotPermitted;
        if (Subject(ctx) is null) return ResultCode.NoSubject;
        return Dialogs.Open(ctx.Subject, npcId);
    }

    ApiResult IDialogApi.Say(CallContext ctx, TextBytes line) => Denied(ctx, "Dialog.Say") ? ResultCode.NotPermitted : Dialogs.Say(ctx, line.Bytes);

    ValueTask<ApiResult> IDialogApi.Next(CallContext ctx) => Denied(ctx, "Dialog.Next") ? ValueTask.FromResult<ApiResult>(ResultCode.NotPermitted) : Dialogs.Next(ctx);

    ValueTask<ApiResult<int>> IDialogApi.Choose(CallContext ctx, TextBytes menu) => Denied(ctx, "Dialog.Choose") ? ValueTask.FromResult<ApiResult<int>>(ResultCode.NotPermitted) : Dialogs.Choose(ctx, menu.Bytes);

    ValueTask<ApiResult<int>> IDialogApi.InputNumber(CallContext ctx) => Denied(ctx, "Dialog.InputNumber") ? ValueTask.FromResult<ApiResult<int>>(ResultCode.NotPermitted) : Dialogs.InputNumber(ctx);

    ValueTask<ApiResult<TextBytes>> IDialogApi.InputText(CallContext ctx) => Denied(ctx, "Dialog.InputText") ? ValueTask.FromResult<ApiResult<TextBytes>>(ResultCode.NotPermitted) : Dialogs.InputText(ctx);

    ValueTask<ApiResult> IDialogApi.Close(CallContext ctx) => Denied(ctx, "Dialog.Close") ? ValueTask.FromResult<ApiResult>(ResultCode.NotPermitted) : Dialogs.Close(ctx);

    ApiResult IDialogApi.End(CallContext ctx) => Denied(ctx, "Dialog.End") ? ResultCode.NotPermitted : Dialogs.End(ctx);

    ApiResult IDialogApi.Cutin(CallContext ctx, TextBytes image, int position) => Denied(ctx, "Dialog.Cutin") ? ResultCode.NotPermitted : Dialogs.Cutin(ctx, image.Bytes, position);

    ValueTask<ApiResult> IDialogApi.CloseButton(CallContext ctx) =>
        Denied(ctx, "Dialog.CloseButton") ? ValueTask.FromResult<ApiResult>(ResultCode.NotPermitted) : Dialogs.CloseButton(ctx);

    ApiResult IDialogApi.Release(CallContext ctx) => Denied(ctx, "Dialog.Release") ? ResultCode.NotPermitted : Dialogs.Release(ctx);
}
