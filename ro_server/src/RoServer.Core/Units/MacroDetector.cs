// The macro detector: a GM (/macro_detector, @macrochecker) or a script (macro_detector) shows a player a captcha image
// from db/captcha_db.yml (Data/CaptchaDb.cs); the player has macro_detection_retry tries, each of macro_detection_timeout
// ms, and is held still meanwhile (PCBLOCK_ALL | PCBLOCK_IMMUNE). A right answer runs the image's bonus script; running
// out of tries (or logging out) bans the account (macro_detection_punishment 0) or jails the character (1, Status/Jail.cs)
// for macro_detection_punishment_time minutes (0: for good). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.cpp:15703-15974 (pc_macro_punishment, pc_macro_captcha_register, pc_macro_captcha_register_upload,
//     pc_macro_detector_timeout, pc_macro_detector_process_answer, pc_macro_detector_disconnect,
//     pc_macro_reporter_area_select, pc_macro_reporter_process),
//   src/map/clif.cpp:25141-25155, 25179-25187, 25204-25283, 25307-25315, 25332-25347, 25379-25387 (the packets),
//   src/map/atcommand.cpp:11414-11483 (atcommand_macrochecker_sub, ACMD_FUNC(macrochecker)).
// The client packets are read in Modules.Network/MapServer.MacroPackets.cs, the ban goes through GameWorld.LoginRequests.
// rAthena's timer is global; here it is the map's, so a player warped while being checked takes the time left along
// (OnLeaveMap / OnEnterMap, like Skills/MonkSkills.cs's spheres).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

/// <summary>sd->macro_detect and sd->captcha_upload.</summary>
public sealed class MacroDetectState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, MacroDetectState> States = new();

    public static MacroDetectState Of(Player p) => States.GetValue(p, _ => new MacroDetectState());

    /// <summary>macro_detect.cd: the image being asked; null when no check runs.</summary>
    public CaptchaData? Cd { get; internal set; }
    /// <summary>macro_detect.reporter_aid; -1 for the server (a script).</summary>
    public int ReporterAid { get; internal set; }
    private volatile int _retry;
    /// <summary>macro_detect.retry: the tries left; 0 when no check runs. Read from other actors (reporter checks).</summary>
    public int Retry { get => _retry; internal set => _retry = value; }
    /// <summary>macro_detect.timer on the player's map.</summary>
    internal TimerHandle? Timer;
    /// <summary>The time left of the timer while the player is between maps; -1 when none.</summary>
    internal long Carried = -1;
    /// <summary>macro_detect.timer != INVALID_TIMER.</summary>
    public bool TimerRunning => Timer is not null || Carried >= 0;

    /// <summary>captcha_upload.cd: the image /macro_register is sending; null when none.</summary>
    internal CaptchaData? Upload;
    /// <summary>captcha_upload.upload_size and the bytes so far.</summary>
    internal int UploadSize;
    internal int UploadTarget;
    internal byte[] UploadData = [];

    /// <summary>sd.macro_detect = {}; sd.macro_detect.timer = INVALID_TIMER.</summary>
    internal void Clear()
    {
        Timer?.Cancel();
        Timer = null;
        Carried = -1;
        Cd = null;
        ReporterAid = 0;
        Retry = 0;
    }
}

public static class MacroDetector
{
    /// <summary>e_macro_detect_status (pc.hpp:164-168).</summary>
    public const int McdTimeout = 0, McdIncorrect = 1, McdGood = 2;
    /// <summary>e_macro_report_status (pc.hpp:170-174).</summary>
    public const int McrMonitoring = 0, McrNoData = 1, McrInProgress = 2;
    /// <summary>e_macro_checker_result (clif.hpp:1492-1498).</summary>
    public const int CheckerNoGm = 0, CheckerMapFlag = 1, CheckerCooldown = 2, CheckerUnknownMap = 3, CheckerSuccess = 4;

    private static int Timeout(GameData? data) => data?.Battle.Get("macro_detection_timeout", 60000) ?? 60000;
    private static int Retries(GameData? data) => Math.Max(1, data?.Battle.Get("macro_detection_retry", 3) ?? 3);

