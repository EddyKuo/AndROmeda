#include "game_api/query_params.hpp"

#include <algorithm>
#include <cmath>

namespace client::game_api {

namespace {

std::optional<std::int64_t> whole(const Json& value, std::int64_t most) {
    const double n = value.as_number(-1);
    return n >= 0 && n <= double(most) && n == std::floor(n) ? std::optional(std::int64_t(n)) : std::nullopt;
}

} // namespace

bool check_batch(const Json& list, const char* name, std::string& error) {
    if (!list.is_array() || list.as_array().empty()) error = std::string("InvalidParams: ") + name;
    else if (list.as_array().size() > max_batch) {
        error = std::string("InvalidParams: ") + name + " takes at most " + std::to_string(max_batch);
    }
    return error.empty();
}

std::optional<ro::GridPoint> cell_param(const Json& params, const char* name, std::string& error) {
    const auto& pair = params[name].as_array();
    if (pair.size() == 2) {
        const auto x = whole(pair[0], 65535), y = whole(pair[1], 65535);
        if (x && y) return ro::GridPoint{std::uint32_t(*x), std::uint32_t(*y)};
    }
    if (error.empty()) error = std::string("InvalidParams: ") + name + " must be [x, y]";
    return std::nullopt;
}

std::int64_t count_param(const Json& params, const char* name, std::int64_t fallback, std::int64_t most, std::string& error) {
    if (params[name].is_null()) return fallback;
    if (const auto value = whole(params[name], most)) return *value;
    if (error.empty()) error = std::string("InvalidParams: ") + name;
    return fallback;
}

Json quote_shop(const ShopQuoteView& shop, const Json& params, std::string& error) {
    if (!params["shopKey"].is_string() || !whole(params["revision"], 9007199254740991)) {
        error = "InvalidParams: shopKey and revision";
        return {};
    }
    if (!check_batch(params["items"], "items", error)) return {};
    if (shop.key.empty() || params["shopKey"].as_string() != shop.key ||
        std::uint64_t(params["revision"].as_number()) != shop.revision) {
        error = "StaleRevision: the shop has changed";
        return {};
    }
    if (shop.mode != "buy" && shop.mode != "sell") {
        error = "InvalidParams: the shop asks to buy or to sell first";
        return {};
    }
    const bool sell = shop.mode == "sell";
    std::int64_t zeny = 0, weight = 0;
    bool weight_known = true;
    std::vector<std::int64_t> taken(shop.rows.size());
    Json items{Json::Array{}};
    for (const auto& wanted : params["items"].as_array()) {
        const auto name = whole(wanted[sell ? "index" : "itemId"], 4294967295LL), amount = whole(wanted["amount"], 30000);
        if (!name || !amount || !*amount) {
            error = std::string("InvalidParams: items need ") + (sell ? "index" : "itemId") + " and amount";
            return {};
        }
        const auto row = std::ranges::find_if(shop.rows, [&](const ShopQuoteView::Row& r) {
            return (sell ? std::uint32_t(r.index) : r.item_id) == std::uint32_t(*name);
        });
        if (row == shop.rows.end()) {
            error = "InvalidParams: not in this shop: " + std::to_string(*name);
            return {};
        }
        auto& used = taken[std::size_t(row - shop.rows.begin())];
        used += *amount;
        if (sell && used > row->amount) {
            error = "InvalidParams: more than there are: " + std::to_string(*name);
            return {};
        }
        zeny += row->price * *amount;
        if (row->weight) weight += std::int64_t(*row->weight) * *amount;
        else weight_known = false;
        Json line(Json::Object{{"itemId", row->item_id}, {"amount", (long long)*amount}, {"price", (long long)row->price},
                               {"zeny", (long long)(row->price * *amount)}});
        if (sell) line.set("index", row->index);
        items.push(line);
    }
    return Json(Json::Object{{"shopKey", shop.key}, {"revision", (unsigned long long)shop.revision}, {"zeny", (long long)zeny},
                             {"weight", weight_known ? Json((long long)weight) : Json()}, {"items", items}});
}

} // namespace client::game_api
