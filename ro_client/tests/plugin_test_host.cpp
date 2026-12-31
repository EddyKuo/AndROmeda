// The real plugin host and its socket over a small made-up game, for testing a plugin program without the client.
// See usage(). Not installed, not registered with CTest.
#include "plugin_fakes.hpp"

#include <atomic>
#include <chrono>
#include <cmath>
#include <filesystem>
#include <fstream>
#include <mutex>
#include <sstream>
#include <thread>

using namespace fakes;
namespace fs = std::filesystem;

namespace {

int usage() {
    std::cerr << "ro_plugin_test_host <connection file> [options]\n"
                 "  Writes {port,token,instanceId,pluginId,clientVersion,assetVersion} to the file, again with a new\n"
                 "  token after each connection. Prints one JSON object per line: ready, state, started, login.\n"
                 "  --plugin ID       default ro-agent\n"
                 "  --allow-active    observe -> active needs no answer; otherwise send \"confirm\" or \"refuse\"\n"
                 "  --deny NAME       a permission the plugin does not get (repeatable)\n"
                 "  --login           start at the login screen\n"
                 "  --storage DIR     configDir, stateDir and dataDir of the handshake\n"
                 "  --seconds N       ends by itself, default 120\n"
                 "Commands on standard input: confirm, refuse, takeover, emergency, pause, start, stop, grant NAME,\n"
                 "revoke NAME, map, session, die, hurt N, silent (the next action gets no answer), refuse-next REASON,\n"
                 "say /COMMAND, key TEXT, control PANEL ID REVISION VALUE, asked PARTY (somebody asks us to join),\n"
                 "craft (the list of Arrow Crafting opens), smith (the refining window opens), break (the next try\n"
                 "ends so), trader (a barter shop opens), unheard (the next action happens, its answer is lost), quit\n"
                 "In the made-up game only \"Mate\" joins a party; nobody else is online.\n";
    return 2;
}

void print(const Json& line) { std::cout << line.dump() << std::endl; }

// prontera with a player at 100,100, three porings, an NPC with a shop, a bag. Everything answers after a moment.
struct World : Game {
    struct Mob {
        std::string key;
        int x, y, hp = 60;
    };
    struct Item {
        int id;
        std::string name, category;
        int amount, weight;
        int refine = 0, slots = 0;
        std::vector<int> cards = {};
    };
    struct Open {
        api::Action action;
        double due;
        bool silent;
        bool done = false;
    };
    std::vector<Mob> mobs{{"501:1", 103, 101}, {"502:2", 96, 104}, {"503:3", 108, 95}};
    std::map<int, Item> items{{2, {501, "Red Potion", "healing", 20, 7}}, {3, {909, "Jellopy", "material", 5, 1}}, {4, {601, "Fly Wing", "usable", 10, 5}}};
    std::map<std::string, std::pair<int, int>> dropped; // key -> cell
    std::map<std::string, Open> open;
    double now = 0;
    int x = 100, y = 100, hp = 240, next_unit = 4, stats_points = 5;
    bool sitting = false, silent = false, shop = false;
    std::string town = "prontera", refuse, target, scene = "map";
    int shop_revision = 1;
    std::string party, asked_by; // the party we are in, the one that asks us
    bool leads = false, mate = false, evenly = false;
    bool making = false; // the list of Arrow Crafting is open: of Red Blood
    bool smith = false, breaks = false, unheard = false, trader = false;
    int in_smith = 0, lists = 0; // the thing in the refining window, and how many lists of materials there were

