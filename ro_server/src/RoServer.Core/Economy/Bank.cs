// The zeny bank. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc.cpp pc_bank_deposit / pc_bank_withdraw (e_BANKING_DEPOSIT_ACK, e_BANKING_WITHDRAW_ACK in pc.hpp)
//  - src/map/clif.cpp:7377-7575 clif_bank_open, clif_bank_close, clif_Bank_Check, clif_bank_deposit,
//    clif_bank_withdraw and their parse functions (the packet side is in RoServer.Host).
// save_settings has CHARSAVE_BANK (conf/map_athena.conf), so rathena saves right after each change; here the
// zeny and the vault are written in one transaction (EconomyWrite) and the answer goes out after it. When the
// write fails nothing changed and the client gets BDA_ERROR / BWA_UNKNOWN_ERROR.
// Left out: the red chat line msg 1495 when a withdraw would go over MAX_ZENY (the answer is the same error).
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Economy;

/// <summary>e_BANKING_DEPOSIT_ACK (pc.hpp).</summary>
public enum BankDepositAck : short { Success = 0, Error = 1, NoMoney = 2, Overflow = 3 }

/// <summary>e_BANKING_WITHDRAW_ACK (pc.hpp).</summary>
public enum BankWithdrawAck : short { Success = 0, NoMoney = 1, UnknownError = 2 }

public sealed class BankState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, BankState> States = new();
    public static BankState Of(Player p) => States.GetValue(p, _ => new BankState());
    /// <summary>sd->state.banking: the bank window is open.</summary>
    public bool Open { get; set; }
}

public static class Bank
{
    /// <summary>MF_NOBANK of e_mapflag (map.hpp).</summary>
    public const int MapFlagNoBank = 77;

    /// <summary>battle_config.feature_banking_state_enforce (default no).</summary>
    public static bool StateEnforce(GameWorld world) => world.Data.Battle.Get("feature.banking_state_enforce", 0) != 0;

    /// <summary>pc_bank_deposit, written with the zeny in one transaction.</summary>
    public static BankDepositAck Deposit(GameWorld world, Player sd, int money)
    {
        if (StateEnforce(world) && !BankState.Of(sd).Open) return BankDepositAck.Error;
        var points = AccountPoints.Of(world, sd);
        var limitCheck = (uint)money + (uint)points.BankVault;
        if (money <= 0 || limitCheck > AccountPoints.MaxBankZeny) return BankDepositAck.Overflow;
        if (money > sd.Character.Zeny) return BankDepositAck.NoMoney;
        var ok = EconomyWrite.Run(world, sd, () =>
        {
            Experience.PayZeny(sd, money);
            points.BankVault += money;
            return true;
        });
        if (!ok)
        {
            Items.EconomyCommit.ResendZeny(sd);
            return BankDepositAck.Error;
        }
        return BankDepositAck.Success;
    }

    /// <summary>pc_bank_withdraw, written with the zeny in one transaction.</summary>
    public static BankWithdrawAck Withdraw(GameWorld world, Player sd, int money)
    {
        if (StateEnforce(world) && !BankState.Of(sd).Open) return BankWithdrawAck.UnknownError;
        var points = AccountPoints.Of(world, sd);
        var limitCheck = (uint)money + (uint)sd.Character.Zeny;
        if (money <= 0) return BankWithdrawAck.UnknownError;
        if (money > points.BankVault) return BankWithdrawAck.NoMoney;
        if (limitCheck > int.MaxValue) return BankWithdrawAck.UnknownError; // MAX_ZENY; msg 1495 left out
        var ok = EconomyWrite.Run(world, sd, () =>
        {
            Experience.GetZeny(sd, money);
            points.BankVault -= money;
            return true;
        });
        if (!ok)
        {
            Items.EconomyCommit.ResendZeny(sd);
            return BankWithdrawAck.UnknownError;
        }
        return BankWithdrawAck.Success;
    }

    public static ZcBankingCheck Check(GameWorld world, Player sd) => new() { Money = AccountPoints.Of(world, sd).BankVault, Reason = 0 };

    public static ZcAckBankingDeposit DepositAck(GameWorld world, Player sd, BankDepositAck reason) =>
        new() { Reason = (short)reason, Money = AccountPoints.Of(world, sd).BankVault, Zeny = sd.Character.Zeny };

    public static ZcAckBankingWithdraw WithdrawAck(GameWorld world, Player sd, BankWithdrawAck reason) =>
        new() { Reason = (short)reason, Money = AccountPoints.Of(world, sd).BankVault, Zeny = sd.Character.Zeny };
}
