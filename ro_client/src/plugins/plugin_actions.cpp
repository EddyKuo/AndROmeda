#include "plugins/plugin_actions.hpp"

#include <algorithm>
#include <cmath>
#include <sstream>

namespace client::plugins {

namespace {

// args: "name:type" words; a trailing '?' marks an optional key. Types: cell, id, level, index, amount, one
// (exactly 1), zeny, step, int, bool, key (a unit or item key), print (fingerprint), text, a|b|c (one of), and the
// lists buy, sell and barter.
constexpr const char* bag_key = "index:index itemId:id fingerprint:print";

ActionSpec spec(std::string kind, std::vector<std::string> any_of, std::string read, std::string args, Lane lane, Lock lock, double settle_ms) {
    return {std::move(kind), std::move(any_of), std::move(read), std::move(args), lane, lock, settle_ms};
}

std::vector<ActionSpec> build() {
    const std::string bag = bag_key, bag_amount = bag + " amount:amount";
    const std::vector<std::string> shop{"act.shop.buy", "act.shop.sell", "act.shop.repair"}, storage{"act.storage.deposit", "act.storage.withdraw"};
    return {
        spec("move_to", {"act.move"}, "", "x:cell y:cell maxSteps:cell?", Lane::move, Lock::none, 20000),
        spec("set_sitting", {"act.move"}, "", "sitting:bool", Lane::none, Lock::none, 3000),
        spec("attack", {"act.attack"}, "read.world", "target:key", Lane::approach, Lock::none, 15000),
        spec("stop_attack", {"act.attack"}, "", "", Lane::none, Lock::none, 1000),
        spec("cast_unit", {"act.skill"}, "", "skillId:id level:level target:key", Lane::approach, Lock::none, 20000),
        spec("cast_ground", {"act.skill"}, "", "skillId:id level:level x:cell y:cell", Lane::approach, Lock::none, 20000),
        spec("use_item", {"act.item"}, "read.bag", bag + " amount:one? target:key? x:aim? y:aim?", Lane::consume, Lock::item, 5000),
        spec("pick_up", {"act.pickup"}, "read.world", "key:key", Lane::approach, Lock::none, 15000),
        spec("equip_ammo", {"act.equip"}, "read.bag", bag, Lane::none, Lock::none, 5000),
        spec("equip", {"act.equip"}, "read.bag", bag, Lane::none, Lock::none, 5000),
        spec("unequip", {"act.equip"}, "read.bag", bag, Lane::none, Lock::none, 5000),
        spec("dismount", {"act.equip"}, "", "all:bool?", Lane::none, Lock::none, 5000),
        spec("identify", {"act.item"}, "read.bag", bag, Lane::none, Lock::none, 5000),
        spec("pick_cancel", {"act.item"}, "", "", Lane::none, Lock::none, 1000),
        spec("make", {"act.item"}, "read.bag", "item:id", Lane::none, Lock::none, 5000),
        spec("make_cancel", {"act.item"}, "", "", Lane::none, Lock::none, 1000),
        spec("teleport", {"act.skill"}, "", "choice:random|save", Lane::move, Lock::none, 20000),
        spec("respawn", {"act.move"}, "", "", Lane::move, Lock::none, 20000),
        // Across several maps; the client's own GPS notices when it is stuck, this is only the last resort.
        spec("navigate", {"act.navigate"}, "", "map:text x:cell y:cell maxZeny:zeny?", Lane::navigate, Lock::money, 1800000),
        spec("cancel_navigation", {"act.navigate"}, "", "", Lane::none, Lock::none, 1000),
        spec("dialog_talk", {"act.dialog"}, "read.world", "target:key", Lane::approach, Lock::none, 15000),
        spec("dialog_next", {"act.dialog"}, "", "step:step", Lane::dialog, Lock::none, 10000),
        spec("dialog_close", {"act.dialog"}, "", "step:step", Lane::dialog, Lock::none, 10000),
        spec("dialog_choose", {"act.dialog"}, "", "step:step option:index text:text", Lane::dialog, Lock::none, 10000),
        spec("dialog_number", {"act.dialog"}, "", "step:step value:int", Lane::dialog, Lock::none, 10000),
        spec("dialog_text", {"act.dialog"}, "", "step:step text:text", Lane::dialog, Lock::none, 10000),
        // A chat room an NPC keeps, where a job change's candidates wait for their turn (rathena waitingroom).
        spec("room_enter", {"act.dialog"}, "read.world", "room:id", Lane::dialog, Lock::none, 10000),
        spec("room_leave", {"act.dialog"}, "", "", Lane::none, Lock::none, 5000),
        // Nobody else decides whether somebody joins, so an answer may take as long as people take.
        spec("party_create", {"act.party"}, "read.party", "name:text", Lane::none, Lock::none, 10000),
        spec("party_share", {"act.party"}, "read.party", "exp:even|each items:even|each?", Lane::none, Lock::none, 5000),
        spec("party_invite", {"act.party"}, "read.party", "name:text", Lane::none, Lock::none, 20000),
        spec("party_leave", {"act.party"}, "read.party", "party:text", Lane::none, Lock::none, 5000),
        spec("party_answer", {"act.party"}, "read.party", "party:text accept:bool", Lane::none, Lock::none, 10000),
        spec("shop_open", {"act.shop.buy", "act.shop.sell"}, "", "shopKey:key mode:buy|sell", Lane::dialog, Lock::none, 10000),
        spec("shop_buy", {"act.shop.buy"}, "", "shopKey:key revision:step items:buy maxTotal:zeny", Lane::consume, Lock::money, 10000),
        spec("shop_sell", {"act.shop.sell"}, "read.bag", "shopKey:key revision:step items:sell", Lane::consume, Lock::money, 10000),
        spec("shop_close", shop, "", "", Lane::none, Lock::none, 5000),
        spec("barter_buy", {"act.shop.buy"}, "read.bag", "shopKey:key revision:step rows:barter maxTotal:zeny", Lane::consume, Lock::money, 10000),
        // A smith's window: nothing is used up by putting a thing in.
        spec("refine_put", {"act.refine"}, "read.bag", bag, Lane::dialog, Lock::none, 5000),
        spec("refine_do", {"act.refine"}, "read.bag", bag + " material:id blessing:bool? maxTotal:zeny", Lane::consume, Lock::money, 10000),
        spec("refine_close", {"act.refine"}, "", "", Lane::none, Lock::none, 1000),
        // The card is gone from the bag for good, so an unknown end is one of things moved, not of a potion drunk.
        spec("card_insert", {"act.refine"}, "read.bag", bag + " cardIndex:index cardItemId:id", Lane::consume, Lock::storage, 5000),
        spec("repair", {"act.shop.repair"}, "read.world", "target:key maxTotal:zeny", Lane::consume, Lock::money, 20000),
        spec("storage_put", {"act.storage.deposit"}, "read.bag", bag_amount, Lane::consume, Lock::storage, 5000),
        spec("cart_to_storage", {"act.storage.deposit"}, "read.bag", bag_amount, Lane::consume, Lock::storage, 5000),
        spec("storage_take", {"act.storage.withdraw"}, "", bag_amount, Lane::consume, Lock::storage, 5000),
        spec("storage_to_cart", {"act.storage.withdraw"}, "", bag_amount, Lane::consume, Lock::storage, 5000),
        spec("storage_close", storage, "", "", Lane::none, Lock::none, 5000),
        // The account's own vault: Zeny put there is not spent, so no limit counts it.
        spec("bank_look", storage, "", "", Lane::none, Lock::none, 5000),
        spec("bank_deposit", {"act.storage.deposit"}, "read.bag", "zeny:zeny", Lane::consume, Lock::money, 10000),
        spec("bank_withdraw", {"act.storage.withdraw"}, "read.bag", "zeny:zeny", Lane::consume, Lock::money, 10000),
        spec("cart_put", {"act.item"}, "read.bag", bag_amount, Lane::consume, Lock::storage, 5000),
        spec("cart_take", {"act.item"}, "read.bag", bag_amount, Lane::consume, Lock::storage, 5000),
        spec("allocate_stat", {"act.allocate.stat"}, "", "stat:str|agi|vit|int|dex|luk|pow|sta|wis|spl|con|crt amount:amount", Lane::consume, Lock::allocate, 5000),
        spec("allocate_skill", {"act.allocate.skill"}, "", "skillId:id", Lane::consume, Lock::allocate, 5000),
        spec("pet_feed", {"act.companion"}, "", "", Lane::consume, Lock::feed, 5000),
        spec("homunculus_feed", {"act.companion"}, "", "", Lane::consume, Lock::feed, 5000),
        spec("homunculus_rest", {"act.companion"}, "", "", Lane::none, Lock::none, 5000),
        spec("mercenary_dismiss", {"act.companion"}, "", "", Lane::none, Lock::none, 5000),
        spec("companion_attack", {"act.companion"}, "read.world", "which:homunculus|mercenary target:key", Lane::none, Lock::none, 5000),
    };
}

std::string check_object(const std::string& words, Json& object, const std::string& where);

std::string check_value(const std::string& type, const Json& v) {
    // An aim that is left out is none, while a cell left out is 0.
    if (type == "cell" || type == "aim") return whole_number(v, 0, 4095) ? "" : "a cell coordinate";
    if (type == "id") return whole_number(v, 1, 4294967295.0) ? "" : "an id";
    if (type == "level") return whole_number(v, 1, 100) ? "" : "a level from 1";
    if (type == "index") return whole_number(v, 0, 65535) ? "" : "an index from 0";
    if (type == "amount") return whole_number(v, 1, 30000) ? "" : "an amount from 1 to 30000";
    if (type == "one") return whole_number(v, 1, 1) ? "" : "1";
    if (type == "zeny") return whole_number(v, 0, 1e12) ? "" : "an amount of zeny";
    if (type == "step") return whole_number(v, 0, 9007199254740991.0) ? "" : "a whole number";
    if (type == "int") return whole_number(v, -2147483648.0, 2147483647.0) ? "" : "a 32-bit whole number";
    if (type == "bool") return v.is_bool() ? "" : "true or false";
    if (type == "key") return v.is_string() && !v.as_string().empty() && plain_text(v.as_string(), 64) ? "" : "a key";
    if (type == "print") return v.is_string() && !v.as_string().empty() && plain_text(v.as_string(), 256) ? "" : "a fingerprint";
    if (type == "text") return v.is_string() && plain_text(v.as_string(), 1024) ? "" : "one line of text";
    if (type == "buy" || type == "sell") {
        if (!v.is_array() || v.as_array().empty() || v.as_array().size() > 100) return "a list of 1 to 100 items";
        std::set<double> rows;
        for (const auto& item : v.as_array()) {
            if (!item.is_object()) return "a list of objects";
            Json copy = item;
            const auto why = check_object(type == "buy" ? "itemId:id amount:amount unitPrice:zeny" : std::string(bag_key) + " amount:amount", copy, "items");
            if (!why.empty()) return "a list of items (" + why + ")";
            if (!rows.insert(item[type == "buy" ? "itemId" : "index"].as_number()).second) return "a list without the same item twice";
        }
        return "";
    }
    if (type == "barter") {
        if (!v.is_array() || v.as_array().empty() || v.as_array().size() > 100) return "a list of 1 to 100 rows";
        std::set<double> rows, items;
        for (const auto& line : v.as_array()) {
            if (!line.is_object()) return "a list of objects";
            Json copy = line;
            const auto why = check_object("row:index itemId:id amount:amount", copy, "rows");
            if (!why.empty()) return "a list of rows (" + why + ")";
            // The server drops the whole order then (rathena clif_parse_barter_buy).
            if (!rows.insert(line["row"].as_number()).second || !items.insert(line["itemId"].as_number()).second) {
                return "a list without the same row or item twice";
            }
        }
        return "";
    }
    std::istringstream choices(type);
    for (std::string choice; std::getline(choices, choice, '|');) {
        if (v.is_string() && v.as_string() == choice) return "";
    }
    return "one of " + type;
}

std::string check_object(const std::string& words, Json& object, const std::string& where) {
    std::set<std::string> known;
    std::istringstream in(words);
    for (std::string word; in >> word;) {
        const auto colon = word.find(':');
        const std::string name = word.substr(0, colon);
        std::string type = word.substr(colon + 1);
        const bool optional = type.back() == '?';
        if (optional) type.pop_back();
        known.insert(name);
        if (!object.has(name)) {
            if (!optional) return where + "." + name + " is missing";
            // Of the type that the runner checks again (game_api/action_args.cpp); a word has no such value and stays away.
            if (type == "bool") object.set(name, Json(false));
            else if (type == "one") object.set(name, 1);
            else if (type == "cell" || type == "zeny") object.set(name, 0);
            continue;
        }
        if (const auto want = check_value(type, object[name]); !want.empty()) return where + "." + name + " must be " + want;
    }
    for (const auto& [name, value] : object.as_object()) {
        if (!known.contains(name)) return where + " has an unknown key";
    }
    return "";
}

} // namespace

bool whole_number(const Json& v, double low, double high) {
    return v.is_number() && v.as_number() == std::floor(v.as_number()) && v.as_number() >= low && v.as_number() <= high;
}

bool plain_text(const std::string& text, std::size_t max_bytes) {
    return text.size() <= max_bytes && std::none_of(text.begin(), text.end(), [](char c) { return static_cast<unsigned char>(c) < 0x20 || c == 0x7F; });
}

const std::vector<ActionSpec>& action_specs() {
    static const auto specs = build();
    return specs;
}

const ActionSpec* find_action(const std::string& kind) {
    for (const auto& s : action_specs()) {
        if (s.kind == kind) return &s;
    }
    return nullptr;
}

std::string check_args(const ActionSpec& spec, Json& args) {
    if (args.is_null()) args = Json(Json::Object{});
    if (!args.is_object()) return "args must be an object";
    return check_object(spec.args, args, "args");
}

bool permitted(const ActionSpec& spec, const Json& args, const Permissions& granted) {
    if (!spec.read.empty() && !granted.contains(spec.read)) return false;
    if (spec.kind == "shop_open") return granted.contains(args["mode"].as_string() == "sell" ? "act.shop.sell" : "act.shop.buy");
    if (spec.kind == "cast_unit" && args["target"].as_string() != "self" && !granted.contains("read.world")) return false;
    return std::any_of(spec.any_of.begin(), spec.any_of.end(), [&](const auto& p) { return granted.contains(p); });
}

bool spends(const ActionSpec& spec, const Json& args) {
    return spec.kind == "shop_buy" || spec.kind == "barter_buy" || spec.kind == "refine_do" || spec.kind == "repair" || (spec.kind == "navigate" && args["maxZeny"].as_number() > 0);
}

std::int64_t money_cap(const Json& args) { return std::int64_t(args[args.has("maxTotal") ? "maxTotal" : "maxZeny"].as_number(0)); }

Evidence compare(const ActionSpec& spec, const Json& args, const Belongings& before, const Belongings& now) {
    if (!before.known || !now.known) return Evidence::none;
    std::map<std::int64_t, std::int64_t> bag, cart; // expected change
    int zeny = 0;                                    // expected direction
    const auto item = std::int64_t(args["itemId"].as_number());
    const auto amount = std::int64_t(args["amount"].as_number());
    if (spec.kind == "use_item") bag[item] = -1;
    // How a try ended cannot be told any more, only that it was made: the material goes in every case.
    else if (spec.kind == "refine_do") bag[std::int64_t(args["material"].as_number())] = -1;
    else if (spec.kind == "card_insert") bag[std::int64_t(args["cardItemId"].as_number())] = -1;
    else if (spec.kind == "barter_buy") {
        for (const auto& row : args["rows"].as_array()) bag[std::int64_t(row["itemId"].as_number())] += std::int64_t(row["amount"].as_number());
    }
    else if (spec.kind == "shop_buy" || spec.kind == "shop_sell") {
        zeny = spec.kind == "shop_buy" ? -1 : 1;
        for (const auto& row : args["items"].as_array()) bag[std::int64_t(row["itemId"].as_number())] -= zeny * std::int64_t(row["amount"].as_number());
    } else if (spends(spec, args)) zeny = -1;
    else if (spec.kind == "bank_deposit") zeny = -1;
    else if (spec.kind == "bank_withdraw") zeny = 1;
    else if (spec.kind == "storage_put") bag[item] = -amount;
    else if (spec.kind == "storage_take") bag[item] = amount;
    else if (spec.kind == "cart_put") bag[item] = -amount, cart[item] = amount;
    else if (spec.kind == "cart_take") bag[item] = amount, cart[item] = -amount;
    else if (spec.kind == "cart_to_storage") cart[item] = -amount;
    else if (spec.kind == "storage_to_cart") cart[item] = amount;
    else return Evidence::none;

    bool all = true, any = false;
    const auto look = [&](const std::map<std::int64_t, std::int64_t>& want, const auto& was, const auto& is) {
        for (const auto& [id, change] : want) {
            const auto a = was.find(id), b = is.find(id);
            const std::int64_t got = (b == is.end() ? 0 : b->second) - (a == was.end() ? 0 : a->second);
            any |= got != 0;
            all &= change > 0 ? got >= change : got <= change;
        }
    };
    look(bag, before.bag, now.bag);
    look(cart, before.cart, now.cart);
    if (zeny) {
        any |= now.zeny != before.zeny;
        all &= zeny > 0 ? now.zeny > before.zeny : now.zeny < before.zeny;
    }
    return all ? Evidence::happened : any ? Evidence::mixed : Evidence::nothing_changed;
}

} // namespace client::plugins
