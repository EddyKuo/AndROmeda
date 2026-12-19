// ItemUi operations for the roulette window (rathena open_roulette, script.cpp:26450; the window packets
// clif_parse_roulette_*; roulette points are the character variables RouletteGold / RouletteSilver / RouletteBronze).
namespace RoServer.GameApi;

/// <summary>Roulette points (sd->roulette_point).</summary>
public sealed record RoulettePoints(int Gold, int Silver, int Bronze);

/// <summary>
/// The roulette state after a spin or claim. Result is GENERATE_ROULETTE_ACK (0 success, 2 not enough points, 3 losing
/// cell) for Spin and RECV_ROULETTE_ITEM_REQ (0 success, 1 failed, 2 over count, 3 over weight) for Claim. Stage and
/// Index are the cell the spin stopped on; ItemId and Amount the item there; BonusItemId the current bonus item.
/// </summary>
public sealed record RouletteOutcome(int Result, int Stage, int Index, int ItemId, int Amount, int BonusItemId, RoulettePoints Points);

/// <summary>The roulette window and roulette points.</summary>
public interface IRouletteApi
{
    /// <summary>open_roulette: opens the window for the subject (ZC_ACK_OPEN_ROULETTE). Unavailable when feature.roulette is off.</summary>
    ApiResult OpenRoulette(CallContext ctx);

    /// <summary>
    /// CZ_REQ_GENERATE_ROULETTE: one spin (an unclaimed prize is given first). Unavailable when feature.roulette is off or
    /// the previous spin is still turning (no answer then, as rathena).
    /// </summary>
    ApiResult<RouletteOutcome> SpinRoulette(CallContext ctx);

    /// <summary>CZ_RECV_ROULETTE_ITEM: takes the prize of the last spin. Unavailable when off or still turning.</summary>
    ApiResult<RouletteOutcome> ClaimRoulette(CallContext ctx);

    /// <summary>The subject's roulette points (readparam RouletteGold / RouletteSilver / RouletteBronze).</summary>
    ApiResult<RoulettePoints> GetRoulettePoints(CallContext ctx);

    /// <summary>
    /// Adds to the subject's roulette points (negative takes); InvalidArgument when a result would be below 0.
    /// Value = the points afterwards.
    /// </summary>
    ApiResult<RoulettePoints> AddRoulettePoints(CallContext ctx, int gold, int silver, int bronze);
}
