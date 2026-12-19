// Roulette state of a player: map_session_data::state.roulette_open, sd->roulette and sd->roulette_point
// (rathena src/map/pc.hpp:459, 905-922, commit 1c33058, GPL-3.0).
namespace RoServer.Core.Items;

public sealed partial class ItemUiState
{
    /// <summary>state.roulette_open.</summary>
    public bool RouletteOpen { get; set; }
    /// <summary>roulette.stage: the level the next spin is on (0-based).</summary>
    public int RouletteStage { get; set; }
    /// <summary>roulette.prizeStage / prizeIdx: the cell the last spin stopped on; prizeIdx -1 for none.</summary>
    public int RoulettePrizeStage { get; set; }
    public int RoulettePrizeIdx { get; set; } = -1;
    /// <summary>roulette.claimPrize: the last spin's item is waiting to be taken.</summary>
    public bool RouletteClaimPrize { get; set; }
    /// <summary>roulette.bonusItemID.</summary>
    public int RouletteBonusItemId { get; set; }
    /// <summary>roulette.tick: no spin or claim before this time (ms of the world clock), 0 for none.</summary>
    public long RouletteTick { get; set; }
    /// <summary>roulette_point: RouletteGold, RouletteSilver, RouletteBronze.</summary>
    public int RouletteGold { get; set; }
    public int RouletteSilver { get; set; }
    public int RouletteBronze { get; set; }
    /// <summary>True once the points were read from the character variables (pc_reg_received, pc.cpp:2385-2390).</summary>
    public bool RoulettePointsLoaded { get; set; }
}
