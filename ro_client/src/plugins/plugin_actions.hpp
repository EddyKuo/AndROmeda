// plugins: the actions of 266 §15 as data: arguments, permission, what may run beside what. Pure logic.
#pragma once

#include "control/control_json.hpp"

#include <cstdint>
#include <map>
#include <set>
#include <string>
#include <vector>

namespace client::plugins {

using control::Json;
using Permissions = std::set<std::string>;

// What an action occupies while its ticket is open.
enum class Lane {
    none,
    approach, // the client may walk there first; a newer movement or approach replaces it while it has not been sent
    move,     // one movement at a time; a newer one replaces it
    navigate, // owns movement and dialogs until it ends
    dialog,
    consume,  // one at a time
};
// What an Unknown result keeps locked (266 §7.4). Not one lock for all: a purchase whose reply was lost must
// not keep the character from drinking.
enum class Lock { none, item, money, storage, allocate, feed };

struct ActionSpec {
    std::string kind;
    std::vector<std::string> any_of; // one of these permissions
    std::string read;                // and this one, when not empty
    std::string args;                // see plugin_actions.cpp
    Lane lane = Lane::none;
    Lock lock = Lock::none;
    double settle_ms = 5000; // inference: longest useful wait for the server's answer once dispatched
};

const std::vector<ActionSpec>& action_specs();
const ActionSpec* find_action(const std::string& kind);

// Checks args against 266 §15 and fills in defaults. Empty: good; else what is wrong with which key.
std::string check_args(const ActionSpec& spec, Json& args);
bool permitted(const ActionSpec& spec, const Json& args, const Permissions& granted);
// navigate and repair cost money only sometimes, a barter shop often none; a purchase always.
bool spends(const ActionSpec& spec, const Json& args);
std::int64_t money_cap(const Json& args); // maxTotal or maxZeny

// What the character's belongings look like, and how a kind should change them: the evidence for a ticket
// whose reply never came.
struct Belongings {
    bool known = false;
    std::int64_t zeny = 0;
    std::map<std::int64_t, std::int64_t> bag, cart; // item id -> amount
};
enum class Evidence { none, happened, nothing_changed, mixed };
Evidence compare(const ActionSpec& spec, const Json& args, const Belongings& before, const Belongings& now);

bool whole_number(const Json& value, double low, double high);
bool plain_text(const std::string& text, std::size_t max_bytes); // no control characters

} // namespace client::plugins
