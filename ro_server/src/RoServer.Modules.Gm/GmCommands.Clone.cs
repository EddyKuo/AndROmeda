// @clone / @slaveclone / @evilclone <char name or id> (Game API Monster.Clone, Core/Units/MobClones.cs). Arguments and
// messages as rathena src/map/atcommand.cpp:9455-9511 ACMD_FUNC(clone) and conf/msg_conf/map_msg.conf 126-133, 1323
// (commit 1c33058), GPL-3.0.
// atcommand_slave_clone_limit counts with Game API Monster.CountSlaves (mob_countslave).
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private const int CellChkNoPass = 6; // map.hpp cell_chk CELL_CHKNOPASS

    /// <summary>ACMD_FUNC(clone): flag 0 evil clone, 1 clone (friendly), 2 slave clone (friendly, follows the GM).</summary>
    private Result CloneCommand(CallContext ctx, string command, string message)
    {
        var name = message.Trim();
        if (name.Length == 0) return new(false, M(1323)); // You must enter a player name or ID.
        var target = api.Player.GetByName(ctx, name.Length > 23 ? name[..23] : name);
        if (!target.Ok && int.TryParse(name, out var cid)) target = api.Player.Get(ctx, cid); // map_charid2sd(atoi(name))
        if (!target.Ok) return new(false, M(3)); // Character not found.
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3));
        if (target.Value!.GroupLevel > me.GroupLevel) return new(false, M(126)); // pc_get_group_level (atcommand.cpp:9473; GroupLevel since 0.39). Cannot clone a player of higher GM level than yourself.
        var flag = command switch { "clone" => 1, "slaveclone" => 2, _ => 0 };
        var master = 0;
        if (flag == 2)
        {
            if (me.Hp <= 0) return new(false, M(129 + flag * 2)); // pc_isdead
            master = me.CharId;
            var limit = api.World.BattleFlag(ctx, "atcommand_slave_clone_limit") is { Ok: true } l ? l.Value : 25;
            if (limit != 0 && api.Monster.CountSlaves(ctx, me.CharId) is { Ok: true } n && n.Value >= limit)
                return new(false, M(127)); // You've reached your slave clones limit.
        }
        int x = 0, y = 0, i = 0;
        do
        {
            x = me.Position.X + Random.Shared.Next(-5, 6);
            y = me.Position.Y + Random.Shared.Next(-5, 6);
        } while (api.Unit.GetCell(ctx, me.Position.Map, x, y, CellChkNoPass) is { Ok: true, Value: not 0 } && i++ < 10);
        if (i >= 10)
        {
            x = me.Position.X;
            y = me.Position.Y;
        }
        var r = api.Monster.Clone(ctx, new MonsterClone(me.Position.Map, x, y, target.Value.CharId, "", master, 0, flag != 0 ? 1 : 0));
        return r.Ok
            ? new(true, M(128 + flag * 2)) // Evil Clone spawned. / Clone spawned. / Slave clone spawned.
            : new(false, M(129 + flag * 2)); // Unable to spawn evil clone. / ... clone. / ... slave clone.
    }
}
