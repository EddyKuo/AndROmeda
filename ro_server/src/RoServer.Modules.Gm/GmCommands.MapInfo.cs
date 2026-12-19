// @mapinfo: rathena src/map/atcommand.cpp:4674-4964 ACMD_FUNC(mapinfo) (commit 1c33058), GPL-3.0, with
// conf/msg_conf/map_msg.conf 1, 480-499, 1038-1050, 1052-1055 and 1065-1070. The flags are read with World.GetMapFlag
// (mf_* numbers from MapFlagNames), the rest comes from World.MapReportAsync. Local batch 31 (the guildlock and
// partylock lines of atcommand.cpp:4900-4903 came with it).
//
// Differences: the "session #" of the player list is the account id (0 for an autotrading character, like rathena's
// fd 0), as ro_server has no socket numbers; ro_server keeps no skill_duration list, so a map with that flag only gets
// the "Skill Duration Adjustments:" line.
using RoServer.Core.Data;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>mf_* value of a flag name (MapFlagNames).</summary>
    private static int Mf(string name) => Array.IndexOf(MapFlagNames, name);

    /// <summary>
    /// ACMD_FUNC(mapinfo): sscanf("%11d %11[^\n]") gives the list (0-3, msg 1038) and the map (the caller's when none;
    /// msg 1 when unknown), then the info, the flag lines and the asked list. Always returns 0 after the map was found.
    /// </summary>
    private async Task<Result> MapInfoAsync(CallContext ctx, string message)
    {
        Scan.Sscanf(message, "%11d %11[^\n]", out var v);
        var list = Scan.Int(v, 0);
        var mapName = v.Count > 1 ? v[1] : "";
        if (list < 0 || list > 3) return new(false, M(1038)); // Please enter at least one valid list number (usage: @mapinfo <0-3> <map>).
        if (mapName.Length == 0)
        {
            var me = api.Player.Get(ctx, ctx.Subject);
            if (!me.Ok) return new(false, M(3));
            mapName = me.Value!.Position.Map; // mapindex_id2name(sd->mapindex)
        }
        var r = await api.World.MapReportAsync(ctx, mapName);
        if (r.Code == ResultCode.NotFound) return new(false, M(1)); // Map not found.
        if (!r.Ok) return Failed(new(r.Code));
        var info = r.Value!;
        int Flag(string name) => api.World.GetMapFlag(ctx, mapName, Mf(name)) is { Ok: true } f ? f.Value : 0;
        bool On(string name) => Flag(name) != 0;

        var lines = new List<string>
        {
            M(1039), // ------ Map Info ------
            F(1040, mapName, info.Users, info.NpcCount, info.Chats, info.Vendings), // Map: %s | Players: %d | NPCs: %d | Chats: %d | Vendings: %d
            M(1041), // ------ Map Flags ------
        };
        if (On("town")) lines.Add(M(1042)); // Town Map
        if (Flag("restricted") is var restricted and not 0)
        {
            // mapdata->zone |= (1 << (flag_val + 1)) << 3 (map.cpp:4887); ro_server stores the zone number
            var zone = restricted is > 0 and < 27 ? (1 << (restricted + 1)) << 3 : 0;
            lines.Add($" Restricted (zone {zone})");
        }
        var atMapflag = api.World.BattleFlag(ctx, "at_mapflag") is { Ok: true } at ? at.Value : 0; // battle_config.autotrade_mapflag
        lines.Add(atMapflag == Flag("autotrade") ? M(1043) : M(1044)); // Autotrade Enabled / Disabled
        if (Flag("battleground") is var bg and not 0) lines.Add(F(1045, bg)); // Battlegrounds ON (type %d)

        // Skill damage adjustment info [Cydh]
        if (On("skill_damage"))
        {
            lines.Add(M(1052)); // Skill Damage Adjustments:
            int Rate(int type) => api.World.GetSkillDamageMapFlag(ctx, mapName, type) is { Ok: true } d ? d.Value : 0;
            lines.Add(F(1053, Rate(0), Rate(1), Rate(2), Rate(3), Rate(SkillDamageEntry.Types + 1))); // > [Map] %d%%, %d%%, %d%%, %d%% | Caster:%d
            if (info.SkillDamage.Count > 0)
            {
                lines.Add(M(1054)); // > [Map Skill] Name : Player, Monster, Boss Monster, Other | Caster
                foreach (var s in info.SkillDamage)
                    lines.Add($"     {s.SkillName} : {s.Pc}%, {s.Mob}%, {s.Boss}%, {s.Other}% | {s.Caster}");
            }
        }
        if (On("skill_duration")) lines.Add(M(1055)); // Skill Duration Adjustments: (no per-skill list in ro_server)

        string Row(int head, params (string Flag, string Text)[] parts) =>
            M(head) + string.Concat(parts.Where(p => On(p.Flag)).Select(p => p.Text));

        lines.Add(Row(1046, // PvP Flags:
            ("pvp", " Pvp ON |"), ("pvp_noguild", " NoGuild |"), ("pvp_noparty", " NoParty |"),
            ("pvp_nightmaredrop", " NightmareDrop |"), ("pvp_nocalcrank", " NoCalcRank |")));
        lines.Add(Row(1047, // GvG Flags:
            ("gvg", " GvG ON |"), ("gvg_dungeon", " GvG Dungeon |"), ("gvg_castle", " GvG Castle |"), ("gvg_te", " GvG TE |"),
            ("gvg_te_castle", " GvG TE Castle |"), ("gvg_noparty", " NoParty |")));
        lines.Add(Row(1048, // Teleport Flags:
            ("noteleport", " NoTeleport |"), ("monster_noteleport", " Monster NoTeleport |"), ("nowarp", " NoWarp |"),
            ("nowarpto", " NoWarpTo |"), ("noreturn", " NoReturn |"), ("nogo", " NoGo |"), ("nomemo", "  NoMemo |"),
            ("privateairship_source", " PrivateAirship_Source |"), ("privateairship_destination", " PrivateAirship_Destination |")));
        lines.Add(F(1065, On("noexppenalty") ? M(1066) : M(1067), On("nozenypenalty") ? M(1066) : M(1067))); // No Exp Penalty: %s | No Zeny Penalty: %s

        if (On("nosave"))
        {
            if (info.NoSaveMap is null) lines.Add(M(1068)); // No Save (Return to last Save Point)
            else if (info.NoSaveX == -1 || info.NoSaveY == -1) lines.Add(F(1069, info.NoSaveMap)); // No Save, Save Point: %s,Random
            else lines.Add(F(1070, info.NoSaveMap, info.NoSaveX, info.NoSaveY)); // No Save, Save Point: %s,%d,%d
        }

        lines.Add(Row(1049, // Weather Flags:
            ("snow", " Snow |"), ("fog", " Fog |"), ("sakura", " Sakura |"), ("clouds", " Clouds |"), ("clouds2", "  Clouds2 |"),
            ("fireworks", " Fireworks |"), ("leaves", "  Leaves |"), ("nightenabled", "  Displays Night |")));
        lines.Add(Row(1050, // Other Flags:
            ("nobranch", " NoBranch |"), ("notrade", " NoTrade |"), ("novending", " NoVending |"), ("nobuyingstore", " NoBuyingstore |"),
            ("nodrop", " NoDrop |"), ("noskill", " NoSkill |"), ("noicewall", " NoIcewall |"), ("allowks", " AllowKS |"),
            ("reset", " Reset |"), ("hidemobhpbar", " HideMobHPBar |"), ("nocommand", " NoCommand |"), ("nobaseexp", " NoBaseEXP |"),
            ("nojobexp", " NoJobEXP |"), ("nomobloot", " NoMobLoot |"), ("nomvploot", " NoMVPLoot |"),
            ("norenewalexppenalty", " NoRenewalExpPenalty |"), ("norenewaldroppenalty", " NoRenewalDropPenalty |"),
            ("partylock", " PartyLock |"), ("guildlock", " GuildLock |"), ("loadevent", " Loadevent |"),
            ("nodynamicnpc", " NoDynamicNPC |"), ("nomapchannelautojoin", " NoMapChannelAutoJoin |"), ("nousecart", " NoUsecart |"),
            ("noitemconsumption", " NoItemConsumption |"), ("nosunmoonstarmiracle", " NoSunMoonStarMiracle |"),
            ("forcemineffect", " ForceMinEffect |"), ("nolockon", " NoLockOn |"), ("notomb", " NoTomb |"), ("nocostume", " NoCostume |"),
            ("nobank", " NoBank |"), ("nocashshop", " NoCashShop |"), ("norodex", " NoRODex |"), ("nopetcapture", " NoPetCapture |")));

        switch (list)
        {
            case 1:
                lines.Add(M(480)); // ----- Players in Map -----
                foreach (var pl in info.Players)
                    lines.Add(F(481, pl.Name, pl.Session, pl.X, pl.Y)); // Player '%s' (session #%d) | Location: %d,%d
                break;
            case 2:
                lines.Add(M(482)); // ----- NPCs in Map -----
                var i = 0;
                foreach (var nd in info.Npcs)
                {
                    // DIR_NORTH 0 .. DIR_NORTHEAST 7 are msg 491-498, anything else 499 (Unknown)
                    var direction = nd.Dir is >= 0 and <= 7 ? M(491 + nd.Dir) : M(499);
                    lines.Add(nd.Name == nd.ExName
                        ? F(490, ++i, nd.Name, direction, nd.Class, nd.X, nd.Y) // NPC %d: %s | Direction: %s | Sprite: %d | Location: %d %d
                        : F(489, ++i, nd.Name, nd.ExName, direction, nd.Class, nd.X, nd.Y)); // NPC %d: %s::%s | ...
                }
                break;
            case 3:
                lines.Add(M(483)); // ----- Chats in Map -----
                foreach (var cd in info.ChatRooms)
                {
                    lines.Add(F(484, cd.Title, cd.Owner, cd.X, cd.Y)); // Chat: %s | Player: %s | Location: %d %d
                    lines.Add(F(485, cd.Users, cd.Limit, cd.Password, cd.Public ? M(486) : M(487))); //    Users: %d/%d | Password: %s | Public: %s
                }
                break;
        }
        return new(true, string.Join('\n', lines));
    }
}