    World() {
        section_names = {"session", "login", "self", "status", "units", "ground_items", "bag", "skills", "party", "party_info", "shop", "nav", "refine"};
        action_names = {"move_to", "set_sitting", "attack", "stop_attack", "cast_unit", "use_item", "make", "make_cancel", "pick_up", "respawn", "navigate", "cancel_navigation", "shop_open", "shop_buy", "shop_close", "allocate_stat", "party_create", "party_share", "party_invite", "party_answer", "refine_put", "refine_do", "refine_close", "card_insert", "barter_buy"};
        cancel_works = false;
        write();
    }
    void write() {
        const bool here = scene == "map";
        Json s;
        s.set("scene", scene).set("connected", here).set("ready", here).set("map", here ? Json(town) : Json()).set("blockingWindow", shop || trader ? Json("shop") : smith ? Json("refine") : making ? Json("make_list") : Json()).set("gmFrozen", false);
        s.set("makeList", making ? J(R"({"kind":"arrow","items":[990]})") : Json());
        data["session"] = {false, s, {}};
        if (!here) {
            value("login", scene == "login" ? R"({"stage":"login","servers":[],"slots":[],"error":null,"pinAction":null})"
                                            : R"({"stage":"chars","servers":[],"slots":[{"slot":0,"name":"Eva","jobId":0,"baseLevel":12,"jobLevel":8,"map":"prontera"}],"maxSlots":9,"error":null,"pinAction":null})");
            data["session"].value.set("scene", "login");
            for (const char* name : {"self", "status", "units", "ground_items", "bag", "skills", "party", "party_info", "shop", "nav", "refine"}) data.erase(name);
            return;
        }
        data.erase("login");
        Json self = J(R"({"key":"1:0","name":"Eva","jobId":0,"jobName":"Novice","baseLevel":12,"jobLevel":8,"baseExp":100,"baseExpNext":1000,"jobExp":10,"jobExpNext":100,"maxHp":300,"sp":40,"maxSp":50,
                          "maxWeight":24000,"moving":false,"casting":false,"sex":"male","castSkill":null,"castEndsAtMs":null,"spirits":0,"mounts":[],"weaponBroken":false,"ammoItemId":0,"attackRange":1,"skillPoints":0,"globalReadyAtMs":null})");
        int weight = 0;
        for (const auto& [i, item] : items) weight += item.amount * item.weight;
        self.set("hp", hp).set("x", x).set("y", y).set("map", town).set("alive", hp > 0).set("sitting", sitting).set("weight", weight).set("zeny", double(money));
        self.set("statusPoints", stats_points).set("attackTarget", target.empty() ? Json() : Json(target));
        data["self"] = {false, self, {}};
        keyed("status", {});
        auto units = J(R"({"kind":"npc","classId":83,"name":"Tool Dealer","x":105,"y":100})");
        api::Section all{true, Json(), {}};
        all.records["900:0"] = units;
        for (const auto& mob : mobs) {
            Json u = J(R"({"kind":"monster","own":false,"classId":1002,"name":"Poring","maxHp":60,"alive":true,"casting":false,"element":"water","race":"plant","size":"medium","level":1,"boss":false,"statuses":[],"attackingUs":null,"engagedByOthers":null})");
            u.set("x", mob.x).set("y", mob.y).set("toX", mob.x).set("toY", mob.y).set("hp", mob.hp);
            all.records[mob.key] = u;
        }
        data["units"] = all;
        api::Section ground{true, Json(), {}};
        for (const auto& [key, cell] : dropped) {
            Json g = J(R"({"itemId":909,"name":"Jellopy","amount":1,"category":"material","unitWeight":1,"ours":true})");
            ground.records[key] = g.set("x", cell.first).set("y", cell.second);
        }
        data["ground_items"] = ground;
        api::Section bag{true, Json(), {}};
        for (const auto& [i, item] : items) {
            Json r = J(R"({"equipped":false,"equipSlots":0,"wearSlots":0,"identified":true,"damaged":false,"refine":0,"grade":0,"cards":[],"options":0,"bound":false,"favorite":false,"expiresAt":null,"slots":0,"readyAtMs":null})");
            r.set("index", i).set("itemId", item.id).set("name", item.name).set("category", item.category).set("amount", item.amount).set("unitWeight", item.weight);
            Json::Array cards(item.cards.begin(), item.cards.end());
            r.set("refine", item.refine).set("slots", item.slots).set("cards", std::move(cards));
            bag.records[std::to_string(i)] = r.set("fingerprint", print_of(i));
        }
        data["bag"] = bag;
        keyed("skills", {{"1", R"({"skillId":1,"aegis":"NV_BASIC","name":"Basic Skill","level":9,"maxLevel":9,"target":"passive","spCost":0,"rangeCells":0,"splashCells":0,"castMs":0,"readyAtMs":null,"upgradable":false})"}, {"5", R"({"skillId":5,"aegis":"SM_BASH","name":"Bash","level":5,"maxLevel":10,"target":"enemy","spCost":8,"rangeCells":1,"splashCells":0,"castMs":0,"readyAtMs":null,"upgradable":false})"}});
        api::Section members{true, Json(), {}};
        const auto member = [&](const char* id, const char* name, bool self, bool leader) {
            Json m = J(R"({"jobId":0,"level":12,"x":null,"y":null,"hp":null,"maxHp":null,"online":true,"alive":true,"unitKey":null})");
            members.records[id] = m.set("name", name).set("map", town).set("leader", leader).set("self", self);
        };
        if (!party.empty()) member("1", "Eva", true, leads);
        if (!party.empty() && mate) member("2", "Mate", false, !leads);
        data["party"] = members;
        Json info = J(R"({"name":null,"exp":null,"items":null,"invitation":null})");
        if (!party.empty()) info.set("name", party).set("exp", evenly ? "even" : "each");
        if (!asked_by.empty()) info.set("invitation", object({{"party", asked_by}, {"from", Json()}}));
        data["party_info"] = {false, info, {}};
        Json counter = J(R"({"open":false})");
        if (shop) counter = J(R"({"open":true,"shopKey":"900:0","mode":"buy","rows":[{"itemId":501,"name":"Red Potion","price":10,"stock":null}],"sellRows":[]})").set("revision", shop_revision);
        if (trader) counter = J(R"({"open":true,"shopKey":"901:0","mode":"barter","sellRows":[],"rows":[
            {"row":0,"itemId":984,"name":"Oridecon","price":0,"stock":null,"unitWeight":20,"refine":0,"cost":[{"itemId":756,"name":"Rough Oridecon","amount":5,"refine":0}]},
            {"row":3,"itemId":1010,"name":"Phracon","price":200,"stock":9,"unitWeight":20,"refine":0,"cost":[]}]})").set("revision", shop_revision);
        data["shop"] = {false, counter, {}};
        Json window = J(R"({"open":false,"index":null,"itemId":null,"cannotRefine":false,"materials":[],"blessing":0})");
        window.set("open", smith).set("revision", lists);
        if (smith && items.contains(in_smith)) {
            window.set("index", in_smith).set("itemId", items[in_smith].id);
            window.set("materials", J(R"([{"itemId":984,"name":"Oridecon","chance":60,"zeny":2000}])"));
        }
        data["refine"] = {false, window, {}};
        value("nav", R"({"active":false})");
    }
    std::string print_of(int index) const {
        const auto& item = items.at(index);
        return "i" + std::to_string(index) + "-" + std::to_string(item.id) + (item.refine ? "+" + std::to_string(item.refine) : "") + std::string(item.cards.size(), 'c');
    }
    int amount_of(int id) const {
        int n = 0;
        for (const auto& [i, item] : items) n += item.id == id ? item.amount : 0;
        return n;
    }
    void pay(std::int64_t zeny, api::Polled& out) {
        money -= zeny;
        if (zeny) tell("ZenyChanged", "", object({{"delta", -double(zeny)}}));
        out.result = object({{"spent", double(zeny)}});
    }
    static Json object(std::initializer_list<std::pair<const char*, Json>> list) {
        Json out{Json::Object{}};
        for (const auto& [k, v] : list) out.set(k, v);
        return out;
    }
    void tell(const std::string& type, const std::string& key, const Json& detail) { events.push_back({type, key, detail, now}); }
    void lose(const std::string& key, const char* why) { tell("UnitLost", key, object({{"reason", why}})); }
    void change(int index, int by) {
        auto& item = items[index];
        item.amount += by;
        tell("BagChanged", "", object({{"itemId", item.id}, {"delta", by}, {"left", item.amount}}));
        if (item.amount <= 0) items.erase(index);
    }
    void enter(const std::string& where) {
        town = where;
        x = y = 50;
        target.clear();
        shop = trader = smith = false;
        dropped.clear();
        for (auto& mob : mobs) mob.key = std::to_string(500 + next_unit) + ":" + std::to_string(next_unit), ++next_unit;
        ++map;
    }

    api::Started check(const api::Action& a) override {
        const auto no = [](const char* why) { return api::Started{api::Verdict::refused, why}; };
        if (scene != "map") return no("Disconnected");
        if (!refuse.empty()) return {api::Verdict::refused, refuse};
        if (a.kind == "respawn") return hp > 0 ? no("NotDead") : api::Started{api::Verdict::dispatched, ""};
        if (hp <= 0) return no("Dead");
        if (a.kind == "attack" || a.kind == "cast_unit") {
            const auto& key = a.args["target"].as_string();
            if (std::none_of(mobs.begin(), mobs.end(), [&](const Mob& m) { return m.key == key; })) return no("TargetLost");
            if (a.kind == "cast_unit" && a.args["skillId"].as_number() != 5) return no("NotLearned");
        }
        if (a.kind == "use_item" || a.kind == "refine_put" || a.kind == "refine_do" || a.kind == "card_insert") {
            const auto it = items.find(int(a.args["index"].as_number()));
            if (it == items.end() || a.args["fingerprint"].as_string() != print_of(it->first)) return no("StaleFingerprint");
        }
        if (a.kind.starts_with("refine_") && !smith) return a.kind == "refine_close" ? api::Started{api::Verdict::no_op, ""} : no("NotReady: no refining window is open");
        if (a.kind == "refine_close") return {api::Verdict::done, ""};
        if (a.kind == "refine_do" && in_smith != int(a.args["index"].as_number())) return no("StaleStep: another thing lies in the window");
        if (a.kind == "refine_do" && !amount_of(984)) return no("MissingItem: item 984");
        if (a.kind == "card_insert") {
            const auto& gear = items.at(int(a.args["index"].as_number()));
            if (!items.contains(int(a.args["cardIndex"].as_number()))) return no("StaleFingerprint: the card");
            if (int(gear.cards.size()) >= gear.slots) return no("InvalidTarget: no free slot");
        }
        if (a.kind == "barter_buy") {
            if (!trader) return no("StaleStep: another shop, or none");
            for (const auto& row : a.args["rows"].as_array())
                if (row["row"].as_number() == 0 && amount_of(756) < 5 * row["amount"].as_number()) return no("MissingItem: item 756");
        }
        if (a.kind == "make" && !making) return no("NotReady");
        if (a.kind == "make" && a.args["item"].as_number() != 990) return no("StaleStep");
        if (a.kind == "make_cancel") return {making ? api::Verdict::done : api::Verdict::no_op, ""};
        if (a.kind == "pick_up" && !dropped.contains(a.args["key"].as_string())) return no("TargetLost");
        if (a.kind == "party_create" && !party.empty()) return no("InParty");
        if (a.kind == "party_share" || a.kind == "party_invite") {
            if (party.empty()) return no("NotInParty");
            if (!leads) return no("NotPartyLeader");
        }
        if (a.kind == "party_answer" && a.args["party"].as_string() != asked_by) return no("StaleStep");
        if (a.kind == "set_sitting" && a.args["sitting"].as_bool() == sitting) return {api::Verdict::no_op, ""};
        if (a.kind == "shop_buy" && (!shop || a.args["revision"].as_number() != shop_revision)) return no("StaleRevision");
        if (a.kind == "stop_attack" || a.kind == "cancel_navigation" || a.kind == "shop_close") return {api::Verdict::done, ""};
        return {api::Verdict::dispatched, ""};
    }
    api::Started start(const api::Action& a) override {
        const auto out = check(a);
        print(object({{"started", a.kind}, {"ticketId", a.ticket_id}, {"args", a.args}, {"refused", out.reason}}));
        refuse.clear();
        if (out.verdict == api::Verdict::done) {
            if (a.kind == "stop_attack") target.clear();
            if (a.kind == "shop_close") shop = trader = false;
            if (a.kind == "refine_close") smith = false;
            if (a.kind == "make_cancel") making = false;
        }
        if (out.verdict == api::Verdict::dispatched) {
            double takes = 120;
            if (a.kind == "move_to") takes = 150 * std::max({1.0, std::abs(a.args["x"].as_number() - x), std::abs(a.args["y"].as_number() - y)});
            open[a.ticket_id] = {a, now + std::min(takes, 5000.0), std::exchange(silent, false)};
        }
        write();
        return out;
    }
    api::Polled poll(const api::Action& a) override {
        const auto it = open.find(a.ticket_id);
        if (it == open.end()) return {api::Progress::unknown, "", Json()};
        if (it->second.silent || now < it->second.due) return {};
        api::Polled out{api::Progress::confirmed, "", Json()};
        if (std::exchange(unheard, false)) {
            it->second.silent = true;
            finish(a, out);
            return write(), api::Polled{};
        }
        const auto again = check(a); // the target may be gone by now
        if (a.kind != "set_sitting" && again.verdict == api::Verdict::refused) out = {api::Progress::rejected, again.reason, Json()};
        else if (a.kind == "party_invite" && a.args["name"].as_string() != "Mate") out = {api::Progress::rejected, "Offline", Json()};
        else finish(a, out);
        open.erase(it);
        write();
        return out;
    }
    void finish(const api::Action& a, api::Polled& out) {
        if (a.kind == "move_to") x = int(a.args["x"].as_number()), y = int(a.args["y"].as_number());
        else if (a.kind == "set_sitting") sitting = a.args["sitting"].as_bool();
        else if (a.kind == "attack" || a.kind == "cast_unit") hit(a.args["target"].as_string(), a.kind == "attack" ? 0 : 5);
        else if (a.kind == "party_create") party = a.args["name"].as_string(), leads = true;
        else if (a.kind == "party_share") evenly = a.args["exp"].as_string() == "even";
        else if (a.kind == "party_invite") mate = true;
        else if (a.kind == "party_answer") {
            if (a.args["accept"].as_bool()) party = asked_by, mate = true;
            asked_by.clear();
        } else if (a.kind == "use_item") {
            const int index = int(a.args["index"].as_number());
            const auto item = items.at(index);
            change(index, -1);
            tell("ItemUsed", "", object({{"itemId", item.id}, {"ok", true}, {"left", item.amount - 1}}));
            if (item.category == "healing") hp = std::min(300, hp + 45);
        } else if (a.kind == "make") {
            making = false;
            change(5, -1);
            items.try_emplace(6, Item{1752, "Fire Arrow", "ammunition", 0, 1});
            change(6, 600);
            out.result = object({{"itemId", 990}, {"made", true}});
        } else if (a.kind == "pick_up") {
            dropped.erase(a.args["key"].as_string());
            items.try_emplace(3, Item{909, "Jellopy", "material", 0, 1});
            change(3, 1);
        } else if (a.kind == "respawn") {
            hp = 150;
            enter("prontera");
        } else if (a.kind == "navigate") {
            const auto to = a.args["map"].as_string();
            if (to != town) enter(to);
            x = int(a.args["x"].as_number()), y = int(a.args["y"].as_number());
        } else if (a.kind == "shop_open") shop = true, ++shop_revision;
        else if (a.kind == "shop_buy") {
            const auto total = price_of(a).zeny;
            for (const auto& row : a.args["items"].as_array()) {
                items.try_emplace(2, Item{501, "Red Potion", "healing", 0, 7});
                change(2, int(row["amount"].as_number()));
            }
            pay(total, out);
        } else if (a.kind == "refine_put") {
            in_smith = int(a.args["index"].as_number());
            ++lists;
        } else if (a.kind == "refine_do") {
            const int index = in_smith;
            pay(2000, out);
            change(8, -1);
            if (std::exchange(breaks, false)) change(index, -1), in_smith = 0;
            else ++items[index].refine, ++lists;
            const bool there = items.contains(index);
            out.result.set("result", there ? "success" : "broken").set("refine", there ? Json(items[index].refine) : Json());
        } else if (a.kind == "card_insert") {
            items[int(a.args["index"].as_number())].cards.push_back(int(a.args["cardItemId"].as_number()));
            change(int(a.args["cardIndex"].as_number()), -1);
        } else if (a.kind == "barter_buy") {
            for (const auto& row : a.args["rows"].as_array()) {
                const int amount = int(row["amount"].as_number()), ore = row["row"].as_number() == 0 ? 984 : 1010;
                if (ore == 984) change(10, -5 * amount);
                items.try_emplace(ore == 984 ? 8 : 11, Item{ore, ore == 984 ? "Oridecon" : "Phracon", "material", 0, 20});
                change(ore == 984 ? 8 : 11, amount);
            }
            pay(price_of(a).zeny, out);
            trader = false; // as the client's own window: the answer closes it
        } else if (a.kind == "allocate_stat") stats_points = std::max(0, stats_points - 1);
    }
    void hit(const std::string& key, int skill) {
        const auto it = std::find_if(mobs.begin(), mobs.end(), [&](const Mob& m) { return m.key == key; });
        if (it == mobs.end()) return;
        x = it->x - 1, y = it->y;
        target = skill ? target : key;
        it->hp -= 20;
        Json hurt = object({{"source", "self"}, {"target", key}, {"amount", 20}, {"miss", false}, {"critical", false}});
        tell("DamageObserved", "", hurt.set("skillId", skill ? Json(skill) : Json()));
        if (it->hp > 0) return;
        tell("Death", key, object({{"by", "self"}}));
        lose(key, "died");
        tell("ExpGained", "", object({{"base", 2}, {"job", 1}}));
        dropped[std::to_string(9000 + next_unit) + ":" + std::to_string(next_unit)] = {it->x, it->y};
        if (target == key) target.clear();
        it->key = std::to_string(500 + next_unit) + ":" + std::to_string(next_unit);
        ++next_unit;
        it->hp = 60;
        it->x = 90 + next_unit * 7 % 20;
        tell("UnitSeen", it->key, Json(Json::Object{}));
    }
    double next_hit = 0;
    void step(double at) { // automatic attack, one blow a second
        now = at;
        if (scene != "map" || target.empty() || now < next_hit) return;
        next_hit = now + 1000;
        hit(std::string(target), 0);
        write();
    }
    bool cancel(const api::Action& a) override {
        const bool walking = a.kind == "move_to" || a.kind == "navigate";
        if (walking) open.erase(a.ticket_id);
        return walking;
    }
    void stop_automation(bool) override {
        target.clear();
        write();
        print(object({{"state", "automation stopped"}}));
    }
    api::Price price_of(const api::Action& a) override {
        if (a.kind == "navigate") return {true, 0};
        if (a.kind == "refine_do") return {smith, 2000};
        std::int64_t total = 0;
        if (a.kind == "barter_buy") {
            for (const auto& row : a.args["rows"].as_array()) total += row["row"].as_number() == 3 ? std::int64_t(row["amount"].as_number()) * 200 : 0;
            return {trader, total};
        }
        if (a.kind != "shop_buy") return {};
        for (const auto& row : a.args["items"].as_array()) {
            if (row["itemId"].as_number() != 501) return {};
            total += std::int64_t(row["amount"].as_number()) * 10;
        }
        return {true, total};
    }
    Json query(const std::string& method, const Json& p, std::string& error) override {
        const auto cell = [&](const char* name, int i) { return p[name].as_array().at(std::size_t(i)).as_number(); };
        if ((method == "query.path" || method == "query.los") && (p["from"].as_array().size() != 2 || p["to"].as_array().size() != 2)) return error = "InvalidParams", Json();
        if (method == "query.path") {
            Json::Array cells;
            double cx = cell("from", 0), cy = cell("from", 1);
            while ((cx != cell("to", 0) || cy != cell("to", 1)) && cells.size() < 512) {
                cx += (cell("to", 0) > cx) - (cell("to", 0) < cx);
                cy += (cell("to", 1) > cy) - (cell("to", 1) < cy);
                cells.push_back(Json::Array{cx, cy});
            }
            const double cost = double(cells.size());
            return object({{"reachable", true}, {"cells", std::move(cells)}, {"cost", cost}});
        }
        if (method == "query.los") {
            const double far = std::max(std::abs(cell("from", 0) - cell("to", 0)), std::abs(cell("from", 1) - cell("to", 1)));
            return object({{"clear", true}, {"inRange", far <= p["range"].as_number()}});
        }
        if (method == "query.route") return J(R"({"reachable":true,"legs":1,"zeny":0,"steps":[]})");
        if (method == "query.catalog") {
            Json::Array rows;
            for (const auto& id : p["ids"].as_array()) {
                if (p["domain"].as_string() == "monster" && id.as_number() == 1002)
                    rows.push_back(J(R"({"id":1002,"aegis":"PORING","name":"Poring","element":"water","race":"plant","size":"medium","level":1,"boss":false})"));
                if (p["domain"].as_string() == "item" && id.as_number() == 501)
                    rows.push_back(J(R"({"id":501,"aegis":"Red_Potion","name":"Red Potion","category":"healing","unitWeight":7,"slots":0,"price":10})"));
                if (p["domain"].as_string() == "skill" && id.as_number() == 5)
                    rows.push_back(J(R"({"id":5,"aegis":"SM_BASH","name":"Bash","target":"enemy","rangeCells":1,"maxLevel":10})"));
            }
            return object({{"catalogVersion", "test-1"}, {"rows", std::move(rows)}});
        }
        error = "Unsupported";
        return {};
    }
    Json login_call(const std::string& method, const Json&, std::string& error) override {
        print(object({{"login", method}})); // never its parameters
        if (scene == "login" && method == "session.login") scene = "chars";
        else if (scene == "chars" && method == "char.select") {
            scene = "map";
            ++session;
            ++map;
            character = "test/1/1";
        } else error = "InvalidParams: not at this step";
        write();
        return Json(Json::Object{});
    }
};

