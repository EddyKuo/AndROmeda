// game_api: reading the parameters of the query.* methods, and the sum of query.shop_quote (266 §8, §16).
// Every error text starts with a code of 266 §10. Pure logic.
#pragma once

#include "game_api/game_port.hpp"

#include "ro/gat.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

namespace client::game_api {

inline constexpr std::size_t max_batch = 128;
inline constexpr std::int64_t default_path_nodes = 4000, max_path_nodes = 20000; // about 1 and 5 ms

// An array of 1 to max_batch entries.
bool check_batch(const Json& list, const char* name, std::string& error);
// [x, y]. Leaves an error that is already there.
[[nodiscard]] std::optional<ro::GridPoint> cell_param(const Json& params, const char* name, std::string& error);
// A whole number from 0 to most; fallback when it is left out.
[[nodiscard]] std::int64_t count_param(const Json& params, const char* name, std::int64_t fallback, std::int64_t most,
                                       std::string& error);

struct ShopQuoteView {
    std::string key, mode; // key empty: no shop is open
    std::uint64_t revision = 0;
    struct Row {
        std::uint32_t item_id = 0;
        std::uint16_t index = 0;
        std::int64_t price = 0;
        int amount = 0; // selling: how many there are
        std::optional<int> weight;
    };
    std::vector<Row> rows;
};
// {shopKey, revision, items: [{itemId | index, amount}]} -> {shopKey, revision, zeny, weight, items: [{itemId,
// index?, amount, price, zeny}]}. Buying names items by itemId, selling by index. weight: what the bag gains
// or loses, null when one of them has no known weight.
[[nodiscard]] Json quote_shop(const ShopQuoteView& shop, const Json& params, std::string& error);

} // namespace client::game_api
