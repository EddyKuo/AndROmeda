// query.path, query.los, query.shop_quote and the checks of query parameters (ro_client/src/game_api:
// grid_query, query_params), and names (agent_catalog). An agent_catalog.tsv as the argument is looked into too.
#include "game_api/agent_catalog.hpp"
#include "game_api/grid_query.hpp"
#include "game_api/query_params.hpp"

#include <cstring>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}

// One letter a cell, the first line is the northern edge: '.' ground, '#' wall, '~' gap one can shoot over.
ro::GatMap map_of(const std::vector<std::string>& lines) {
    std::vector<std::byte> out;
    const auto bytes = [&](const void* p, std::size_t n) {
        const auto* b = static_cast<const std::byte*>(p);
        out.insert(out.end(), b, b + n);
    };
    const char magic[] = {'G', 'R', 'A', 'T', 1, 2};
    const auto width = std::uint32_t(lines[0].size()), height = std::uint32_t(lines.size());
    bytes(magic, sizeof magic);
    bytes(&width, 4);
    bytes(&height, 4);
    for (std::uint32_t y = 0; y < height; ++y) {
        for (const char c : lines[height - 1 - y]) {
            const float corners[4]{};
            bytes(corners, sizeof corners);
            const std::uint32_t type = c == '#' ? 1 : c == '~' ? 5 : 0;
            bytes(&type, 4);
        }
    }
    return ro::GatMap(out);
}

using client::game_api::Json;
Json json(const std::string& text) { return *Json::parse(text); }
} // namespace

