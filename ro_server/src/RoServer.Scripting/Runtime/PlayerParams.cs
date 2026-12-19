// Character parameters scripts read and write (BaseLevel, Zeny, Class...) through the Game API.
// Ported from rathena src/map/pc.cpp:10204-10300 pc_readparam (the cases listed below) and
// 10460-10465 pc_setparam SP_ZENY (commit 1c33058), GPL-3.0. Numbers are rathena's enum _sp
// (src/map/map.hpp:498-506), which db/const.yml and script_constants.hpp export as parameters.
// Other parameters (BaseJob, BaseClass, Sex, Upper, the battle_status values ...) go to Player.ReadParam; null when the
// character is offline.
using RoServer.GameApi;

namespace RoServer.Scripting.Runtime;

public static class PlayerParams
{
    public const int BaseExp = 1, JobExp = 2, Hp = 5, MaxHp = 6, Sp = 7, MaxSp = 8, StatusPoint = 9, BaseLevel = 11,
        SkillPoint = 12, Str = 13, Agi = 14, Vit = 15, Int = 16, Dex = 17, Luk = 18, Class = 19, Zeny = 20,
        Weight = 24, MaxWeight = 25, JobLevel = 55,
        RouletteBronze = 128, RouletteSilver = 129, RouletteGold = 130; // map.hpp:519-521
    private const long MaxZeny = int.MaxValue; // MAX_ZENY

    /// <summary>pc_readparam; null when the character is offline or the parameter is not adapted.</summary>
    public static long? Read(IGameApi api, int charId, int type)
    {
        var ctx = new CallContext(Caller.System, charId);
        switch (type)
        {
            case BaseExp or JobExp or Hp or MaxHp or Sp or MaxSp or BaseLevel or Class or Zeny or JobLevel:
                {
                    if (api.Player.Get(ctx, charId) is not { Ok: true, Value: { } p }) return null;
                    return type switch
                    {
                        BaseExp => p.BaseExp,
                        JobExp => p.JobExp,
                        Hp => p.Hp,
                        MaxHp => p.MaxHp,
                        Sp => p.Sp,
                        MaxSp => p.MaxSp,
                        BaseLevel => p.BaseLevel,
                        Class => p.Class,
                        Zeny => p.Zeny,
                        _ => p.JobLevel,
                    };
                }
            case StatusPoint or SkillPoint or Str or Agi or Vit or Int or Dex or Luk or Weight or MaxWeight:
                {
                    if (api.Player.GetDetail(ctx, charId) is not { Ok: true, Value: { } d }) return null;
                    return type switch
                    {
                        StatusPoint => d.StatusPoint,
                        SkillPoint => d.SkillPoint,
                        Str => d.Str,
                        Agi => d.Agi,
                        Vit => d.Vit,
                        Int => d.Int,
                        Dex => d.Dex,
                        Luk => d.Luk,
                        Weight => d.Weight,
                        _ => d.MaxWeight,
                    };
                }
            case RouletteBronze or RouletteSilver or RouletteGold: // pc.cpp:10259-10261
                {
                    if (api.ItemUi.GetRoulettePoints(ctx) is not { Ok: true, Value: { } r }) return null;
                    return type == RouletteBronze ? r.Bronze : type == RouletteSilver ? r.Silver : r.Gold;
                }
            default:
                // the rest of pc_readparam (BaseJob, BaseClass, Sex, Upper, the battle status ...) is Player.ReadParam
                return api.Player.ReadParam(ctx, charId, type) is { Ok: true } rp ? rp.Value : null;
        }
    }

    /// <summary>pc_setparam; only SP_ZENY so far (set Zeny, ...). False when it failed or is not adapted.</summary>
    public static bool Write(IGameApi api, int charId, int type, long value)
    {
        if (type is RouletteBronze or RouletteSilver or RouletteGold) return WriteRoulette(api, charId, type, value);
        if (type != Zeny) return false;
        if (value < 0) return false; // can't set negative zeny
        var ctx = new CallContext(Caller.Npc(0), charId);
        if (api.Player.Get(ctx, charId) is not { Ok: true, Value: { } p }) return false;
        var delta = Math.Clamp(value, 0, MaxZeny) - p.Zeny;
        if (delta == 0) return true;
        return api.Player.AddZeny(ctx, (int)delta).Ok;
    }

    /// <summary>pc_setparam SP_ROULETTE_* (pc.cpp:10606-10617). rathena stores the value as given, even below 0; Roulette points cannot go below 0 through the API, so a negative value is stored as 0 here.</summary>
    private static bool WriteRoulette(IGameApi api, int charId, int type, long value)
    {
        var ctx = new CallContext(Caller.Npc(0), charId);
        if (api.ItemUi.GetRoulettePoints(ctx) is not { Ok: true, Value: { } r }) return false;
        var v = (int)Math.Clamp(value, 0, int.MaxValue);
        var r2 = api.ItemUi.AddRoulettePoints(ctx,
            type == RouletteGold ? v - r.Gold : 0, type == RouletteSilver ? v - r.Silver : 0, type == RouletteBronze ? v - r.Bronze : 0);
        return r2.Ok;
    }
}
