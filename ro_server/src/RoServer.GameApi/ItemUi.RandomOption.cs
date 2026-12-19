// ItemUi operations for random options on items (item_randomopt_db.yml, item_randomopt_group.yml): rathena
// getequiprandomoption, setrandomoption and randomoptgroup (src/map/script.cpp:24867, 24916, 27020), and applying a
// group to an item the way Laphine upgrade and reform do (s_random_opt_group::apply).
namespace RoServer.GameApi;

/// <summary>One random option slot of an item (struct s_item_randomoption): Id 0 is an empty slot.</summary>
public sealed record RandomOptionValue(int Id, int Value, int Param);

/// <summary>Random options on items (MAX_ITEM_RDM_OPT = 5 slots).</summary>
public interface IRandomOptionApi
{
    /// <summary>
    /// getequiprandomoption: the five option slots (empty ones as Id 0) of the item the subject wears at
    /// <paramref name="equipSlot"/> (EQI_*). InvalidArgument for a slot outside EQI_*, NotFound when nothing is worn there.
    /// </summary>
    ApiResult<IReadOnlyList<RandomOptionValue>> GetEquipOptions(CallContext ctx, int equipSlot);

    /// <summary>
    /// setrandomoption: puts <paramref name="option"/> into slot <paramref name="index"/> (0..4) of the item worn at
    /// <paramref name="equipSlot"/>; the item is taken off, sent again and put back on, so the status is recalculated.
    /// NotFound for an option id that is not in item_randomopt_db or when nothing is worn there; InvalidArgument for an
    /// index outside 0..4.
    /// </summary>
    ApiResult SetEquipOption(CallContext ctx, int equipSlot, int index, RandomOptionValue option);

    /// <summary>randomoptgroup: rolls group <paramref name="groupId"/> on an empty item; the five slots. NotFound for an unknown group.</summary>
    ApiResult<IReadOnlyList<RandomOptionValue>> RollGroup(CallContext ctx, int groupId);

    /// <summary>
    /// s_random_opt_group::apply on the subject's inventory item at server index <paramref name="inventoryIndex"/>: its
    /// options are replaced and the item is sent again (re-worn when equipped). Value = the five slots.
    /// NotFound for an unknown group or index.
    /// </summary>
    ApiResult<IReadOnlyList<RandomOptionValue>> ApplyGroup(CallContext ctx, int inventoryIndex, int groupId);
}
