// Shared by the array commands: SCRIPT_MAX_ARRAYSIZE (script.hpp:134) and not_server_variable
// (script.hpp:126) of rathena (commit 1c33058), GPL-3.0.
namespace RoServer.Scripting.Commands;

internal static class Arrays
{
    public const uint MaxSize = uint.MaxValue - 1; // SCRIPT_MAX_ARRAYSIZE

    public static bool NeedsPlayer(ReadOnlySpan<byte> name) => name[0] != '$' && name[0] != '.' && name[0] != '\'';
}