int main(int argc, char** argv) {
    using namespace client::game_api;
    { // path
        const auto open = map_of(std::vector<std::string>(20, std::string(20, '.')));
        auto path = find_path(open, {1, 1}, {5, 3}, 1000);
        check(path.reachable && path.cells.size() == 5 && path.cost == 2 * 14 + 2 * 10, "straight and diagonal steps");
        check(path.cells.front() == ro::GridPoint{1, 1} && path.cells.back() == ro::GridPoint{5, 3}, "both ends");
        path = find_path(open, {1, 1}, {1, 1}, 1000);
        check(path.reachable && path.cells.size() == 1 && path.cost == 0, "already there");
        path = find_path(open, {1, 1}, {18, 18}, 5);
        check(!path.reachable && path.budget_exceeded, "the limit is not 'unreachable'");
        check(!find_path(open, {1, 1}, {20, 1}, 1000).reachable, "outside the map");
        const auto wall = map_of({"..#..", "..#..", "....."});
        path = find_path(wall, {1, 2}, {3, 2}, 1000);
        check(path.reachable && path.cost == 60, "around a corner without cutting it");
        check(path.cells == wall.find_path({1, 2}, {3, 2}) || path.cells.size() == wall.find_path({1, 2}, {3, 2}).size(),
              "as long as the client's own path");
        const auto shut = map_of({"..#..", "..#.."});
        check(!find_path(shut, {0, 0}, {4, 0}, 1000).reachable && !find_path(shut, {0, 0}, {4, 0}, 1000).budget_exceeded,
              "a wall right across");
        check(!find_path(shut, {0, 0}, {2, 0}, 1000).reachable, "a wall as the goal");
        const std::vector<GridBlock> warp{{{10, 10}, 2}};
        path = find_path(open, {5, 10}, {15, 10}, 5000, warp);
        bool inside = false;
        for (const auto cell : path.cells) inside = inside || (cell.x >= 8 && cell.x <= 12 && cell.y >= 8 && cell.y <= 12);
        check(path.reachable && !inside && path.cells.size() > 10, "round a warp");
        check(find_path(open, {5, 10}, {10, 10}, 5000, warp).cells.size() == 6, "into a warp when that is the goal");
        check(find_path(open, {9, 10}, {15, 10}, 5000, warp).reachable, "out of a warp");
    }
    { // line of sight
        const auto map = map_of({".....", "..#..", ".~~~.", "....."});
        check(line_clear(map, {0, 0}, {4, 0}) && line_clear(map, {4, 0}, {0, 0}), "open ground");
        check(!line_clear(map, {0, 2}, {4, 2}) && !line_clear(map, {4, 2}, {0, 2}), "a wall, from both sides");
        check(line_clear(map, {0, 1}, {4, 1}), "over a gap");
        check(line_clear(map, {1, 2}, {2, 2}) && line_clear(map, {3, 3}, {3, 3}), "the ends are not looked at");
        check(!line_clear(map, {0, 0}, {9, 0}), "outside the map");
        check(!line_clear(map, {0, 3}, {4, 1}) && !line_clear(map, {4, 1}, {0, 3}), "a slope through the wall");
    }
    { // parameters
        std::string error;
        check(cell_param(json(R"({"from":[3,4]})"), "from", error) == ro::GridPoint{3, 4} && error.empty(), "a cell");
        for (const char* bad : {R"({})", R"({"from":[3]})", R"({"from":[-1,2]})", R"({"from":[1.5,2]})", R"({"from":["a",2]})"}) {
            error.clear();
            check(!cell_param(json(bad), "from", error) && error.starts_with("InvalidParams"), bad);
        }
        error.clear();
        check(count_param(json("{}"), "maxNodes", 9, 20, error) == 9 && error.empty(), "left out: the default");
        check(count_param(json(R"({"maxNodes":20})"), "maxNodes", 9, 20, error) == 20 && error.empty(), "the most");
        (void)count_param(json(R"({"maxNodes":21})"), "maxNodes", 9, 20, error);
        check(error.starts_with("InvalidParams"), "too many");
        error.clear();
        check(!check_batch(json("[]"), "ids", error) && error.starts_with("InvalidParams"), "an empty batch");
        error.clear();
        check(!check_batch(Json(Json::Array(129)), "ids", error), "a batch of 129");
        error.clear();
        check(check_batch(Json(Json::Array(128)), "ids", error), "a batch of 128");
    }
    { // quotes
        ShopQuoteView shop{"9:1", "buy", 4, {{501, 0, 45, 0, 70}, {909, 0, 3, 0, std::nullopt}}};
        std::string error;
        auto quote = quote_shop(shop, json(R"({"shopKey":"9:1","revision":4,"items":[{"itemId":501,"amount":10}]})"), error);
        check(error.empty() && quote["zeny"].as_number() == 450 && quote["weight"].as_number() == 700, "ten potions");
        quote = quote_shop(shop, json(R"({"shopKey":"9:1","revision":4,"items":[{"itemId":909,"amount":1}]})"), error);
        check(quote["zeny"].as_number() == 3 && quote["weight"].is_null(), "an unknown weight is null");
        const auto fails = [&](const char* params, const char* code) {
            error.clear();
            const auto answer = quote_shop(shop, json(params), error);
            return answer.is_null() && error.starts_with(code);
        };
        check(fails(R"({"shopKey":"9:1","revision":3,"items":[{"itemId":501,"amount":1}]})", "StaleRevision"), "an old revision");
        check(fails(R"({"shopKey":"8:1","revision":4,"items":[{"itemId":501,"amount":1}]})", "StaleRevision"), "another shop");
        check(fails(R"({"shopKey":"9:1","revision":4,"items":[{"itemId":77,"amount":1}]})", "InvalidParams"), "not sold here");
        check(fails(R"({"shopKey":"9:1","revision":4,"items":[{"itemId":501,"amount":0}]})", "InvalidParams"), "none of it");
        check(fails(R"({"revision":4,"items":[]})", "InvalidParams"), "no key");
        shop.mode = "sell";
        shop.rows = {{501, 3, 20, 5, 70}};
        error.clear();
        quote = quote_shop(shop, json(R"({"shopKey":"9:1","revision":4,"items":[{"index":3,"amount":5}]})"), error);
        check(error.empty() && quote["zeny"].as_number() == 100, "selling by slot");
        check(fails(R"({"shopKey":"9:1","revision":4,"items":[{"index":3,"amount":3},{"index":3,"amount":3}]})", "InvalidParams"),
              "more than there are, in two lines");
        shop.mode = "choose";
        check(fails(R"({"shopKey":"9:1","revision":4,"items":[{"itemId":501,"amount":1}]})", "InvalidParams"), "nothing chosen yet");
        shop.key.clear();
        check(fails(R"({"shopKey":"","revision":4,"items":[{"itemId":501,"amount":1}]})", "StaleRevision"), "no shop open");
    }
    { // names
        AgentCatalog none;
        check(none.resolve("item", 501)["status"].as_string() == "unsupported" && none.version() == "none", "no table");
        std::istringstream in("# comment\nversion\tabc\n"
                              "item\t501\tRed_Potion\t紅色藥水\thealing\t70\t0\t10\n"
                              "item\t1201\tKnife\t短劍\tequipment\t400\t3\t50\nitem\t1202\tKnife_\t短劍\tequipment\t400\t4\t0\n"
                              "mob\t1002\tPORING\t波利\t1\t3\t1\t1\t1\t0\nmob\t1062\tSANTA\t波利\t3\t3\t1\t1\t1\t1\n"
                              "skill\t46\tAC_DOUBLE\t二連矢\tenemy\t10\t-9\t0\t0\t0\nskill\t254\tCR_GRANDCROSS\t聖十字審判\t?\t10\t9\t?\t0\t0,1\n"
                              "status\t12\tEFST_INC_AGI\t加速術\nstatus\t12\tEFST_INC_AGI\t純白百合花\n"
                              "map\tprontera\t普隆德拉\npetfood\t1002\t531\nhomfood\t6001\t537\nunit\t131\t70\nnonsense\t1\n");
        AgentCatalog c;
        check(c.read(in) == 13 && c.version() == "abc", "rows");
        const auto status = [&](const char* domain, const Json& query) { return c.resolve(domain, query)["status"].as_string(); };
        check(c.resolve("item", 501)["id"].as_number() == 501 && status("item", 502) == "not_found", "by ID");
        check(c.resolve("item", 501)["name"].as_string() == "紅色藥水" && c.resolve("status", 12)["name"].as_string() == "加速術" &&
                  !c.resolve("item", 502).has("name"),
              "a number comes back with its name");
        check(c.resolve("item", "ｒｅｄ＿potion")["id"].as_number() == 501, "full width and case make no difference");
        check(c.resolve("item", " 紅色 藥水　")["id"].as_number() == 501, "neither do spaces");
        const auto knives = c.resolve("item", "短劍");
        check(knives["status"].as_string() == "ambiguous" && knives["ids"].as_array().size() == 2 &&
                  knives["candidates"].as_array()[0].as_string() == "\"短劍 [3] #1201\"（Knife）", "two items of one name");
        check(c.resolve("item", "短劍 [4]")["id"].as_number() == 1202 && status("item", "短劍[2]") == "not_found", "told apart by slots");
        check(c.resolve("monster", "波利")["ids"].as_array().size() == 2, "every monster of a name");
        check(c.resolve("skill", "ac_double")["id"].as_number() == 46, "a skill nobody has learned resolves");
        check(c.resolve("status", "純白百合花")["id"].as_number() == 12 && c.status_name(12) == "加速術", "a status by either name");
        check(c.resolve("map", "普隆德拉")["id"].as_string() == "prontera", "a map's key");
        check(status("skill", "") == "not_found" && status("guild", "x") == "unsupported", "nothing, and no such domain");
        check(status("item", 501.5) == "not_found" && status("item", -1) == "not_found", "not an ID");
        const auto poring = c.row("monster", 1002);
        check(poring["race"].as_string() == "plant" && poring["element"].as_string() == "water" &&
                  poring["size"].as_string() == "medium" && !poring["boss"].as_bool(true), "a monster's row");
        check(c.row("skill", 254)["target"].is_null() && c.row("item", 9).is_null(), "unknown is null");
        check(c.skill(254)->hp_cost.empty() && c.skill(254)->splash.size() == 2, "a cost the table does not know");
        check(c.pet_food(1002) == 531u && !c.pet_food(1) && c.homunculus_food(6001) == 537u && c.unit_skill(131) == 70u, "food, units");
        check(fold_name("ＡＢ－c d") == "ab-cd", "fold");
    }
    if (argc > 1) {
        AgentCatalog c;
        if (!c.load(argv[1])) {
            std::cout << argv[1] << ": not there, skipped\n";
        } else {
            check(c.resolve("item", "Red_Potion")["id"].as_number() == 501, "the real table's red potion");
            check(c.resolve("monster", 1002)["status"].as_string() == "resolved", "the real table's Poring");
            check(c.resolve("map", "prontera")["id"].as_string() == "prontera", "the real table's Prontera");
            check(c.skill(89) && c.skill(89)->splash == std::vector<int>{5}, "Storm Gust reaches as far as its ground unit");
        }
    }
    if (!failures) std::cout << "game_api_query_test: ok\n";
    return failures ? 1 : 0;
}