    /// <summary>pc_macro_reporter_process (pc.cpp:15949-15973): start the check on the player. Call on its map queue.</summary>
    public static void Process(MapInstance map, Player sd, int reporterAid = -1)
    {
        var data = map.Data;
        var db = data?.Captcha;
        if (db is null || db.IsEmpty) return;
        var st = MacroDetectState.Of(sd);
        if (st.TimerRunning) return; // A captcha is already open
        // Pick a random image from the database.
        var cd = db.Random(map.Random)!;
        // Set macro detection data.
        st.Cd = cd;
        st.ReporterAid = reporterAid;
        st.Retry = Retries(data);
        // Block all actions for the target player.
        ScriptUnits.SetBlock(sd, ScriptUnits.PcBlockAll | ScriptUnits.PcBlockImmune, true);
        // Open macro detect client side.
        Request(sd, st);
        // Start the timeout timer.
        Arm(map, sd, st, Timeout(data));
    }

    /// <summary>clif_macro_detector_request: the image size, then the image in chunks of MAX_CAPTCHA_CHUNK_SIZE.</summary>
    private static void Request(Player sd, MacroDetectState st)
    {
        if (st.Cd is not { } cd) return;
        sd.Send(new ZcApplyMacroDetector { ImageSize = (ushort)cd.Image.Length });
        foreach (var chunk in Chunks(cd.Image)) sd.Send(new ZcApplyMacroDetectorCaptcha { ImageData = chunk });
    }

    private static IEnumerable<List<GuildByte>> Chunks(byte[] image)
    {
        for (var offset = 0; offset < image.Length;)
        {
            var size = Math.Min(image.Length - offset, CaptchaDb.MaxChunkSize);
            yield return image.AsSpan(offset, size).ToArray().Select(b => new GuildByte { Value = b }).ToList();
            offset += size;
        }
    }

    /// <summary>clif_macro_detector_request_show: the tries left and the timeout.</summary>
    private static void RequestShow(MapInstance? map, Player sd, MacroDetectState st) =>
        sd.Send(new ZcReqAnswerMacroDetector { RetryCount = (byte)st.Retry, Timeout = Timeout(map?.Data) });

    /// <summary>clif_macro_detector_status.</summary>
    private static void Status(Player sd, int stype) => sd.Send(new ZcCloseMacroDetector { Status = stype });

    private static void Arm(MapInstance map, Player sd, MacroDetectState st, long ms)
    {
        st.Timer?.Cancel();
        st.Carried = -1;
        TimerHandle? h = null;
        h = map.Actor.AddTimer(map.Now + ms, _ => TimedOut(map, sd, h!));
        st.Timer = h;
    }

    /// <summary>pc_macro_detector_timeout (pc.cpp:15816-15838): one try less; none left is the punishment.</summary>
    private static void TimedOut(MapInstance map, Player sd, TimerHandle handle)
    {
        var st = MacroDetectState.Of(sd);
        if (st.Timer != handle || sd.Map != map) return;
        // Remove the current timer
        st.Timer = null;
        // Deduct an answering attempt
        st.Retry -= 1;
        if (st.Retry == 0)
        {
            // All attempts have been exhausted, punish the user
            Punish(map, sd, McdTimeout);
            return;
        }
        // Update the client
        RequestShow(map, sd, st);
        // Start a new timer
        Arm(map, sd, st, Timeout(map.Data));
    }

    /// <summary>CZ_COMPLETE_APPLY_MACRO_DETECTOR_CAPTCHA (clif_parse_macro_detector_download_ack, clif.cpp:25285-25295).</summary>
    public static void DownloadAck(MapInstance map, Player sd)
    {
        var st = MacroDetectState.Of(sd);
        if (st.Retry != 0) RequestShow(map, sd, st);
    }

    /// <summary>pc_macro_detector_process_answer (pc.cpp:15845-15894). Call on the player's map queue.</summary>
    public static void Answer(MapInstance map, Player sd, string answer)
    {
        var st = MacroDetectState.Of(sd);
        // Has no captcha request
        if (st.Cd is not { } cd) return;
        if (string.Equals(answer, cd.Answer, StringComparison.Ordinal)) // strcmp
        {
            // Delete the timer, clear the macro detect data
            st.Clear();
            // Unblock all actions for the player
            ScriptUnits.SetBlock(sd, ScriptUnits.PcBlockAll, false);
            ScriptUnits.SetBlock(sd, ScriptUnits.PcBlockImmune, false);
            // Assign temporary macro variable to check failures: retry is already 0 here, so this is always
            // macro_detection_retry (as in rAthena, which reads it after clearing the data)
            map.World?.CharVariables?.SetNum(sd.CharId, "@captcha_retries", Retries(map.Data) - st.Retry);
            // Grant bonuses via script
            if (cd.Bonus is { } bonus) map.World?.Achievements.Scripts?.Reward(sd, bonus); // run_script(bonus, 0, sd.id, fake_nd->id)
            // Notify the client
            Status(sd, McdGood);
            return;
        }
        // Deduct an answering attempt
        st.Retry -= 1;
        // All attempts have been exhausted, punish the user
        if (st.Retry <= 0)
        {
            Punish(map, sd, McdIncorrect);
            return;
        }
        // Incorrect response, update the client
        RequestShow(map, sd, st);
        // Reset the timer. On purpose different: rAthena's addtick_timer(timer, gettick() + timeout) adds that to the
        // timer's own tick (timer.cpp:323-326), which moves it about the server's uptime into the future, so after one
        // wrong answer the check never times out; here it is now + timeout, as the comment there says.
        Arm(map, sd, st, Timeout(map.Data));
    }

