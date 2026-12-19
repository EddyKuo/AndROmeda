// What a player holds on the account: cash points, Kafra points and the bank vault.
// rathena keeps them as account variables (#CASHPOINTS, #KAFRAPOINTS: pc.cpp:2370-2371 pc_reg_received;
// #BANKVAULT: BANK_VAULT_VAR, pc.hpp) and copies them into map_session_data (cashPoints, kafraPoints,
// bank_vault). Here there is no copy: once the character's variables are loaded, reads and writes go to the
// script variable store through GameWorld.CharVariables (Items/ICharVariables.cs), the same values scripts see with
// #CASHPOINTS. RoServer.Host's ScriptVarStore writes account_var inside the character save transaction, so a purchase
// or bank change is written together with the zeny and items it changed (Economy/EconomyWrite.cs).
// Without a loaded store (unit tests, a player that was never loaded) the values live in this object.
using System.Runtime.CompilerServices;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Economy;

public sealed class AccountPoints
{
    private static readonly ConditionalWeakTable<Player, AccountPoints> States = new();

    /// <summary>The player's points, read and written through world.CharVariables when its variables are loaded.</summary>
    public static AccountPoints Of(GameWorld world, Player p)
    {
        var a = States.GetValue(p, _ => new AccountPoints());
        a._vars = world.CharVariables;
        a._charId = p.CharId;
        return a;
    }

    /// <summary>Account variable names as rathena spells them (CASHPOINT_VAR, KAFRAPOINT_VAR, BANK_VAULT_VAR).</summary>
    public const string CashVar = "#CASHPOINTS", KafraVar = "#KAFRAPOINTS", BankVar = "#BANKVAULT";
    /// <summary>MAX_CASHPOINT, MAX_KAFRAPOINT, MAX_BANK_ZENY (mmo.hpp): INT_MAX.</summary>
    public const int MaxCash = int.MaxValue, MaxKafra = int.MaxValue, MaxBankZeny = int.MaxValue;

    private ICharVariables? _vars;
    private int _charId;
    private int _cash, _kafra, _bank;

    private ICharVariables? Shared => _vars is { } v && v.IsLoaded(_charId) ? v : null;

    private int Read(string name, int local) =>
        Shared is { } v ? (int)Math.Clamp(v.GetNum(_charId, name), 0, int.MaxValue) : local;

    private void Write(string name, ref int local, int value)
    {
        local = value;
        Shared?.SetNum(_charId, name, value); // pc_setaccountreg: 0 deletes the variable
    }

    public int Cash { get => Read(CashVar, _cash); set => Write(CashVar, ref _cash, value); }
    public int Kafra { get => Read(KafraVar, _kafra); set => Write(KafraVar, ref _kafra, value); }
    public int BankVault { get => Read(BankVar, _bank); set => Write(BankVar, ref _bank, value); }

    public (int Cash, int Kafra, int Bank) Copy() => (Cash, Kafra, BankVault);

    public void Restore((int Cash, int Kafra, int Bank) saved)
    {
        if (Cash != saved.Cash) Cash = saved.Cash;
        if (Kafra != saved.Kafra) Kafra = saved.Kafra;
        if (BankVault != saved.Bank) BankVault = saved.Bank;
    }
}
