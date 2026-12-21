// The macro detector's client packets and /macrochecker, ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
//  - 25126-25139 clif_parse_captcha_register (/macro_register, PC_PERM_MACRO_REGISTER)
//  - 25157-25177 clif_parse_captcha_upload (the image chunks)
//  - 25189-25202 clif_parse_captcha_preview_request (PC_PERM_MACRO_REGISTER and PC_PERM_MACRO_DETECT)
//  - 25285-25305 clif_parse_macro_detector_download_ack, clif_parse_macro_detector_answer (the checked player)
//  - 25317-25330 clif_parse_macro_reporter_select (/macro_detector's area, PC_PERM_MACRO_DETECT)
//  - 25349-25377 clif_parse_macro_reporter_ack (/macro_detector on a player, PC_PERM_MACRO_DETECT)
//  - 25620-25638 clif_parse_macro_checker (/macrochecker <map>: "@macrochecker <map>" as typed when the group may use it)
// The rules are Core/Units/MacroDetector.cs; a missing permission is msg 246 like rAthena.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed partial class MapServer
{
    /// <summary>The C string of a fixed text field.</summary>
    private static string CText(byte[] raw)
    {
        var end = Array.IndexOf(raw, (byte)0);
        return Encoding.Latin1.GetString(raw, 0, end < 0 ? raw.Length : end);
    }

    private bool MacroPermitted(Player p, PcPermission permission)
    {
        // pc_has_permission (clif.cpp:25130-25354): the group's permissions with @addperm / @rmvperm on top (R6-6)
        if (p.HasPermission(world.Data.Groups, permission)) return true;
        EnterSequence.DisplayMessage(p, world.Data.Msg(246)); // Your GM level doesn't authorize you to perform this action.
        return false;
    }

    private void AddMacroRoutes(MapPacketRouter router) => router
        .OnMapActor(CzReqUploadMacroDetector.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzReqUploadMacroDetector.Decode(c.Bytes);
            return _ =>
            {
                if (!MacroPermitted(c.Player, PcPermission.MacroRegister)) return;
                MacroDetector.Register(c.Player, r.ImageSize, CText(r.Answer));
            };
        })
        .OnMapActor(CzUploadMacroDetectorCaptcha.PacketId, JobGuard.OnMap, c =>
        {
            var chunk = c.Bytes.Length > 8 ? c.Bytes[8..] : [];
            return _ =>
            {
                if (!MacroPermitted(c.Player, PcPermission.MacroRegister)) return;
                MacroDetector.Upload(world.Data, c.Player, chunk);
            };
        })
        .OnMapActor(CzReqPreviewMacroDetector.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzReqPreviewMacroDetector.Decode(c.Bytes);
            return _ =>
            {
                var g = world.Data.Groups;
                if (!(c.Player.HasPermission(g, PcPermission.MacroRegister) && c.Player.HasPermission(g, PcPermission.MacroDetect)))
                {
                    EnterSequence.DisplayMessage(c.Player, world.Data.Msg(246));
                    return;
                }
                MacroDetector.Preview(world.Data, c.Player, r.CaptchaId);
            };
        })
        .OnMapActor(CzCompleteApplyMacroDetectorCaptcha.PacketId, JobGuard.OnMap, c => map => MacroDetector.DownloadAck(map, c.Player))
        .OnMapActor(CzAckAnswerMacroDetector.PacketId, JobGuard.OnMap, c =>
        {
            var answer = CText(CzAckAnswerMacroDetector.Decode(c.Bytes).Answer);
            return map => MacroDetector.Answer(map, c.Player, answer);
        })
        .OnMapActor(CzReqPlayerAidInRange.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzReqPlayerAidInRange.Decode(c.Bytes);
            return map =>
            {
                if (!MacroPermitted(c.Player, PcPermission.MacroDetect)) return;
                MacroDetector.AreaSelect(map, c.Player, r.X, r.Y, r.Radius);
            };
        })
        .OnConnection(CzReqApplyMacroDetector.PacketId, RouteGate.OnMap, c => OnMacroReporterAck(c.Player, CzReqApplyMacroDetector.Decode(c.Bytes)))
        .OnConnection(CzGmChecker.PacketId, RouteGate.OnMap, c => OnGmChecker(c.Player, CzGmChecker.Decode(c.Bytes)));

    /// <summary>clif_parse_macro_reporter_ack: map_id2sd finds the player on any map; the check runs on that player's map.</summary>
    private Task OnMacroReporterAck(Player p, CzReqApplyMacroDetector r)
    {
        if (!MacroPermitted(p, PcPermission.MacroDetect)) return Task.CompletedTask;
        if (world.OnlineByAccount((int)r.Aid) is not { } tsd || (tsd.Map ?? tsd.PendingMap) is not { } map)
        {
            EnterSequence.DisplayMessage(p, world.Data.Msg(3)); // Character not found.
            return Task.CompletedTask;
        }
        map.Actor.Post(() =>
        {
            if ((tsd.Map ?? tsd.PendingMap) == map) MacroDetector.ReporterAck(map, p, tsd);
        });
        return Task.CompletedTask;
    }

    /// <summary>clif_parse_macro_checker: pc_can_use_command(sd, "macrochecker"), then the command as typed.</summary>
    private async Task OnGmChecker(Player p, CzGmChecker r)
    {
        if (!CanUseCommand(p, "macrochecker")) return;
        var mapname = CText(r.MapName);
        if (mapname.Length > 15) mapname = mapname[..15]; // safestrncpy into MAP_NAME_LENGTH_EXT
        await gm.TryHandleChatAsync(p, $"@macrochecker {mapname}"); // "%cmacrochecker %s"
    }
}
