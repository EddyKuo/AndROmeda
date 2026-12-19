// chrif_req_login_operation (rathena src/map/chrif.cpp:836-857, commit 1c33058, GPL-3.0): the map server asks the char and
// login servers to block or ban an account by character name. ro_server's three servers share one process, so the
// RoServer.Modules.Network sets an implementation that writes the account row and kicks the account (LoginRequests.cs).
namespace RoServer.Core.World;

/// <summary>enum chrif_req_op (chrif.hpp): the operations Core asks for.</summary>
public enum LoginOperation
{
    Block = 1,
    Ban = 2,
    Unblock = 3,
    Unban = 4,
}

/// <summary>Account operations by character name (chrif_req_login_operation); answered asynchronously.</summary>
public interface ILoginRequests
{
    /// <param name="reporterAid">The account that asked; -1 for the server itself (no answer is sent).</param>
    /// <param name="targetName">The character whose account is changed.</param>
    /// <param name="seconds">For Ban: the seconds added to the ban (timediff).</param>
    void Request(int reporterAid, string targetName, LoginOperation op, int seconds);
}

public sealed partial class GameWorld
{
    /// <summary>chrif_req_login_operation; null without login and char servers (tests), when the request goes nowhere.</summary>
    public ILoginRequests? LoginRequests { get; set; }
}
