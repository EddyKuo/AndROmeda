// Login server: CA_LOGIN -> AC_ACCEPT_LOGIN / AC_REFUSE_LOGIN
// (upstream/rathena/src/login/loginclif.cpp logclif_parse_reqauth_raw,
// logclif_auth_ok, logclif_auth_failed; docs/5-research/53-server/535-m1b-packets-20260219.md §2).
using System.Buffers.Binary;
using System.Text;
using RoServer.Bootstrap.Login;
using RoServer.Bootstrap;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Modules.Network.Login;

public sealed class LoginServer(ServerConfig config, IAccountStore accounts, AuthRegistry auth)
{
    // rathena refusal codes (logclif_auth_failed callers in loginclif.cpp, login.cpp login_mmo_auth).
    public const uint UnregisteredId = 0;
    public const uint IncorrectPassword = 1;
    public const uint Expired = 2;
    public const uint Rejected = 3;
    public const uint Banned = 6;

    public async Task HandleAsync(PacketConnection conn)
    {
        await conn.RunAsync(async bytes =>
        {
            var id = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            switch (id)
            {
                case CaLogin.PacketId:
                    await OnLogin(conn, CaLogin.Decode(bytes));
                    break;
                case 0x0204: // CA_EXE_HASHCHECK: ignored, as rathena does unless client_hash_check is on
                case 0x0200: // CA_CONNECT_INFO_CHANGED: keepalive
                    break;
                default:
                    Console.Error.WriteLine($"login conn {conn.Id}: unexpected 0x{id:x4}, closing");
                    conn.Close();
                    break;
            }
        });
    }

    private async Task OnLogin(PacketConnection conn, CaLogin p)
    {
        var userid = Latin1(p.Username);
        var password = Latin1(p.Password);
        var refuse = await Authenticate(userid, password);
        if (refuse.Code is { } code)
        {
            conn.Send(new AcRefuseLogin { Error = code, UnblockTime = Encoding.ASCII.GetBytes(refuse.UnblockTime ?? "") });
            Console.WriteLine($"login: '{userid}' refused ({code})");
            return;
        }
        var account = refuse.Account!;
        await accounts.RecordLoginAsync(account.AccountId, conn.Remote.Split(':')[0]);
        var sex = account.Sex == "F" ? (byte)0 : (byte)1;
        var ticket = auth.IssueLogin(account.AccountId, sex, account.GroupId);
        conn.Send(new AcAcceptLogin
        {
            LoginId1 = ticket.LoginId1,
            Aid = (uint)account.AccountId,
            LoginId2 = ticket.LoginId2,
            Sex = sex,
            Token = [],
            CharServers =
            [
                new AcAcceptLoginSub
                {
                    Ip = config.PublicIp,
                    Port = (ushort)config.CharPort,
                    Name = Encoding.ASCII.GetBytes(config.ServerName),
                    Users = 0,
                    Type = 0,
                    IsNew = 0,
                },
            ],
        });
        Console.WriteLine($"login: '{userid}' accepted (aid {account.AccountId})");
    }

    private async Task<(uint? Code, string? UnblockTime, AccountRow? Account)> Authenticate(string userid, string password)
    {
        var account = await accounts.FindAsync(userid);
        if (account is null) return (UnregisteredId, null, null);
        if (!PasswordHasher.Verify(password, account.PasswordHash, account.PasswordSalt, account.PasswordIter))
            return (IncorrectPassword, null, null);
        if (account.ExpirationTime is { } exp && exp < auth.Clock.GetUtcNow().UtcDateTime) return (Expired, null, null);
        if (account.UnbanTime is { } unban && unban > auth.Clock.GetUtcNow().UtcDateTime)
            return (Banned, unban.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"), null);
        if (account.State != 0) return ((uint)account.State - 1, null, null);
        return (null, null, account);
    }

    /// <summary>NUL-terminated client text; the client sends the user's bytes as typed.</summary>
    public static string Latin1(byte[] raw)
    {
        var end = Array.IndexOf(raw, (byte)0);
        return Encoding.Latin1.GetString(raw, 0, end < 0 ? raw.Length : end);
    }
}