struct ConnectionFile : HostFiles {
    fs::path path;
    bool offer(const ConnectInfo& info, std::string& error) override {
        Json line;
        line.set("port", int(info.port)).set("token", info.token).set("instanceId", info.instance_id);
        line.set("pluginId", info.plugin_id).set("clientVersion", info.client_version).set("assetVersion", info.asset_version);
        auto temporary = path;
        temporary += ".tmp";
        std::ofstream(temporary, std::ios::binary) << line.dump() << "\n";
        std::error_code failed;
        fs::rename(temporary, path, failed); // a reader never sees half of it
        if (failed) return error = failed.message(), false;
        print(World::object({{"ready", true}, {"port", int(info.port)}}));
        return true;
    }
    void withdraw() override {
        std::error_code ignored;
        fs::remove(path, ignored);
    }
};

std::mutex input_lock;
std::vector<std::string> input;

} // namespace

int main(int argc, char** argv) {
    std::string id = "ro-agent";
    std::set<std::string> denied;
    bool allow = false, login = false;
    double seconds = 120;
    fs::path file, storage;
    for (int i = 1; i < argc; ++i) {
        const std::string arg = argv[i];
        const bool more = i + 1 < argc;
        if (arg == "--allow-active") allow = true;
        else if (arg == "--login") login = true;
        else if (arg == "--plugin" && more) id = argv[++i];
        else if (arg == "--deny" && more) denied.insert(argv[++i]);
        else if (arg == "--storage" && more) storage = argv[++i];
        else if (arg == "--seconds" && more) seconds = std::atof(argv[++i]);
        else if (file.empty() && !arg.starts_with("--")) file = arg;
        else return usage();
    }
    if (file.empty() || seconds <= 0) return usage();

    World game;
    if (login) {
        game.scene = "login";
        game.character.clear();
        game.write();
    }
    Store store;
    for (const auto& p : everything()) {
        if (!denied.contains(p)) store.kept.granted[id].insert(p);
    }
    store.kept.limits = {10000, 50000, 1000};
    ConnectionFile files;
    files.path = fs::absolute(file);
    HostSetup setup;
    setup.manifests.push_back(manifest(id));
    setup.files = &files;
    setup.store = &store;
    setup.attach_id = id;
    if (allow) setup.allow_active.insert(id);
    setup.instance_id = "test-host";
    setup.client_version = "test";
    setup.asset_version = "test-1";
    if (!storage.empty()) setup.storage_root = fs::absolute(storage);
    setup.log = [](const std::string& line) { std::cerr << line << std::endl; };
    auto host = make_host(std::move(setup));

    std::thread([] {
        for (std::string line; std::getline(std::cin, line);) {
            if (line.ends_with('\r')) line.pop_back();
            const std::lock_guard hold(input_lock);
            input.push_back(line);
        }
    }).detach();

    const auto began = std::chrono::steady_clock::now();
    std::string shown;
    bool running = true;
    while (running) {
        const double now = std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - began).count();
        game.step(now);
        host->pump(game, now);
        std::vector<std::string> lines;
        {
            const std::lock_guard hold(input_lock);
            lines.swap(input);
        }
        for (const auto& line : lines) {
            std::istringstream words(line);
            std::string verb, a;
            words >> verb >> a;
            if (verb == "confirm" || verb == "refuse") host->confirm_active(id, verb == "confirm");
            else if (verb == "takeover") host->player_acted(api::Input::move);
            else if (verb == "emergency") host->emergency_stop();
            else if (verb == "pause") host->pause(id);
            else if (verb == "start") host->offer_attach(id);
            else if (verb == "stop") host->stop(id);
            else if (verb == "grant" || verb == "revoke") host->set_permission(id, a, verb == "grant");
            else if (verb == "map") game.enter(game.town == "prontera" ? "geffen" : "prontera"), game.write();
            else if (verb == "session") ++game.session, ++game.map;
            else if (verb == "hurt" || verb == "die") {
                game.hp = verb == "die" ? 0 : std::max(0, game.hp - std::atoi(a.c_str()));
                if (game.hp == 0) game.tell("Death", "self", World::object({{"by", nullptr}}));
                game.write();
            } else if (verb == "silent") game.silent = true;
            else if (verb == "refuse-next") game.refuse = a;
            else if (verb == "asked") game.asked_by = line.substr(6), game.write();
            else if (verb == "craft") {
                game.items.try_emplace(5, World::Item{990, "Red Blood", "material", 2, 1});
                game.making = true;
                game.write();
            } else if (verb == "smith") {
                game.items.try_emplace(7, World::Item{1201, "Knife", "equipment", 1, 40, 4, 3});
                game.items.try_emplace(8, World::Item{984, "Oridecon", "material", 3, 20});
                game.items.try_emplace(9, World::Item{4035, "Hydra Card", "card", 1, 1});
                game.smith = true;
                game.write();
            } else if (verb == "trader") {
                game.items.try_emplace(10, World::Item{756, "Rough Oridecon", "material", 12, 20});
                game.trader = true;
                ++game.shop_revision;
                game.write();
            } else if (verb == "break") game.breaks = true;
            else if (verb == "unheard") game.unheard = true;
            else if (verb == "say") print(World::object({{"command", host->local_command(line.substr(4))}}));
            else if (verb == "key") print(World::object({{"key", host->key_pressed(a, true)}}));
            else if (verb == "control") {
                std::string control, value;
                std::uint64_t revision = 0;
                words >> control >> revision >> value;
                host->panel_control(id, a, control, revision, value);
            } else if (verb == "quit") running = false;
            else print(World::object({{"error", "unknown command"}, {"line", line}}));
        }
        const auto rows = host->plugins();
        Json state = World::object({{"state", rows[0].state}, {"mode", rows[0].mode}, {"controls", rows[0].controls}, {"awaiting", rows[0].awaiting}, {"lastError", rows[0].last_error}});
        if (auto text = state.dump(); text != shown) print(state), shown = text;
        if (now > seconds * 1000) running = false;
        std::this_thread::sleep_for(std::chrono::milliseconds(8));
    }
    host->shutdown();
    std::cout.flush();
    std::_Exit(0); // the reader thread is still in getline()
}
