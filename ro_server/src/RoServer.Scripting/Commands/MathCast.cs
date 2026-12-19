// Ported from rathena src/map/script.cpp:17966-17983 (the (int32) casts in sqrt and pow) (commit 1c33058), GPL-3.0.
// (int32) of a double that does not fit is INT32_MIN on the x86-64 reference build
// (cvttsd2si); .NET saturates instead, so CInt does it by hand.
namespace RoServer.Scripting.Commands;

internal static class MathCast
{
    public static int CInt(double d) => double.IsNaN(d) || d >= 2147483648.0 || d <= -2147483649.0 ? int.MinValue : (int)d;
}
