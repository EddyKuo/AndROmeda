#include "game_api/snapshot_internal.hpp"

#include "game_api/grid_query.hpp"
#include "game_api/query_params.hpp"
#include "skills/skill_reach.hpp"
#include "ui/minimap_npcs.hpp"
#include "windows/world_info_db.hpp"

#include <algorithm>
#include <utility>

namespace client::game_api {

namespace {

// inference: rathena's warps reach one or two cells around their centre (npc scripts "warp ... 1,1"); a step in
// there changes the map.
constexpr int warp_reach = 2;

Json cell_json(ro::GridPoint cell) { return Json(Json::Array{Json(cell.x), Json(cell.y)}); }

} // namespace

Json SnapshotReader::Impl::resolve_name(const Json& params, std::string& error) const {
    if (!check_batch(params["requests"], "requests", error)) return {};
    Json results{Json::Array{}};
    for (const auto& request : params["requests"].as_array()) {
        const auto& query = request["query"];
        if (!request["key"].is_string() || !request["domain"].is_string() || (!query.is_string() && !query.is_number())) {
            error = "InvalidParams: requests need key, domain and query";
            return {};
        }
        results.push(r.facts_.resolve(request["domain"].as_string(), query).set("key", request["key"]));
    }
    return Json(Json::Object{{"catalogVersion", r.facts_.version()}, {"results", results}});
}

Json SnapshotReader::Impl::catalog(const Json& params, std::string& error) const {
    const auto& domain = params["domain"].as_string();
    if (!AgentCatalog::known_domain(domain)) {
        error = "InvalidParams: domain";
        return {};
    }
    if (!check_batch(params["ids"], "ids", error)) return {};
    if (!r.facts_.loaded()) {
        error = "Unsupported: agent_catalog.tsv is not installed";
        return {};
    }
    Json rows{Json::Array{}};
    for (const auto& id : params["ids"].as_array()) {
        if (auto row = r.facts_.row(domain, id); !row.is_null()) rows.push(std::move(row)); // unknown ones are left out
    }
    return Json(Json::Object{{"catalogVersion", r.facts_.version()}, {"rows", rows}});
}

Json SnapshotReader::Impl::path(const Json& params, std::string& error) const {
    const auto from = cell_param(params, "from", error), to = cell_param(params, "to", error);
    const auto max_nodes = count_param(params, "maxNodes", default_path_nodes, max_path_nodes, error);
    if (!error.empty()) return {};
    if (!params["avoidWarps"].is_null() && !params["avoidWarps"].is_bool()) {
        error = "InvalidParams: avoidWarps";
        return {};
    }
    const auto* map = in_map() ? gat() : nullptr;
    if (!map) {
        error = "StaleEpoch: no map is loaded";
        return {};
    }
    std::vector<GridBlock> avoid;
    if (params["avoidWarps"].as_bool()) {
        const auto here = map_name();
        for (const auto& [id, actor] : online().actors()) { // those in sight
            if (actor.info.look.job == 45) avoid.push_back({actor.motion.cell, warp_reach});
        }
        if (const auto* known = r.ctx_.map_npcs ? r.ctx_.map_npcs->map(here) : nullptr) {
            for (const auto& warp : known->warps) avoid.push_back({{warp.x, warp.y}, warp_reach});
        }
        if (const auto* info = r.ctx_.world_info) {
            const auto [first, last] = info->links_by_map.equal_range(here);
            for (auto it = first; it != last; ++it) {
                const auto& link = info->links[it->second];
                if (link.type == 200 && link.x > 0 && link.y > 0) {
                    avoid.push_back({{std::uint32_t(link.x), std::uint32_t(link.y)}, warp_reach});
                }
            }
        }
        std::ranges::sort(avoid, [](const GridBlock& a, const GridBlock& b) {
            return a.at.x != b.at.x ? a.at.x < b.at.x : a.at.y < b.at.y;
        });
        const auto same = std::ranges::unique(avoid, [](const GridBlock& a, const GridBlock& b) { return a.at == b.at; });
        avoid.erase(same.begin(), same.end());
    }
    const auto found = find_path(*map, *from, *to, max_nodes, avoid);
    if (found.budget_exceeded) {
        error = "BudgetExceeded: maxNodes";
        return {};
    }
    Json cells{Json::Array{}};
    for (const auto cell : found.cells) cells.push(cell_json(cell));
    return Json(Json::Object{{"reachable", found.reachable}, {"cells", cells},
                             {"cost", found.reachable ? Json((unsigned long long)found.cost) : Json()}});
}

Json SnapshotReader::Impl::los(const Json& params, std::string& error) const {
    const auto from = cell_param(params, "from", error), to = cell_param(params, "to", error);
    const auto range = count_param(params, "range", 0, 100, error);
    if (!error.empty()) return {};
    const auto* map = in_map() ? gat() : nullptr;
    if (!map) {
        error = "StaleEpoch: no map is loaded";
        return {};
    }
    return Json(Json::Object{
        {"clear", line_clear(*map, *from, *to)},
        {"inRange", params["range"].is_null() ? Json() : Json(skill_reach::in_range(*from, *to, int(range)))}});
}

Json SnapshotReader::Impl::route(const Json& params, std::string& error) const {
    const auto map = plain_map(params["map"].as_string());
    const auto x = count_param(params, "x", 0, 10000, error), y = count_param(params, "y", 0, 10000, error);
    const auto max_zeny = count_param(params, "maxZeny", 0, 2147483647, error);
    if (map.empty() && error.empty()) error = "InvalidParams: map";
    if (!error.empty()) return {};
    const auto* db = r.ctx_.world_info;
    if (!db || !db->loaded()) {
        error = "Unsupported: no map links are installed";
        return {};
    }
    if (!in_map() || !r.ctx_.hero) {
        error = "StaleEpoch: no map is loaded";
        return {};
    }
    // The player's own route stays as it is: this one is planned aside, with the links GPS can drive.
    Navigator navi;
    if (r.ctx_.navigator) navi.gat_of = r.ctx_.navigator->gat_of;
    const bool pays = max_zeny > 0;
    navi.allow = [pays](const WorldInfoDb::Link& link) { return link.type == 200 || (pays && Gps::usable_link(link)); };
    Json steps{Json::Array{}};
    const bool reachable = navi.start(*db, map_name(), r.ctx_.hero->cell, map, int(x), int(y), pays, map);
    bool service = false;
    for (const auto& step : navi.steps()) {
        const bool paid = step.type > 200;
        service = service || paid;
        steps.push(Json(Json::Object{{"map", step.map}, {"x", step.x}, {"y", step.y},
                                     {"toMap", step.to_map.empty() ? Json() : Json(step.to_map)},
                                     {"kind", paid ? "service" : step.type == 200 ? "portal" : "goal"},
                                     {"label", step.label.empty() ? Json() : Json(step.label)}}));
    }
    // What a service asks is only in its NPC's menu.
    const auto walk = reachable ? navi.cells_left(*db, r.ctx_.hero->cell) : std::nullopt;
    return Json(Json::Object{{"reachable", reachable}, {"legs", int(navi.steps().size())},
                             {"cells", walk ? Json(walk->all) : Json()},
                             {"zeny", reachable && !service ? Json(0) : Json()}, {"steps", steps}});
}

Json SnapshotReader::Impl::shop_quote(const Json& params, std::string& error) const {
    ShopQuoteView view;
    view.key = r.shop_.key();
    view.revision = r.shop_.revision();
    view.mode = r.shop_.view().mode;
    for (const auto& row : r.shop_.view().rows) {
        const auto* facts = r.facts_.item(row.item_id);
        view.rows.push_back({row.item_id, row.index, row.price, row.amount, facts ? std::optional(facts->weight) : std::nullopt});
    }
    return quote_shop(view, params, error);
}

} // namespace client::game_api
