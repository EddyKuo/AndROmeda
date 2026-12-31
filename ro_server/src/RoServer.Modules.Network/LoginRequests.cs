// chrif_req_login_operation and what the char and login servers do with it, for the block and ban Core asks for
// (GameWorld.LoginRequests: the macro detector's punishment). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/char/char_mapif.cpp:748-845 (chmapif_parse_fwlog_changestatus: the character by name, 0x2724 / 0x2725 to the login
//     server, then the 0x2b0f answer to a reporter that is not the server itself),
//   src/login/loginchrif.cpp:311-400 (logchrif_parse_requpdaccstate, logchrif_parse_reqbanacc: write the account, then
//     0x2731 to every char server),
//   src/map/chrif.cpp:906-958 (chrif_ack_login_req: msg 424-427 to the reporter), 1086-1126 (chrif_ban: msg 411+state or
//     423 to the character, then the connection is closed).
// The three servers share one process here, so the order is kept by doing the steps in that order: the reporter's answer
// first (the char server sends it right after forwarding), then the account change and the kick.
using RoServer.Bootstrap;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed class LoginRequests(GameWorld world, IAccountStore accounts, ICharStore chars) : ILoginRequests
{
    /// <summary>Called when a request is done (tests).</summary>
    public event Action<string, LoginOperation>? Done;

    private readonly RunningTasks _running = new();

    public void Request(int reporterAid, string targetName, LoginOperation op, int seconds) =>
        _running.Add(RunAsync(reporterAid, targetName, op, seconds).ContinueWith(
            t => Console.Error.WriteLine($"login request {op} for '{targetName}' failed: {t.Exception!.GetBaseException().Message}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default));

    /// <summary>Waits for the requests that are being written.</summary>
    public Task FlushAsync() => _running.DrainAsync();

    private async Task RunAsync(int reporterAid, string targetName, LoginOperation op, int seconds)
    {
        var found = await chars.FindByNameAsync(targetName);
        // 0x2b0f: 0 done, 1 not found (the login server is always reachable here)
        if (reporterAid != -1 && world.OnlineByAccount(reporterAid) is { } reporter)
        {
            var action = world.Data.Msg(427 + (int)op); // block | ban | unblock | unban
            var name = targetName.Length > 24 ? targetName[..24] : targetName; // %.*s with NAME_LENGTH
            var line = found is null
                ? Core.Data.MsgTable.CFormat(world.Data.Msg(425).Replace("%.*s", "%s"), name) // The player '%.*s' doesn't exist.
                : Core.Data.MsgTable.CFormat(world.Data.Msg(424).Replace("%.*s", "%s"), action, name); // Login-serv has been asked to %s the player '%.*s'.
            EnterSequence.DisplayMessage(reporter, line);
        }
        if (found is { } who)
        {
            switch (op)
            {
                case LoginOperation.Block:
                    if (await accounts.SetStateAsync(who.AccountId, 5)) Kick(who.AccountId, world.Data.Msg(411 + 5)); // state != 0: 0x2731
                    break;
                case LoginOperation.Unblock:
                    await accounts.SetStateAsync(who.AccountId, 0); // state 0 tells nobody
                    break;
                case LoginOperation.Ban:
                    var now = world.WallClock.GetUtcNow().UtcDateTime;
                    if (await accounts.BanAsync(who.AccountId, seconds, now) is { } until)
                        Kick(who.AccountId, Core.Data.MsgTable.CFormat(world.Data.Msg(423), "account", // Your %s has been banished until %s
                            TimeZoneInfo.ConvertTimeFromUtc(until, world.WallClock.LocalTimeZone).ToString("dd-MM-yyyy HH:mm:ss")));
                    break;
            }
        }
        Done?.Invoke(targetName, op);
    }

    /// <summary>chrif_ban: the message, then set_eof and map_quit.</summary>
    private void Kick(int accountId, string message)
    {
        if (world.OnlineByAccount(accountId) is not { } sd) return; // nothing to do on map if player not connected
        EnterSequence.DisplayMessage(sd, message);
        sd.Client.Disconnect();
    }
}
