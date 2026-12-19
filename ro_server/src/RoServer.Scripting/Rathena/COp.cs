// Ported from rathena src/map/script.hpp:222-265 (enum c_op) and
// src/map/script.cpp:394-447 (script_op2name) (commit 1c33058), GPL-3.0.
// The numeric values are part of the bytecode layout and must not change.
namespace RoServer.Scripting.Rathena;

public enum COp : byte
{
    C_NOP, // end of script/no value (nil)
    C_POS,
    C_INT, // number
    C_PARAM, // parameter variable (see pc_readparam/pc_setparam)
    C_FUNC, // buildin function call
    C_STR, // string (free'd automatically)
    C_CONSTSTR, // string (not free'd)
    C_ARG, // start of argument list
    C_NAME,
    C_EOL, // end of line (extra stack values are cleared)
    C_RETINFO,
    C_USERFUNC, // internal script function
    C_USERFUNC_POS, // internal script function label
    C_REF, // the next call to c_op2 should push back a ref to the left operand

    // operators
    C_OP3, // a ? b : c
    C_LOR, // a || b
    C_LAND, // a && b
    C_LE, // a <= b
    C_LT, // a < b
    C_GE, // a >= b
    C_GT, // a > b
    C_EQ, // a == b
    C_NE, // a != b
    C_XOR, // a ^ b
    C_OR, // a | b
    C_AND, // a & b
    C_ADD, // a + b
    C_SUB, // a - b
    C_MUL, // a * b
    C_DIV, // a / b
    C_MOD, // a % b
    C_NEG, // - a
    C_LNOT, // ! a
    C_NOT, // ~ a
    C_R_SHIFT, // a >> b
    C_L_SHIFT, // a << b
    C_ADD_POST, // a++
    C_SUB_POST, // a--
    C_ADD_PRE, // ++a
    C_SUB_PRE, // --a
}

public static class COpNames
{
    /// <summary>script_op2name: the enum name, or "???" for an unknown value.</summary>
    public static string Name(int op) => op is >= 0 and <= (int)COp.C_SUB_PRE ? ((COp)op).ToString() : "???";
}
