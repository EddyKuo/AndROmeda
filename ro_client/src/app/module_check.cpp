// ro_client --list-modules [--check FILE] (refactor stage C,
// docs/9-archive/94-client-features/refactor.md §11): the feature modules, the order of
// each phase, the packet IDs each module's handle() may take, and checks on
// them. Runs without a window, a connection or the game files.
#include "app/client_module.hpp"

#include "net/online.hpp"
#include "net/online_dispatch.hpp"

#include <algorithm>
#include <fstream>
#include <functional>
#include <iostream>
#include <map>
#include <set>
#include <sstream>

namespace client {

namespace {

using ro::protocol::Bytes;

std::string hex(std::uint16_t id) { return ModuleClaims::hex(id); }

// A session without a connection, for feeding packets to the modules.
Online offline_session() {
    static const Options options{};
    return Online(options, ro::net::Ticket{}, nullptr);
}

// Each module's own handle() alone (not the adapter: no apply_fx, no window
// edits), for the probe below.
using Probe = std::function<bool(Online&, const Bytes&)>;
const std::map<std::string, Probe>& probes() {
    static const std::map<std::string, Probe> table{
        {"window_data", [](Online& o, const Bytes& p) { return o.window_data.handle(p); }},
        {"mail_refine", [](Online& o, const Bytes& p) { return o.mail_refine.handle(p); }},
        {"equip_misc", [](Online& o, const Bytes& p) { return o.equip_misc.handle(p, 0); }},
        {"shop_enchant", [](Online& o, const Bytes& p) { return o.shop_enchant.handle(p); }},
        {"companions", [](Online& o, const Bytes& p) { return o.companions.handle(p); }},
        {"world_info", [](Online& o, const Bytes& p) { return o.world_info.handle(p); }},
        {"partials", [](Online& o, const Bytes& p) { return o.partials.handle(p); }},
        {"extras", [](Online& o, const Bytes& p) { return o.extras.handle(p, 0); }},
        {"shops_inv", [](Online& o, const Bytes& p) { return o.shops_inv.handle(p); }},
        {"social", [](Online& o, const Bytes& p) { return o.social.handle(p); }},
        {"family", [](Online& o, const Bytes& p) { return o.family.handle(p); }},
        {"fx", [](Online& o, const Bytes& p) { return o.fx.handle(p); }},
        {"ranks", [](Online& o, const Bytes& p) { return o.ranks.handle(p, 0); }},
        {"memorial", [](Online& o, const Bytes& p) { return o.memorial.handle(p); }},
        {"bg_queue", [](Online& o, const Bytes& p) { return o.bg_queue.handle(p, 0); }},
    };
    return table;
}

// A packet of `size` zero bytes with the ID in front and the size in the
// length field (variable-length packets then read empty lists).
Bytes zero_packet(std::uint16_t id, std::size_t size = 2048) {
    Bytes packet(size, 0);
    packet[0] = std::uint8_t(id), packet[1] = std::uint8_t(id >> 8);
    packet[2] = std::uint8_t(size), packet[3] = std::uint8_t(size >> 8);
    return packet;
}

struct CheckFile {
    std::map<std::string, std::vector<std::string>> orders; // order PHASE NAME...
    std::set<std::tuple<std::uint16_t, std::string, std::string>> shared; // shared ID FIRST LATER
    std::map<std::string, std::string> findings; // finding NAME VALUE
};

bool read_check(const std::string& path, CheckFile& out) {
    std::ifstream file(path);
    if (!file) return false;
    std::string line;
    while (std::getline(file, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (const auto hash = line.find('#'); hash != std::string::npos) line.resize(hash);
        std::istringstream words(line);
        std::string kind;
        if (!(words >> kind)) continue;
        if (kind == "order") {
            std::string phase, name;
            words >> phase;
            auto& list = out.orders[phase];
            while (words >> name) list.push_back(name);
        } else if (kind == "shared") {
            std::string id, first, later;
            words >> id >> first >> later;
            out.shared.emplace(std::uint16_t(std::stoul(id, nullptr, 0)), first, later);
        } else if (kind == "finding") {
            std::string name, value;
            words >> name >> value;
            out.findings[name] = value;
        }
    }
    return true;
}

} // namespace

int list_modules(int argc, char** argv) {
    std::string check_file;
    for (int i = 0; i < argc; ++i) {
        const std::string arg = argv[i];
        if (arg == "--check" && i + 1 < argc) check_file = argv[++i];
        else {
            std::cerr << "usage: ro_client --list-modules [--check FILE]\n";
            return 2;
        }
    }
    int failures = 0;
    const auto fail = [&](const std::string& why) {
        std::cout << "FAIL " << why << '\n';
        ++failures;
    };

    // 1. Modules and phase orders (module_order() is what the loops walk).
    const auto& modules = client_modules();
    std::cout << "# " << modules.size() << " modules\n";
    std::set<std::string> names;
    for (const auto* module : modules) {
        if (!names.insert(std::string(module->name())).second) fail("module listed twice: " + std::string(module->name()));
        std::cout << "module " << module->name() << '\n';
    }
    const auto order_names = module_order_names();
    const auto& order = module_order();
    const std::map<std::string, const std::vector<const ClientModule*>*> built{
        {"observe", &order.observe},       {"claim", &order.claim},           {"drain", &order.drain},
        {"command", &order.command},       {"key", &order.key},               {"typing", &order.typing},
        {"text_input", &order.text_input}, {"contains", &order.contains},     {"mouse_down", &order.mouse_down},
        {"mouse_up", &order.mouse_up},     {"mouse_move", &order.mouse_move}, {"wheel", &order.wheel},
        {"bag_drop", &order.bag_drop},     {"draw_under", &order.draw_under}, {"draw", &order.draw},
    };
    for (const auto& [phase, list] : order_names) {
        std::cout << "order " << phase;
        for (const auto& name : list) std::cout << ' ' << name;
        std::cout << '\n';
        std::vector<std::string> walked;
        for (const auto* module : *built.at(phase)) walked.emplace_back(module->name());
        if (walked != list) fail("module_order()." + phase + " does not follow its name list");
        if (std::set<std::string>(list.begin(), list.end()).size() != list.size()) fail("a module twice in " + phase);
    }
    // bugfix 2 (bugfix.md §2): the phases that hit-test go top window first,
    // so each is the reverse of draw (later drawn = on top), keeping only
    // the modules in that phase.
    {
        std::vector<std::string> draw;
        for (const auto& [phase, list] : order_names) {
            if (phase == "draw") draw = list;
        }
        for (const auto& [phase, list] : order_names) {
            if (phase != "mouse_down" && phase != "wheel" && phase != "contains" && phase != "bag_drop") continue;
            std::vector<std::string> expected;
            for (auto it = draw.rbegin(); it != draw.rend(); ++it) {
                if (std::ranges::find(list, *it) != list.end()) expected.push_back(*it);
            }
            if (expected.size() != list.size()) fail(phase + " has a module draw does not have");
            else if (expected != list) {
                std::string want;
                for (const auto& name : expected) want += ' ' + name;
                fail(phase + " is not the reverse of draw (top first):" + want);
            }
        }
    }

    // 2. Claims: Online's handler table first, then every module's IDs in
    // the claim order, into one PacketDispatcher (packet_dispatcher.hpp). A
    // second registration of an ID is a conflict: the module never sees the
    // ID (Online's handler takes it) or sees it only when the earlier module
    // leaves it.
    ModuleClaims combined;
    for (const auto& entry : Online::dispatcher().entries()) combined.add(entry.id, nullptr, entry.name, "Online");
    std::vector<std::tuple<std::uint16_t, std::string, std::string>> conflicts; // ID, first owner, later one
    std::set<std::string> claimers;
    std::map<std::string, std::set<std::uint16_t>> claims_of;
    std::vector<ModuleClaims::Entry> listing;
    for (const auto* module : order.claim) {
        ModuleClaims own;
        module->register_packets(own);
        for (const auto& conflict : own.conflicts()) fail(std::string(module->name()) + " registers an ID twice: " + conflict);
        for (const auto& entry : own.entries()) {
            claims_of[entry.where].insert(entry.id);
            listing.push_back(entry);
            if (!combined.add(entry.id, nullptr, entry.name, entry.where)) {
                conflicts.emplace_back(entry.id, combined.find(entry.id)->where, entry.where);
            }
        }
        if (own.entries().empty()) fail(std::string(module->name()) + " is in the claim order but registers no ID");
        claimers.insert(std::string(module->name()));
    }
    for (const auto* module : modules) {
        ModuleClaims own;
        module->register_packets(own);
        if (!own.entries().empty() && !claimers.contains(std::string(module->name()))) {
            fail(std::string(module->name()) + " registers IDs but is not in the claim order");
        }
    }
    std::size_t module_ids = 0;
    for (const auto& [name, ids] : claims_of) module_ids += ids.size();
    std::cout << "# " << module_ids << " module claims in " << claims_of.size() << " modules (claim order)\n";
    for (const auto& entry : listing) std::cout << "claim " << hex(entry.id) << ' ' << entry.name << ' ' << entry.where << '\n';

    // 3. Probe: each module's handle() alone on a zero packet of every ID.
    // Taking an ID it does not register is a failure (the listing would be
    // wrong); a registered ID it leaves is "conditional" (it looks inside).
    std::map<std::string, std::set<std::uint16_t>> taken_by;
    for (const auto& [name, probe] : probes()) {
        if (!claimers.contains(name)) fail("probe for " + name + ", which is not in the claim order");
        auto session = offline_session();
        for (std::uint32_t id = 0; id <= 0xffff; ++id) {
            bool taken = false;
            try {
                taken = probe(session, zero_packet(std::uint16_t(id)));
            } catch (const std::exception&) {
                taken = true; // it started reading: the ID is its own
            }
            if (!taken) continue;
            taken_by[name].insert(std::uint16_t(id));
            if (!claims_of[name].contains(std::uint16_t(id))) fail(name + " takes " + hex(std::uint16_t(id)) + " but does not register it");
        }
    }
    for (const auto& name : claimers) {
        if (!probes().contains(name)) fail("no probe for " + name);
    }
    for (const auto& [name, ids] : claims_of) {
        for (const auto id : ids) {
            if (!taken_by[name].contains(id)) std::cout << "# conditional " << hex(id) << ' ' << name << " (leaves a zero packet)\n";
        }
    }

    // 4. Findings (refactor.md §11.6, fixed in bugfix.md §1): ZC_CONFIG
    // (02d9 type.L value.L) through the claim order as
    // Online::handle_unclaimed() walks it (0x02d9 has no handler in Online's
    // table): type 0 (equipment window) is equip_misc's, type 2 (pet
    // auto-feed) and 3 (homunculus auto-feed) must reach companions. Also
    // CompanionData on its own.
    std::map<std::string, std::string> findings;
    {
        const auto walk = [&](std::uint8_t type, Online& session) {
            const Bytes config{0xd9, 0x02, type, 0, 0, 0, 1, 0, 0, 0};
            World world;
            Character hero;
            const ClientModule::MapChange no_map_change = [](const std::string&) {};
            for (const auto* module : order.claim) {
                if (module->handle(session, config, world, hero, no_map_change)) return std::string(module->name());
            }
            return std::string("none");
        };
        auto session0 = offline_session();
        findings["zc_config_type0_taken_by"] = walk(0, session0);
        findings["zc_config_type0_show_equip"] = session0.equip_misc.show_equip == true ? "on" : "unset";
        auto session = offline_session();
        findings["zc_config_type2_taken_by"] = walk(2, session);
        findings["zc_config_type2_reaches_companions"] = session.companions.pet_autofeed.has_value() ? "yes" : "no";
        auto session3 = offline_session();
        findings["zc_config_type3_taken_by"] = walk(3, session3);
        findings["zc_config_type3_reaches_companions"] = session3.companions.homun_autofeed.has_value() ? "yes" : "no";
        auto session1 = offline_session();
        findings["zc_config_type1_taken_by"] = walk(1, session1);
        findings["zc_config_type1_call_flag"] = session1.equip_misc.call_flag == true ? "on" : "unset";
        auto session5 = offline_session();
        findings["zc_config_type5_taken_by"] = walk(5, session5);
        findings["zc_config_type5_hide_costumes"] = session5.equip_misc.hide_costumes == true ? "on" : "unset";
        const Bytes config{0xd9, 0x02, 2, 0, 0, 0, 1, 0, 0, 0};
        CompanionData alone;
        const bool alone_takes = alone.handle(config) && alone.pet_autofeed == true;
        findings["zc_config_type2_companions_alone"] = alone_takes ? "takes" : "leaves";
        for (const auto& [name, value] : findings) std::cout << "# finding " << name << ' ' << value << '\n';
    }

    for (const auto& [id, first, later] : conflicts) {
        std::cout << "# shared " << hex(id) << ' ' << first << ' ' << later
                  << (first == "Online" ? "  (the module never sees it)" : "") << '\n';
    }
    if (check_file.empty()) return failures ? 1 : 0;

    CheckFile expected;
    if (!read_check(check_file, expected)) {
        std::cerr << "cannot read " << check_file << '\n';
        return 2;
    }
    for (const auto& [phase, list] : order_names) {
        const auto found = expected.orders.find(phase);
        if (found == expected.orders.end()) fail("order " + phase + " is not in " + check_file);
        else if (found->second != list) fail("order " + phase + " differs from " + check_file);
    }
    for (const auto& [phase, list] : expected.orders) {
        if (std::ranges::none_of(order_names, [&](const auto& p) { return p.first == phase; })) {
            fail("order " + phase + " in " + check_file + " has no phase");
        }
    }
    for (const auto& [id, first, later] : conflicts) {
        if (first == "Online") fail(later + " registers " + hex(id) + ", which Online's handler table takes");
        else if (!expected.shared.contains({id, first, later})) {
            fail("shared " + hex(id) + ' ' + first + ' ' + later + " is not listed in " + check_file);
        }
    }
    for (const auto& item : expected.shared) {
        if (std::ranges::find(conflicts, item) == conflicts.end()) {
            fail("shared " + hex(std::get<0>(item)) + ' ' + std::get<1>(item) + ' ' + std::get<2>(item) + " no longer happens");
        }
    }
    for (const auto& [name, value] : expected.findings) {
        if (findings[name] != value) fail("finding " + name + " is " + findings[name] + ", " + check_file + " says " + value);
    }
    std::cout << (failures ? "FAILED " : "OK ") << modules.size() << " modules, " << order_names.size() << " phases, "
              << module_ids << " module claims, " << conflicts.size() << " shared IDs, " << failures << " failures\n";
    return failures ? 1 : 0;
}

} // namespace client
