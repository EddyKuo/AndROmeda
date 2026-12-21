// The GM commands the client sends as packets of their own, ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
//  - 14775-14830 clif_parse_GMKick (CZ_DISCONNECT_CHARACTER: the right-click "force to quit" and /kill), 9546-9557
//    clif_GM_kickack
//  - 14925-14998 clif_parse_GM_Item_Monster (CZ_ITEM_CREATE: /item and /monster)
// A player target and the item and zeny cases are "@command" lines run as if typed (is_atcommand type 1), so groups.yml,
// MF_NOCOMMAND and the command's own answers apply; a monster or NPC target checks pc_can_use_command itself.
// /macrochecker (clif_parse_macro_checker) is in MapServer.MacroPackets.cs.
// The monster kick writes "/kick <name> (<class>)" to the GM command log (log_atcommand, Core/World/AtCommandLog.cs).
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed partial class MapServer
{
    private bool CanUseCommand(Player p, string command) => world.Data.Groups.CanUseCommand(p.GroupId, command, charCommand: false);

    /// <summary>clif_parse_GMKick: map_id2bl, then by the target's type.</summary>
    private async Task OnGmKick(Player p, CzDisconnectCharacter r)
    {
        var id = (int)r.Aid;
        // map_id2bl: a player, or a unit on a map
        Core.Units.Unit? target = world.OnlineByAccount(id) is { } pc ? pc : world.UnitAt(id)?.Unit;
        switch (target)
        {
            case null:
                p.Send(new ZcAckDisconnectCharacter { Result = 0 });
                return;
            case Player tsd:
                await gm.TryHandleChatAsync(p, $"@kick {tsd.Character.Name}"); // "%ckick %s", status_get_name
                return;
            case Mob md:
                // This one does not invoke any atcommand, so we need to check for permissions.
                if (!CanUseCommand(p, "killmonster"))
                {
                    p.Send(new ZcAckDisconnectCharacter { Result = 0 });
                    return;
                }
                // safesnprintf("/kick %s (%d)", status_get_name, status_get_class: the view class) + log_atcommand
                // (clif.cpp:14809-14811); "command" is char[100]
                var kick = $"/kick {md.Name} ({md.View.Look[Core.Data.MobView.LookBase]})";
                Core.World.AtCommandLog.Write(world, p, kick.Length > 99 ? kick[..99] : kick);
                // status_percent_damage(sd, target, 100, 0, true): all of its HP, with the GM as the source. Different on
                // purpose (R6-2): a GM on another map is not the source (no rewards), since mob_dead would change the GM
                // (mercenary kills, TK mission, hunting quests, achievements) from this map's actor; rathena's map_id2bl is
                // single-threaded and finds a monster on any map.
                if (world.UnitAt(id) is { Map: var map }) map.Actor.Post(() =>
                {
                    if (md.Map == map && !md.IsDead && md.Hp > 0) Combat.StatusDamage(map, p.Map == map ? p : null, md, md.Hp, 0);
                });
                return;
            case Npc nd:
                if (CanUseCommand(p, "unloadnpc"))
                    api.Unit.UnloadNpc(new CallContext(Caller.System), nd.ExName); // npc_unload_duplicates, npc_unload, npc_read_event_script
                return;
            default:
                p.Send(new ZcAckDisconnectCharacter { Result = 0 });
                return;
        }
    }

    /// <summary>clif_parse_GM_Item_Monster: "money", then an item by name, then a monster when the group has @monster.</summary>
    private async Task OnGmItemMonster(Player p, CzItemCreate r)
    {
        var raw = r.Name;
        var end = Array.IndexOf(raw, (byte)0);
        var str = Encoding.Latin1.GetString(raw, 0, end < 0 ? raw.Length : end);
        if (str.Length == 0) return;
        if (str.Equals("SPPOINT", StringComparison.OrdinalIgnoreCase) || str.Equals("JOBLEVEL", StringComparison.OrdinalIgnoreCase)) return; // TODO /sp sends these values
        str = str.Trim(' ', '\t', '\n', '\v', '\f', '\r'); // trim (ISSPACE)

        if (str.Equals("money", StringComparison.OrdinalIgnoreCase))
        {
            await gm.TryHandleChatAsync(p, $"@zeny {int.MaxValue}");
            return;
        }
        if (world.Data.Items.SearchName(str) is { } item) // item_db.searchname: AegisName, then name
        {
            var line = !InventoryOps.IsStackable(item) ? $"@item2 {item.Id} 1 0 0 0 0 0 0 0"
                : item.UniqueId ? $"@item {item.Id} 1" : $"@item {item.Id} 20";
            await gm.TryHandleChatAsync(p, line);
            return;
        }
        if (!CanUseCommand(p, "monster")) return;
        // If AegisName matches exactly, summon that monster (official behavior); else an id or mobdb_searchname (rAthena's)
        var mobs = world.Data.Mobs;
        var mob = mobs.Get(str);
        if (mob is null)
        {
            var mobId = int.TryParse(str, out var n) ? n : 0; // util::strtoint32def: the whole string or nothing
            mob = mobId != 0 && mobs.Get(mobId) is { IsClone: false } byId ? byId
                : api.Monster.SearchName(new CallContext(Caller.System), str) is { Ok: true, Value: > 0 } found ? mobs.Get(found.Value) : null;
        }
        if (mob is not null) await gm.TryHandleChatAsync(p, $"@monster {mob.AegisName}"); // "%cmonster %s", mob->sprite
    }
}
