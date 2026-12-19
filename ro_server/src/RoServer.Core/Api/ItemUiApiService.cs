// The ItemUi service of the Game API (IItemUiApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.ItemUi.cs:
// The ItemUi group of the Game API (GameApi/ItemUi.cs). Each window family is implemented in its own partial
// file (GameApiImpl.ItemUi.*.cs); the game rules live in Items/ (ItemEnchant, EnchantGrade, ItemReform, Laphine,
// Roulette, RandomOptions).
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ItemUiApiService : ApiServiceBase, IItemUiApi
{
    internal ItemUiApiService(GameApiFacade api) : base(api) { }
}