    /// <summary>pc_macro_detector_disconnect (pc.cpp:15900-15910): leaving during a check is the punishment.</summary>
    public static void Disconnect(MapInstance? map, Player sd)
    {
        var st = MacroDetectState.Of(sd);
        // Delete the timeout timer
        st.Timer?.Cancel();
        st.Timer = null;
        st.Carried = -1;
        // If the player disconnects before clearing the challenge the player is punished.
        if (st.Retry != 0) Punish(map, sd, McdTimeout);
    }

    /// <summary>pc_macro_punishment (pc.cpp:15708-15740).</summary>
    private static void Punish(MapInstance? map, Player sd, int stype)
    {
        var data = map?.Data;
        var battle = data?.Battle;
        // Determine if there's a unique duration: solve_time("+%dnm") is that many minutes, in seconds
        var minutes = battle?.Get("macro_detection_punishment_time", 0) ?? 0;
        var duration = minutes > 0 ? (int)Math.Min((long)minutes * 60, int.MaxValue) : 0;
        var st = MacroDetectState.Of(sd);
        var reporterAid = st.ReporterAid;
        // Delete the timer, clear the macro detect data
        st.Clear();
        // Unblock all actions for the player
        ScriptUnits.SetBlock(sd, ScriptUnits.PcBlockAll, false);
        ScriptUnits.SetBlock(sd, ScriptUnits.PcBlockImmune, false);
        if ((battle?.Get("macro_detection_punishment", 0) ?? 0) == 0)
        {
            // Ban
            Status(sd, stype);
            map?.World?.LoginRequests?.Request(reporterAid, sd.Character.Name, duration == 0 ? LoginOperation.Block : LoginOperation.Ban, duration);
        }
        else
        {
            // Jail. Send success to close the window without closing the client
            Status(sd, McdGood);
            if (map is not null) RoServer.Core.Status.Jail.Start(map, sd, duration == 0 ? int.MaxValue : duration / 60);
        }
    }

    /// <summary>Unit left its map: the timer belongs to that map's actor, carry the time left.</summary>
    public static void OnLeaveMap(MapInstance map, Player sd)
    {
        var st = MacroDetectState.Of(sd);
        if (st.Timer is not { } t) return;
        t.Cancel();
        st.Timer = null;
        st.Carried = Math.Max(1, t.Due - map.Now);
    }

    /// <summary>Unit entered a map: the carried timer goes on there.</summary>
    public static void OnEnterMap(MapInstance map, Player sd)
    {
        var st = MacroDetectState.Of(sd);
        if (st.Carried < 0) return;
        Arm(map, sd, st, st.Carried);
    }

    // ---- /macro_register and its preview (GM tools)

    /// <summary>pc_macro_captcha_register (pc.cpp:15749-15769): the answer and size of an image the client uploads next.</summary>
    public static void Register(Player sd, int imageSize, string answer)
    {
        var st = MacroDetectState.Of(sd);
        st.Upload = null;
        st.UploadSize = 0;
        if (answer.Length < CaptchaDb.AnswerSizeMin || imageSize == 0 || imageSize > CaptchaDb.BmpSize)
        {
            UploadRequest(sd, st); // Notify client of failure.
            return;
        }
        st.Upload = new CaptchaData { Answer = answer };
        st.UploadTarget = imageSize;
        st.UploadData = new byte[imageSize];
        // Request the image data from the client.
        UploadRequest(sd, st);
    }

