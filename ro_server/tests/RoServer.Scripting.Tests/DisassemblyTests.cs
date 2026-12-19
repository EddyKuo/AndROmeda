// Disassembly goldens in rAthena's DEBUG_DISASM format (script.cpp:2623-2655, without the
// CL_CLL escape). Checked by hand: the printed position is the op position + 1 (it is printed
// after get_com), except C_INT which get_com does not consume; C_POS values point at the op
// that follows the label; generated lines (goto __IF0_FIN; etc.) get no C_EOL of their own.
// Variable names are chosen so their first-seen spelling is the one written here.
namespace RoServer.Scripting.Tests;

public sealed class DisassemblyTests
{
    [Fact]
    public void Arithmetic() => Assert.Equal(
        """
        000001 C_NAME setr
        000005 C_ARG
        000006 C_NAME .@a
        000009 C_INT 1
        00000a C_INT 2
        00000b C_INT 3
        00000d C_MUL
        00000e C_ADD
        00000f C_FUNC
        000010 C_EOL
        000011 C_NOP

        """.Replace("\r\n", "\n"),
        ScriptTestEnv.Disasm(@"{ .@a = 1 + 2 * 3; }"));

    [Fact]
    public void IfOrQuirk() => Assert.Equal(
        """
        000001 C_NAME jump_zero
        000005 C_ARG
        000006 C_NAME .@a
        00000a C_NAME .@b
        00000e C_LOR
        00000f C_POS 0x000025
        000013 C_FUNC
        000014 C_EOL
        000015 C_NAME end
        000019 C_ARG
        00001a C_FUNC
        00001b C_EOL
        00001c C_NAME goto
        000020 C_ARG
        000021 C_POS 0x000025
        000025 C_FUNC
        000026 C_EOL
        000027 C_NOP

        """.Replace("\r\n", "\n"),
        ScriptTestEnv.Disasm(@"{ if (.@a) || (.@b) end; }"));

    [Fact]
    public void MenuNextLineLabel() => Assert.Equal(
        """
        000001 C_NAME menu
        000005 C_ARG
        000006 C_STR A
        000009 C_POS 0x000015
        00000d C_STR B
        000010 C_POS 0x000015
        000014 C_FUNC
        000015 C_EOL
        000016 C_NAME end
        00001a C_ARG
        00001b C_FUNC
        00001c C_EOL
        00001d C_NOP

        """.Replace("\r\n", "\n"),
        ScriptTestEnv.Disasm(@"{ menu ""A"",L_A,""B"",-; L_A: end; }"));

    [Fact]
    public void NegativeAndWideIntegers() => Assert.Equal(
        """
        000001 C_NAME setr
        000005 C_ARG
        000006 C_NAME .@x
        000009 C_INT 5
        00000b C_NEG
        00000c C_FUNC
        00000d C_EOL
        00000e C_NAME setr
        000012 C_ARG
        000013 C_NAME .@y
        000016 C_INT -2147483648
        00001d C_FUNC
        00001e C_EOL
        00001f C_NAME setr
        000023 C_ARG
        000024 C_NAME .@z
        000027 C_INT 100
        00002a C_FUNC
        00002b C_EOL
        00002c C_NOP

        """.Replace("\r\n", "\n"),
        ScriptTestEnv.Disasm(@"{ .@x = -5; .@y = 2147483648; .@z = 100; }"));

    [Fact]
    public void LocalFunction() => Assert.Equal(
        """
        000001 C_EOL
        000002 C_NAME callsub
        000006 C_ARG
        000007 C_POS 0x00001e
        00000a C_INT 1
        00000c C_FUNC
        00000d C_EOL
        00000e C_NAME end
        000012 C_ARG
        000013 C_FUNC
        000014 C_EOL
        000015 C_NAME goto
        000019 C_ARG
        00001a C_POS 0x000034
        00001e C_FUNC
        00001f C_EOL
        000020 C_EOL
        000021 C_NAME return
        000025 C_ARG
        000026 C_NAME getarg
        00002a C_ARG
        00002a C_INT 0
        00002c C_FUNC
        00002d C_FUNC
        00002e C_EOL
        00002f C_NAME return
        000033 C_ARG
        000034 C_FUNC
        000035 C_EOL
        000036 C_NOP

        """.Replace("\r\n", "\n"),
        ScriptTestEnv.Disasm(@"{ function F; F(1); end; function F { return getarg(0); } }"));

    [Fact]
    public void WhileAndDoWhile() => Assert.Equal(
        """
        000001 C_NAME setr
        000005 C_ARG
        000006 C_NAME .@i
        000009 C_INT 0
        00000b C_FUNC
        00000c C_EOL
        00000d C_NAME jump_zero
        000011 C_ARG
        000012 C_NAME .@i
        000015 C_INT 2
        000017 C_LT
        000018 C_POS 0x00003c
        00001c C_FUNC
        00001d C_EOL
        00001e C_NAME setr
        000022 C_ARG
        000023 C_NAME .@i
        000027 C_NAME .@i
        00002a C_INT 1
        00002c C_ADD
        00002d C_NAME .@i
        000031 C_FUNC
        000032 C_EOL
        000033 C_NAME goto
        000037 C_ARG
        000038 C_POS 0x00000c
        00003c C_FUNC
        00003d C_EOL
        00003e C_EOL
        00003f C_EOL
        000040 C_NAME setr
        000044 C_ARG
        000045 C_NAME .@i
        000049 C_NAME .@i
        00004c C_INT 1
        00004e C_SUB
        00004f C_NAME .@i
        000053 C_FUNC
        000054 C_EOL
        000055 C_EOL
        000056 C_NAME jump_zero
        00005a C_ARG
        00005b C_NAME .@i
        00005f C_POS 0x00006d
        000063 C_FUNC
        000064 C_NAME goto
        000068 C_ARG
        000069 C_POS 0x00003d
        00006d C_FUNC
        00006e C_EOL
        00006f C_NOP

        """.Replace("\r\n", "\n"),
        ScriptTestEnv.Disasm(@"{ .@i = 0; while (.@i < 2) .@i++; do { .@i--; } while (.@i); }"));

}
