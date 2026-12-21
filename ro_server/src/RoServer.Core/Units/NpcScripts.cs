// What a map asks the script host for when a player clicks a script NPC or walks
// into its OnTouch area. Core knows NPC units and their spans; running the script is
// the script host's job (PRD §6.2, F1: Core must not reference RoServer.Scripting).
// The host (RoServer.Host) connects this to the Scripting VM. Every call is made on
// the player's map actor.
namespace RoServer.Core.Units;

public interface INpcScripts
{
    /// <summary>sd->npc_id != 0: the player already runs an NPC script.</summary>
    bool IsBusy(int charId);

    /// <summary>npc_click for NPCTYPE_SCRIPT: run_script(nd->u.scr.script, 0, sd->id, nd->id).</summary>
    void Click(int npcId, int charId);

    /// <summary>npc_event: run the label ("OnTouch_", "OnTouch") of the NPC with the player attached.</summary>
    void Event(int npcId, int charId, string label);

    /// <summary>
    /// run_script(ev->nd->u.scr.script, ev->pos, unitId, nd->id) for a label run with a monster attached (OnTouchNPC,
    /// npc.cpp:2047-2052): st->rid is the unit's game id. Runs at once on the calling map actor. False when the NPC has
    /// no such label.
    /// </summary>
    bool UnitEvent(int npcId, int unitId, string label) => false;

    /// <summary>
    /// is_atcommand's script binding check (bindatcmd) for a chat line starting with '@': true when a binding took it
    /// (its event runs for the player). groupLevel is pc_get_group_level.
    /// </summary>
    bool AtCommand(int charId, int groupLevel, string message) => false;

    /// <summary>
    /// atcmd_binding[] in its order (bindatcmd appends, a rebind keeps the place, unbindatcmd compacts): the command
    /// without its symbol and the group levels for @ and # (@commands / @charcommands, atcommand.cpp:10075-10103).
    /// </summary>
    IReadOnlyList<(string Command, int Level, int Level2)> AtCommandBindings() => [];

    /// <summary>sd-&gt;npc_id: the NPC whose script the player runs, 0 for none (npc_dynamicnpc_removal_timer).</summary>
    int TalkingTo(int charId) => 0;

    /// <summary>
    /// npc_unload + npc_read_event_script for an NPC Core took away (a dynamic NPC whose time ran out or whose owner
    /// logged out): its labels and events stop.
    /// </summary>
    void Unloaded(int npcId) { }

    /// <summary>
    /// pc_close_npc's script part (pc.cpp:9735-9764): the character's running script ends (sd->st freed, npc_id = 0),
    /// a sleeping one too; a script running right now ends 500 ms later (pc_close_npc_timer). Called on the
    /// character's map actor.
    /// </summary>
    void Close(int charId) { }
}

/// <summary>Per-player NPC state of map_session_data: npc_shopid, areanpc, npc_ontouch_.</summary>
public sealed class NpcPlayerState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, NpcPlayerState> States = new();

    public static NpcPlayerState Of(Player p) => States.GetValue(p, _ => new NpcPlayerState());

    /// <summary>sd->npc_shopid: the shop whose buy/sell window is open.</summary>
    public int ShopId { get; set; }
    /// <summary>sd->state.barter_open / barter_extended_open: the barter window is open (pc_setpos clears both).</summary>
    public bool BarterOpen { get; set; }
    public bool BarterExtendedOpen { get; set; }
    /// <summary>sd->areanpc: OnTouch areas the player stands in.</summary>
    public HashSet<int> AreaNpc { get; } = [];
    /// <summary>sd->npc_ontouch_: NPCs whose OnTouch_ ran for this player.</summary>
    public List<int> OnTouchFirst { get; } = [];
}