    /// <summary>clif_captcha_upload_request: captchaFlag 0 while an upload is open, 1 otherwise.</summary>
    private static void UploadRequest(Player sd, MacroDetectState st) =>
        sd.Send(new ZcAckUploadMacroDetector { CaptchaFlag = st.Upload is null ? 1 : 0 });

    /// <summary>
    /// clif_parse_captcha_upload and pc_macro_captcha_register_upload (clif.cpp:25157-25177, pc.cpp:15778-15812): one
    /// chunk; the last one adds the image under the first free id. rAthena reads captcha_upload.cd without checking it
    /// (a chunk with no upload open crashes it); such a chunk is dropped here.
    /// </summary>
    public static void Upload(GameData data, Player sd, ReadOnlySpan<byte> chunk)
    {
        var st = MacroDetectState.Of(sd);
        if (chunk.Length < 1 || chunk.Length > CaptchaDb.MaxChunkSize) return;
        if (st.Upload is not { } cd) return;
        if (st.UploadSize + chunk.Length > st.UploadTarget) return;
        chunk.CopyTo(st.UploadData.AsSpan(st.UploadSize));
        st.UploadSize += chunk.Length;
        // Notify that the image finished uploading.
        if (st.UploadSize != st.UploadTarget) return;
        // Tell the client that the upload was finished
        sd.Send(new ZcCompleteUploadMacroDetectorCaptcha());
        // Look for a free key; the uploaded image has no bonus script (bonus_script stays nullptr)
        data.Captcha.Add(st.UploadData, cd.Answer, null);
        st.Upload = null;
        st.UploadSize = 0;
        st.UploadData = [];
    }

    /// <summary>clif_captcha_preview_response (clif.cpp:25204-25237).</summary>
    public static void Preview(GameData data, Player sd, int captchaId)
    {
        var cd = data.Captcha.Find(captchaId);
        sd.Send(new ZcAckPreviewMacroDetector { CaptchaFlag = cd is null ? 1 : 0, ImageSize = (ushort)(cd?.Image.Length ?? 0) });
        if (cd is null) return;
        foreach (var chunk in Chunks(cd.Image)) sd.Send(new ZcPreviewMacroDetectorCaptcha { ImageData = chunk });
    }

    /// <summary>
    /// pc_macro_reporter_area_select (pc.cpp:15930-15943): the account ids of the players in the square around (x, y),
    /// in map_foreachinarea's order. Call on the player's map queue.
    /// </summary>
    public static void AreaSelect(MapInstance map, Player sd, int x, int y, int radius)
    {
        var aids = new List<ZcAckPlayerAidInRangeSub>();
        foreach (var u in map.UnitsInArea(x - radius, y - radius, x + radius, y + radius, mobs: false))
            if (u is Player p) aids.Add(new ZcAckPlayerAidInRangeSub { Aid = (uint)p.Id });
        sd.Send(new ZcAckPlayerAidInRange { Aids = aids });
    }

    /// <summary>
    /// clif_parse_macro_reporter_ack after the permission check (clif.cpp:25358-25376), on the target's map queue: a check
    /// already running is MCR_INPROGRESS, no images MCR_NO_DATA, else the check starts and the reporter gets MCR_MONITORING.
    /// </summary>
    public static void ReporterAck(MapInstance map, Player reporter, Player target)
    {
        var data = map.Data;
        if (MacroDetectState.Of(target).Retry != 0)
        {
            reporter.Send(new ZcAckApplyMacroDetector { Status = McrInProgress });
            return;
        }
        if (data?.Captcha is not { IsEmpty: false })
        {
            reporter.Send(new ZcAckApplyMacroDetector { Status = McrNoData });
            return;
        }
        Process(map, target, reporter.AccountId);
        reporter.Send(new ZcAckApplyMacroDetector { Status = McrMonitoring });
    }

    /// <summary>
    /// atcommand_macrochecker_sub (atcommand.cpp:11414-11439): not the GM, not a GM of the same or a higher group level,
    /// not an autotrader. rAthena counts these players even when the check does not start (no images, one already running).
    /// </summary>
    public static bool Eligible(GameData data, Player target, int reporterAid, int reporterGroupLevel) =>
        target.AccountId != reporterAid // Dont start the macro checking on self
        && data.Groups.Level(target.GroupId) < reporterGroupLevel // Dont start it on other GMs with same or higher level
        && (AutotradeState.Of(target).Flags & Autotrade.On) == 0; // Dont start it on autotraders
}
