#include "game_api/action_args.hpp"

#include <algorithm>
#include <cmath>
#include <map>

namespace client::game_api {

namespace {

enum class Type { integer, text, boolean, buy_items, sell_items, barter_rows };
struct Field {
    const char* name;
    Type type;
    double min = 0, max = 0; // integer: the range; text: max is the longest, in bytes
    bool optional = false;
};
using Fields = std::vector<Field>;

constexpr double max_cell = 1023, max_u16 = 65535, max_u32 = 4294967295.0, max_i32 = 2147483647;
constexpr double max_counter = 9007199254740991.0; // 2^53 - 1 (266 §2)
constexpr double max_stack = 30000;                // rathena MAX_AMOUNT
constexpr double max_name = 23;                    // rathena NAME_LENGTH without its end

Fields item(double max_amount, bool amount_optional = false) {
    return {{"index", Type::integer, 0, max_u16},
            {"itemId", Type::integer, 1, max_u32},
            {"fingerprint", Type::text, 0, 64},
            {"amount", Type::integer, 1, max_amount, amount_optional}};
}
// With a target or a cell: for the skill that the item casts.
Fields used() {
    auto out = item(1, true);
    out.push_back({"target", Type::text, 0, 64, true});
    out.push_back({"x", Type::integer, 0, max_cell, true});
    out.push_back({"y", Type::integer, 0, max_cell, true});
    return out;
}
Fields worn() {
    auto out = item(1);
    out.pop_back();
    return out;
}
Fields worn_and(const Fields& more) {
    auto out = worn();
    out.insert(out.end(), more.begin(), more.end());
    return out;
}

const std::map<std::string, Fields>& table() {
    static const std::map<std::string, Fields> kinds = [] {
        const Field target{"target", Type::text, 0, 64};
        const Field x{"x", Type::integer, 0, max_cell}, y{"y", Type::integer, 0, max_cell};
        const Field step{"step", Type::integer, 0, max_counter}, revision{"revision", Type::integer, 0, max_counter};
        const Field shop{"shopKey", Type::text, 0, 64};
        const Field skill{"skillId", Type::integer, 1, max_u16}, level{"level", Type::integer, 1, 20};
        const Field total{"maxTotal", Type::integer, 0, max_counter};
        return std::map<std::string, Fields>{
            {"move_to", {x, y, {"maxSteps", Type::integer, 0, max_cell, true}}}, // 0: any
            {"set_sitting", {{"sitting", Type::boolean}}},
            {"attack", {target}},
            {"stop_attack", {}},
            {"cast_unit", {skill, level, target}},
            {"cast_ground", {skill, level, x, y}},
            {"use_item", used()},
            {"pick_up", {{"key", Type::text, 0, 64}}},
            {"equip_ammo", worn()},
            {"equip", worn()},
            {"unequip", worn()},
            {"dismount", {{"all", Type::boolean, 0, 0, true}}}, // the falcon and the cart too
            {"identify", worn()},
            {"pick_cancel", {}},
            {"make", {{"item", Type::integer, 1, max_u32}}},
            {"make_cancel", {}},
            {"teleport", {{"choice", Type::text, 0, 8}}},
            {"respawn", {}},
            {"navigate",
             {{"map", Type::text, 0, 16},
              {"x", Type::integer, 0, max_cell}, // 0, 0: anywhere on the map
              {"y", Type::integer, 0, max_cell},
              {"maxZeny", Type::integer, 0, max_counter, true}}},
            {"cancel_navigation", {}},
            {"dialog_talk", {target}},
            {"dialog_next", {step}},
            {"dialog_close", {step}},
            {"dialog_choose", {step, {"option", Type::integer, 0, 253}, {"text", Type::text, 0, 1024}}},
            {"dialog_number", {step, {"value", Type::integer, 0, max_i32}}},
            {"dialog_text", {step, {"text", Type::text, 0, 70}}},
            {"room_enter", {{"room", Type::integer, 1, 0xffffffffll}}},
            {"room_leave", {}},
            {"party_create", {{"name", Type::text, 0, max_name}}},
            {"party_share", {{"exp", Type::text, 0, 8}, {"items", Type::text, 0, 8, true}}},
            {"party_invite", {{"name", Type::text, 0, max_name}}},
            {"party_leave", {{"party", Type::text, 0, max_name}}},
            {"party_answer", {{"party", Type::text, 0, max_name}, {"accept", Type::boolean}}},
            {"shop_open", {shop, {"mode", Type::text, 0, 8}}},
            {"shop_buy", {shop, revision, {"items", Type::buy_items}, total}},
            {"shop_sell", {shop, revision, {"items", Type::sell_items}}},
            {"shop_close", {}},
            {"barter_buy", {shop, revision, {"rows", Type::barter_rows}, total}},
            {"repair", {target, total}},
            {"refine_put", worn()},
            {"refine_do", worn_and({{"material", Type::integer, 1, max_u32}, {"blessing", Type::boolean, 0, 0, true}, total})},
            {"refine_close", {}},
            {"card_insert", worn_and({{"cardIndex", Type::integer, 0, max_u16}, {"cardItemId", Type::integer, 1, max_u32}})},
            {"storage_put", item(max_stack)},
            {"storage_take", item(max_stack)},
            {"cart_to_storage", item(max_stack)},
            {"storage_to_cart", item(max_stack)},
            {"storage_close", {}},
            {"bank_look", {}},
            {"bank_deposit", {{"zeny", Type::integer, 1, max_i32}}},
            {"bank_withdraw", {{"zeny", Type::integer, 1, max_i32}}},
            {"cart_put", item(max_stack)},
            {"cart_take", item(max_stack)},
            {"allocate_stat", {{"stat", Type::text, 0, 8}, {"amount", Type::integer, 1, 100}}},
            {"allocate_skill", {skill}},
            {"pet_feed", {}},
            {"homunculus_feed", {}},
            {"homunculus_rest", {}},
            {"mercenary_dismiss", {}},
            {"companion_attack", {{"which", Type::text, 0, 16}, target}},
        };
    }();
    return kinds;
}

std::string check(const Fields& fields, const Json& args, const std::string& where);

std::string check_field(const Field& field, const Json& value, const std::string& where) {
    const auto wrong = [&](const char* what) { return "InvalidParams: " + where + field.name + " " + what; };
    switch (field.type) {
    case Type::boolean: return value.is_bool() ? std::string{} : wrong("must be true or false");
    case Type::text: {
        if (!value.is_string()) return wrong("must be text");
        const auto& s = value.as_string();
        if (s.empty()) return wrong("is empty");
        if (s.size() > std::size_t(field.max)) return wrong("is too long");
        const bool control = std::ranges::any_of(s, [](char c) { return static_cast<unsigned char>(c) < 0x20; });
        return control ? wrong("has control characters") : std::string{};
    }
    case Type::integer: {
        if (!value.is_number()) return wrong("must be a number");
        const double n = value.as_number();
        if (n != std::floor(n)) return wrong("must be a whole number");
        return n >= field.min && n <= field.max ? std::string{} : wrong("is out of range");
    }
    case Type::buy_items:
    case Type::sell_items:
    case Type::barter_rows: {
        static const Fields buying{{"itemId", Type::integer, 1, max_u32},
                                   {"amount", Type::integer, 1, max_stack},
                                   {"unitPrice", Type::integer, 0, max_counter}};
        static const Fields selling = item(max_stack);
        static const Fields exchanged{{"row", Type::integer, 0, max_u16},
                                      {"itemId", Type::integer, 1, max_u32},
                                      {"amount", Type::integer, 1, max_stack}};
        const bool barter = field.type == Type::barter_rows;
        if (!value.is_array() || value.as_array().empty()) return wrong("must list at least one item");
        if (value.as_array().size() > 100) return wrong("lists too many items");
        for (const auto& entry : value.as_array()) {
            auto error = check(barter ? exchanged : field.type == Type::buy_items ? buying : selling, entry, barter ? "rows." : "items.");
            if (!error.empty()) return error;
        }
        return {};
    }
    }
    return {};
}

std::string check(const Fields& fields, const Json& args, const std::string& where) {
    if (!args.is_object()) return "InvalidParams: " + (where.empty() ? std::string("args") : where) + " must be an object";
    for (const auto& [name, value] : args.as_object()) {
        if (std::ranges::none_of(fields, [&](const Field& field) { return name == field.name; })) {
            return "InvalidParams: " + where + name + " is not known";
        }
    }
    for (const auto& field : fields) {
        if (!args.has(field.name)) {
            if (!field.optional) return "InvalidParams: " + where + field.name + " is missing";
            continue;
        }
        if (auto error = check_field(field, args[field.name], where); !error.empty()) return error;
    }
    return {};
}

} // namespace

const std::vector<std::string>& action_kinds() {
    static const std::vector<std::string> names = [] {
        std::vector<std::string> out;
        for (const auto& [name, fields] : table()) out.push_back(name);
        return out;
    }();
    return names;
}

std::string args_error(const std::string& kind, const Json& args) {
    const auto found = table().find(kind);
    if (found == table().end()) return "Unsupported: " + kind;
    if (args.is_null() && found->second.empty()) return {};
    return check(found->second, args, {});
}

std::int64_t integer(const Json& args, const char* key, std::int64_t missing) {
    return args[key].is_number() ? std::int64_t(args[key].as_number()) : missing;
}

const std::string& text(const Json& args, const char* key) { return args[key].as_string(); }

} // namespace client::game_api
