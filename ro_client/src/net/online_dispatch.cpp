// Online::dispatcher() and the packet dispatch checks (refactor stage B,
// docs/9-archive/94-client-features/refactor.md §10).
#include "net/online_dispatch.hpp"

#include "net/online.hpp"

#include <algorithm>
#include <fstream>
#include <iostream>
#include <map>
#include <set>
#include <sstream>

namespace client {

const Online::Dispatcher& Online::dispatcher() {
    static const Dispatcher table = [] {
        Dispatcher table;
        // One call per handler file; the order only matters for the listing.
        register_session_handlers(table);
        register_units_handlers(table);
        register_character_handlers(table);
        register_items_handlers(table);
        register_storage_handlers(table);
        register_vending_handlers(table);
        register_party_handlers(table);
        register_guild_handlers(table);
        register_friends_handlers(table);
        register_chat_handlers(table);
        register_trade_handlers(table);
        register_skills_handlers(table);
        register_npc_handlers(table);
        // refactor stage B: end of registrations
        for (const auto& conflict : table.conflicts()) std::cerr << "packet dispatch: " << conflict << '\n';
        return table;
    }();
    return table;
}

namespace {

struct LengthSource {
    const char* name;
    void (*add)(ro::protocol::PacketLengths&);
};

// Same order as client_run.cpp used before stage B.
constexpr LengthSource module_lengths[]{
    {"WindowData", &WindowData::add_lengths},
    {"MailRefineData", &MailRefineData::add_lengths},
    {"EquipMiscData", &EquipMiscData::add_lengths},
    {"ShopEnchantData", &ShopEnchantData::add_lengths},
    {"CompanionData", &CompanionData::add_lengths},
    {"WorldInfoData", &WorldInfoData::add_lengths},   // world_info
    {"CoverageExtras", &CoverageExtras::add_lengths}, // coverage
    {"ShopsInvData", &ShopsInvData::add_lengths},     // shops_inv
    {"EntityFx", &EntityFx::add_lengths},             // entity-fx
    {"PartialsData", &PartialsData::add_lengths},     // partials
    {"FamilyData", &FamilyData::add_lengths},         // fx-family
    {"SocialData", &SocialData::add_lengths},         // social
    {"MemorialData", &MemorialData::add_lengths},     // memorial
    {"BgQueueData", &BgQueueData::add_lengths},       // bg_queue
};

std::string hex(std::uint16_t id) { return Online::Dispatcher::hex(id); }

} // namespace

void add_module_lengths(ro::protocol::PacketLengths& lengths) {
    for (const auto& source : module_lengths) source.add(lengths);
}

namespace {

// ro_core's fixed lengths (load_packet_lengths adds them after the loaded
// table), then each module on its own table.
std::vector<std::pair<std::string, ro::protocol::PacketLengths>> length_sources() {
    std::vector<std::pair<std::string, ro::protocol::PacketLengths>> sources;
    sources.emplace_back("ro_core add_known_lengths", ro::protocol::PacketLengths{});
    ro::protocol::add_known_lengths(sources.back().second);
    for (const auto& source : module_lengths) {
        sources.emplace_back(source.name, ro::protocol::PacketLengths{});
        source.add(sources.back().second);
    }
    return sources;
}

} // namespace

std::vector<LengthOverlap> length_overlaps() {
    const auto sources = length_sources();
    std::vector<LengthOverlap> overlaps;
    for (std::uint32_t id = 0; id <= 0xffff; ++id) {
        LengthOverlap overlap{std::uint16_t(id), {}, false};
        for (const auto& [name, table] : sources) {
            if (const auto length = table.length(std::uint16_t(id))) overlap.setters.emplace_back(name, *length);
        }
        if (overlap.setters.size() < 2) continue;
        for (const auto& setter : overlap.setters) overlap.differs |= setter.second != overlap.setters.front().second;
        overlaps.push_back(std::move(overlap));
    }
    return overlaps;
}

namespace {

std::string describe(const LengthOverlap& overlap) {
    std::string line = hex(overlap.id) + (overlap.differs ? " lengths differ:" : " same length:");
    for (const auto& [name, length] : overlap.setters) line += " " + name + "=" + std::to_string(length);
    return line;
}

} // namespace

void report_length_conflicts(std::ostream& out) {
    for (const auto& overlap : length_overlaps()) {
        if (overlap.differs) out << "packet lengths: " << describe(overlap) << '\n';
    }
}

int list_handlers(int argc, char** argv) {
    std::string check_file;
    std::string table_file;
    for (int i = 0; i < argc; ++i) {
        const std::string arg = argv[i];
        if (arg == "--check" && i + 1 < argc) check_file = argv[++i];
        else if (arg == "--table" && i + 1 < argc) table_file = argv[++i];
        else {
            std::cerr << "usage: ro_client --list-handlers [--check FILE] [--table LENGTHS]\n";
            return 2;
        }
    }
    const auto& table = Online::dispatcher();
    auto entries = table.entries();
    std::ranges::sort(entries, {}, &Online::Dispatcher::Entry::id);
    std::set<std::string> files;
    for (const auto& entry : entries) files.insert(entry.where);
    std::cout << "# packet ID -> handler: " << entries.size() << " IDs in " << files.size() << " files\n";
    for (const auto& entry : entries) std::cout << hex(entry.id) << ' ' << entry.name << ' ' << entry.where << '\n';
    std::cout << "# any other ID: Online::handle_unclaimed() (online.cpp) offers it to the modules in order\n";
    for (const auto& conflict : table.conflicts()) std::cout << "# DUPLICATE " << conflict << '\n';
    const auto overlaps = length_overlaps();
    std::cout << "# length table: " << overlaps.size() << " IDs set by more than one source\n";
    for (const auto& overlap : overlaps) std::cout << "# " << describe(overlap) << '\n';
    // --table: every built-in length (ro_core and the modules) against the
    // loaded table, e.g. protocol/packet_lengths_20260219.txt (ctest
    // ro_packet_lengths_builtin). The built-ins win at run time, so a
    // difference means one of the two is wrong for PACKETVER 20260219.
    std::vector<std::pair<std::uint16_t, std::string>> table_diffs;
    if (!table_file.empty()) {
        std::ifstream in(table_file, std::ios::binary);
        if (!in) {
            std::cerr << "cannot read " << table_file << '\n';
            return 2;
        }
        std::stringstream text;
        text << in.rdbuf();
        ro::protocol::PacketLengths loaded;
        const auto count = loaded.load_text(text.str());
        std::size_t compared = 0;
        for (const auto& [name, source] : length_sources()) {
            for (std::uint32_t id = 0; id <= 0xffff; ++id) {
                const auto mine = source.length(std::uint16_t(id));
                if (!mine) continue;
                ++compared;
                const auto theirs = loaded.length(std::uint16_t(id));
                if (theirs && *theirs == *mine) continue;
                table_diffs.emplace_back(std::uint16_t(id), hex(std::uint16_t(id)) + " " + name + "=" +
                                                                std::to_string(*mine) + " table=" +
                                                                (theirs ? std::to_string(*theirs) : "missing"));
            }
        }
        std::cout << "# " << table_file << ": " << count << " IDs; " << compared << " built-in lengths compared, "
                  << table_diffs.size() << " differ\n";
        for (const auto& diff : table_diffs) std::cout << "# table differs: " << diff.second << '\n';
    }
    if (check_file.empty()) return table.conflicts().empty() && table_diffs.empty() ? 0 : 1;

    // FILE: "handler NAME" per line (every case label of the old switch),
    // "length ID" for an allowed overlap with differing lengths, "table ID"
    // for an allowed difference from --table; # comments.
    std::ifstream file(check_file);
    if (!file) {
        std::cerr << "cannot read " << check_file << '\n';
        return 2;
    }
    std::set<std::string> expected;
    std::set<std::uint16_t> allowed;
    std::set<std::uint16_t> allowed_table;
    std::string line;
    while (std::getline(file, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty() || line[0] == '#') continue;
        std::istringstream words(line);
        std::string kind, value;
        words >> kind >> value;
        if (kind == "handler") expected.insert(value);
        else if (kind == "length") allowed.insert(std::uint16_t(std::stoul(value, nullptr, 0)));
        else if (kind == "table") allowed_table.insert(std::uint16_t(std::stoul(value, nullptr, 0)));
    }
    int failures = 0;
    std::set<std::string> present;
    for (const auto& entry : entries) present.insert(entry.name);
    for (const auto& name : expected) {
        if (!present.contains(name)) {
            std::cout << "FAIL no handler for " << name << '\n';
            ++failures;
        }
    }
    for (const auto& name : present) {
        if (!expected.contains(name)) {
            std::cout << "FAIL " << name << " is registered but not listed in " << check_file << '\n';
            ++failures;
        }
    }
    for (const auto& conflict : table.conflicts()) {
        std::cout << "FAIL duplicate " << conflict << '\n';
        ++failures;
    }
    for (const auto& overlap : overlaps) {
        if (overlap.differs && !allowed.contains(overlap.id)) {
            std::cout << "FAIL " << describe(overlap) << '\n';
            ++failures;
        }
    }
    for (const auto& [id, diff] : table_diffs) {
        if (!allowed_table.contains(id)) {
            std::cout << "FAIL table differs: " << diff << '\n';
            ++failures;
        }
    }
    std::cout << (failures ? "FAILED " : "OK ") << expected.size() << " handlers expected, " << present.size()
              << " registered, " << failures << " failures\n";
    return failures ? 1 : 0;
}

} // namespace client
