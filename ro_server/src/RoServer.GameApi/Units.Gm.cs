// Unit group, GM command half (gm48): what @refineui, @stylist, @autoloot, @alootid, @aloottype, @disguise and
// @undisguise do in rathena's atcommand.cpp, as Game API operations so the chat and MCP GM parser
// (Modules.Gm/GmCommands.cs) keeps talking only to the API. RoServer.Core implements them (Core/Api/UnitApiService.Gm.cs).
namespace RoServer.GameApi;

/// <summary>What @refineui / @stylist did (atcommand.cpp:11228-11271); each value maps to the msg_txt it prints.</summary>
public enum UiWindowOpen
{
    /// <summary>The window was opened (no message).</summary>
    Opened,
    /// <summary>feature.refineui / feature.stylist is off: msg 774.</summary>
    Disabled,
    /// <summary>sd->state.refineui_open / stylist_open: msg 775 / 799.</summary>
    AlreadyOpen,
}

/// <summary>
/// A player's autoloot settings (sd->state.autoloot, autolootid, autoloottype): Rate is the highest drop rate looted in
/// 1/100 % (0 = off, 10000 = everything), Items the @alootid list in list order, Types the @aloottype bits (1 &lt;&lt; item type).
/// </summary>
public sealed record AutolootSettings(int Rate, IReadOnlyList<int> Items, int Types);

/// <summary>What a change to the @alootid or @aloottype list did (atcommand.cpp:7055-7114, 7178-7199).</summary>
public enum AutolootChange
{
    Done,
    /// <summary>Already on the list: msg 1190 / 1481.</summary>
    Already,
    /// <summary>Not on the list: msg 1193 / 1484.</summary>
    NotListed,
    /// <summary>The list is full (AUTOLOOTITEM_SIZE items, or every type): msg 1191 / 1482.</summary>
    Full,
}

/// <summary>What @disguise did (atcommand.cpp:5729-5772); each value maps to the msg_txt it prints.</summary>
public enum DisguiseResult
{
    /// <summary>pc_disguise ran: msg 122.</summary>
    Done,
    /// <summary>pc_isriding: msg 1144.</summary>
    Mounted,
    /// <summary>SC_MONSTER_TRANSFORM or SC_ACTIVE_MONSTER_TRANSFORM: msg 730.</summary>
    Transformed,
}

public partial interface IUnitApi
{
    /// <summary>@refineui (atcommand.cpp:11228-11248): clif_refineui_open unless feature.refineui is off or the window is open. (0.49)</summary>
    ApiResult<UiWindowOpen> OpenRefineUiCommand(CallContext ctx);

    /// <summary>@stylist (atcommand.cpp:11251-11271): clif_ui_open(OUT_UI_STYLIST) unless feature.stylist is off or the window is open. (0.49)</summary>
    ApiResult<UiWindowOpen> OpenStylistCommand(CallContext ctx);

    /// <summary>The subject's autoloot settings (@autoloot without a value, @alootid and @aloottype lists). (0.49)</summary>
    ApiResult<AutolootSettings> GetAutoloot(CallContext ctx);

    /// <summary>@autoloot / script autoloot: sd->state.autoloot = rate. InvalidArgument outside 0..10000. (0.49)</summary>
    ApiResult SetAutolootRate(CallContext ctx, int rate);

    /// <summary>@alootid +item / -item (pc_isautolooting's list). NotFound for an unknown item. (0.49)</summary>
    ApiResult<AutolootChange> ChangeAutolootItem(CallContext ctx, int itemId, bool add);

    /// <summary>@aloottype +type / -type: one item_types value (0..18). InvalidArgument outside it. (0.49)</summary>
    ApiResult<AutolootChange> ChangeAutolootType(CallContext ctx, int type, bool add);

    /// <summary>@alootid reset (items true) or @aloottype reset (items false). (0.49)</summary>
    ApiResult ResetAutoloot(CallContext ctx, bool items);

    /// <summary>
    /// The class @disguise takes for its argument (atcommand.cpp:5740-5750): a positive number that is a monster or NPC
    /// class, else a monster name (mobdb_searchname), else an NPC's unique name (npc_name2id, its class). NotFound: msg 123. (0.49)
    /// </summary>
    ApiResult<int> FindDisguise(CallContext ctx, string monsterOrNpc);

    /// <summary>
    /// @disguise (atcommand.cpp:5752-5770): pc_disguise(sd, classId) unless the subject rides or is in a monster transform.
    /// InvalidArgument for a class that is not a monster or NPC. (0.49)
    /// </summary>
    ApiResult<DisguiseResult> Disguise(CallContext ctx, int classId);

    /// <summary>@undisguise (atcommand.cpp:5859-5873): pc_disguise(sd, 0); Value false when the subject was not disguised (msg 125). (0.49)</summary>
    ApiResult<bool> Undisguise(CallContext ctx);

    /// <summary>
    /// pc_disguise(sd, classId) without @disguise's checks: script disguise (script.cpp:15117-15132), @disguiseall,
    /// @disguiseguild and their undisguise forms (atcommand.cpp:5778-5925). classId 0 undisguises. InvalidArgument for a
    /// class that is not a monster or NPC (mobdb_checkid / npcdb_checkid). <paramref name="skipMounted"/>: leave a rider
    /// alone (@disguiseguild's !pc_isriding). Value false when nothing was done: skipped, or 0 for a subject without a
    /// disguise. (0.51)
    /// </summary>
    ApiResult<bool> SetDisguise(CallContext ctx, int classId, bool skipMounted = false);
}
