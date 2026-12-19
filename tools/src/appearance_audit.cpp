// Checks that every character and every item in an appearance table can be
// drawn: each referenced SPR/ACT/PAL parses, ACT layers point at existing
// images, every job and sex composes a non-empty paper doll in all eight
// directions, and every item resolves to a sprite for at least one job.
// Writes a tab-separated item report for review.

#include "ro/appearance.hpp"
#include "ro/sprite_raster.hpp"
#include "utf8_args.hpp"

#include <nlohmann/json.hpp>

#include <algorithm>
#include <array>
#include <fstream>
#include <iostream>
#include <map>
#include <set>
#include <sstream>
#include <string>

namespace {

using Json = nlohmann::json;

void usage(std::ostream& out) {
    out << "Usage: ro_appearance_audit APPEARANCE.json REPORT.tsv ARCHIVE_OR_DIRECTORY...\n"
           "Sources are mounted in increasing priority, like ro_studio and ro_client.\n";
}

const char* slot_name(ro::DollSlot slot) {
    constexpr std::array<const char*, static_cast<std::size_t>(ro::DollSlot::count)> names{
        "body", "head", "hat_middle", "hat_top", "hat_bottom", "robe", "shield", "weapon", "weapon_effect",
        "weapon_trail"};
    return names[static_cast<std::size_t>(slot)];
}

struct FileCheck {
    std::size_t pairs = 0, failed = 0, empty_actions = 0, bad_layers = 0, palettes = 0, bad_palettes = 0;
    std::vector<std::string> failures;
};

// Parses every SPR/ACT pair and PAL the table references.
FileCheck check_files(const Json& table, const ro::Vfs& files) {
    FileCheck result;
    std::set<std::pair<std::string, std::string>> pairs;
    for (const auto& part : table.at("parts")) pairs.emplace(part.at("spr"), part.at("act"));
    for (const auto& [spr_path, act_path] : pairs) {
        ++result.pairs;
        try {
            const auto spr = files.read(spr_path);
            const auto act = files.read(act_path);
            if (!spr || !act) throw std::runtime_error("missing file");
            const auto sprite = ro::read_spr(*spr);
            const auto animation = ro::read_act(*act);
            for (const auto& action : animation.actions) {
                if (action.frames.empty()) ++result.empty_actions;
                for (const auto& frame : action.frames) {
                    for (const auto& layer : frame.layers) {
                        const auto count = layer.true_color ? sprite.true_color.size() : sprite.indexed.size();
                        if (layer.image >= 0 && std::size_t(layer.image) >= count) ++result.bad_layers;
                    }
                }
            }
        } catch (const std::exception& error) {
            ++result.failed;
            result.failures.push_back(spr_path + " / " + act_path + ": " + error.what());
        }
    }
    std::set<std::string> palettes;
    for (const auto& entry : table.value("palettes", Json::array())) palettes.insert(entry.at("pal"));
    for (const auto& path : palettes) {
        ++result.palettes;
        try {
            const auto bytes = files.read(path);
            if (!bytes) throw std::runtime_error("missing file");
            (void)ro::read_pal(*bytes);
        } catch (const std::exception& error) {
            ++result.bad_palettes;
            result.failures.push_back(path + ": " + error.what());
        }
    }
    return result;
}

std::size_t drawn(const ro::ResolvedAppearance& doll, std::size_t action, unsigned direction,
                  std::optional<std::uint32_t> asset = std::nullopt, std::size_t frame = 0) {
    ro::DollPose pose;
    pose.base_action = action;
    pose.character_direction = direction;
    pose.fixed_frame = frame;
    std::size_t count = 0;
    for (const auto& command : doll.compose(pose)) {
        if (!asset || command.asset == *asset) ++count;
    }
    return count;
}

ro::RasterImage raster(const ro::ResolvedAppearance& doll, std::size_t action, unsigned direction) {
    ro::DollPose pose;
    pose.base_action = action;
    pose.character_direction = direction;
    pose.fixed_frame = 0;
    const auto commands = doll.compose(pose);
    return ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
        return asset < doll.assets.size() ? &doll.assets[asset].sprite : nullptr;
    });
}

// Head style that resolves for this body (Doram and human tables differ).
std::optional<std::uint32_t> head_for(const ro::AppearanceDb& db, ro::BodyVariant variant, std::uint32_t body) {
    for (std::uint32_t style : {1u, 2u, 0u}) {
        if (db.has_part(ro::DollSlot::head, variant, style, body)) return style;
    }
    return std::nullopt;
}

} // namespace

int main(int raw_argc, char** raw_argv) try {
    const auto args = ro_tools::utf8_arguments(raw_argc, raw_argv);
    if (args.size() < 4) {
        usage(std::cerr);
        return 2;
    }
    const auto u8path = [](const std::string& text) { return ro_tools::utf8_path(text); };
    std::ifstream input(u8path(args[1]), std::ios::binary);
    if (!input) throw std::runtime_error("Cannot open " + args[1]);
    std::stringstream text;
    text << input.rdbuf();
    if (input.bad()) throw std::runtime_error("Cannot read " + args[1]);
    const auto table = Json::parse(text.str());
    const auto db = ro::AppearanceDb::from_json(text.str());
    ro::Vfs files;
    for (std::size_t i = 3; i < args.size(); ++i) {
        const auto path = u8path(args[i]);
        if (std::filesystem::is_directory(path)) files.mount_directory(path);
        else files.mount(ro::GrfArchive(path));
    }
    int status = 0;

    // 1. Files.
    const auto file_check = check_files(table, files);
    std::cout << "SPR/ACT pairs: " << file_check.pairs << ", failed " << file_check.failed
              << ", actions without frames " << file_check.empty_actions << ", layers pointing past the image list "
              << file_check.bad_layers << "\nPAL files: " << file_check.palettes << ", failed "
              << file_check.bad_palettes << '\n';
    for (const auto& failure : file_check.failures) std::cout << "  " << failure << '\n';
    if (file_check.failed || file_check.bad_palettes) status = 1;

    // 2. Every job and sex: body + head, idle and walk, eight directions.
    std::size_t bodies = 0, body_failures = 0;
    std::vector<std::pair<std::uint32_t, ro::BodyVariant>> bodies_ok;
    for (const auto& job : db.jobs()) {
        for (const auto variant : {ro::BodyVariant::female, ro::BodyVariant::male}) {
            if (!db.has_part(ro::DollSlot::body, variant, job.id, job.id)) continue;
            ++bodies;
            std::string problem;
            try {
                ro::Appearance appearance{variant, {}, {}, {}};
                appearance.ids[std::size_t(ro::DollSlot::body)] = job.id;
                appearance.ids[std::size_t(ro::DollSlot::head)] = head_for(db, variant, job.id);
                const auto doll = db.resolve(files, appearance);
                if (!doll.skipped.empty()) problem = "head skipped: " + doll.skipped.front().reason;
                for (std::size_t action : {0u, 1u}) {
                    for (unsigned direction = 0; direction < 8 && problem.empty(); ++direction) {
                        const auto image = raster(doll, action, direction);
                        const bool visible = std::ranges::any_of(image.image.pixels, [](const ro::Rgba& p) { return p[3]; });
                        if (!visible) {
                            problem = "empty image, action " + std::to_string(action) + " direction " +
                                      std::to_string(direction);
                        }
                    }
                }
            } catch (const std::exception& error) {
                problem = error.what();
            }
            if (problem.empty()) {
                bodies_ok.emplace_back(job.id, variant);
            } else {
                ++body_failures;
                std::cout << "  job " << job.id << ' ' << job.name << (variant == ro::BodyVariant::male ? " male" : " female")
                          << ": " << problem << '\n';
            }
        }
    }
    std::cout << "Characters (job x sex): " << bodies << ", drawn in all 8 directions " << bodies_ok.size()
              << ", failed " << body_failures << '\n';
    if (body_failures) status = 1;

    // 3. Every item.
    std::ofstream report(u8path(args[2]), std::ios::binary);
    if (!report) throw std::runtime_error("Cannot write the report " + args[2]);
    report << "item_id\tname\tclass_num\tslot\tslot_source\tcharacters\tstatus\n";
    std::map<std::string, std::size_t> totals;
    const auto max_robe = db.highest_id(ro::DollSlot::robe);
    constexpr ro::DollSlot guess_slots[]{ro::DollSlot::hat_top, ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom,
                                         ro::DollSlot::robe, ro::DollSlot::weapon, ro::DollSlot::shield};
    for (const auto& [item_id, item] : db.items()) {
        // Only the slot it is drawn in; a top+middle hat never draws as a middle one.
        std::vector<ro::DollSlot> slots;
        if (const auto drawn = ro::drawn_slot(item)) slots.push_back(*drawn);
        std::string source = "item_db";
        if (slots.empty()) {
            if (item.view_id == 0) continue; // not equipment, or drawn by nothing
            source = "guessed";
            for (const auto slot : guess_slots) {
                for (const auto& [body, variant] : bodies_ok) {
                    if (db.equip_id(slot, item_id, variant, body)) {
                        slots.push_back(slot);
                        break;
                    }
                }
                // The three hat slots share one table; report the first match only.
                if (!slots.empty()) break;
            }
            if (slots.empty()) {
                report << item_id << '\t' << item.display_name << '\t' << item.view_id << "\t?\tnone\t0\tno_sprite\n";
                ++totals["no_sprite"];
                continue;
            }
        }
        for (const auto slot : slots) {
            std::size_t characters = 0;
            std::optional<std::pair<std::uint32_t, ro::BodyVariant>> sample;
            for (const auto& [body, variant] : bodies_ok) {
                if (db.equip_id(slot, item_id, variant, body)) {
                    ++characters;
                    if (!sample) sample = std::pair{body, variant};
                }
            }
            std::string state;
            auto draw_slot = slot;
            if (characters == 0 && slot == ro::DollSlot::robe && item.view_id > max_robe) {
                // Inference: some twRO costume garments carry a ClassNum past
                // the end of the robe table that names a headgear sprite
                // (e.g. 420234, ClassNum 2412 = _C_Festival_Stalls). Report
                // the headgear slot that can draw it.
                for (const auto other : {ro::DollSlot::hat_top, ro::DollSlot::hat_middle, ro::DollSlot::hat_bottom}) {
                    for (const auto& [body, variant] : bodies_ok) {
                        if (db.equip_id(other, item_id, variant, body)) {
                            ++characters;
                            if (!sample) sample = std::pair{body, variant};
                        }
                    }
                    if (characters) {
                        draw_slot = other;
                        break;
                    }
                }
            }
            if (characters == 0) {
                state = item.view_id == 0 ? "class_num_0" : "no_sprite";
            } else {
                // Draw it on one character and look for its layers in any action.
                try {
                    ro::Appearance appearance{sample->second, {}, {}, {}};
                    appearance.ids[std::size_t(ro::DollSlot::body)] = sample->first;
                    appearance.ids[std::size_t(draw_slot)] =
                        db.equip_id(draw_slot, item_id, sample->second, sample->first);
                    const auto doll = db.resolve(files, appearance);
                    if (!doll.skipped.empty()) throw std::runtime_error(doll.skipped.front().reason);
                    const auto& art = doll.assets.back();
                    // Some official sprites draw nothing at all (every ACT
                    // layer is image -1, e.g. knuckles); the client shows no
                    // equipment for them either.
                    bool visible = false;
                    for (const auto& action : art.animation.actions) {
                        for (const auto& frame : action.frames) {
                            for (const auto& layer : frame.layers) {
                                const auto count = layer.true_color ? art.sprite.true_color.size()
                                                                    : art.sprite.indexed.size();
                                visible = visible || (layer.image >= 0 && std::size_t(layer.image) < count);
                            }
                        }
                    }
                    if (!visible) {
                        state = "blank_in_data";
                    } else {
                        // The composer must emit the part in some action.
                        const auto asset = std::uint32_t(doll.assets.size() - 1);
                        const auto actions = std::max<std::size_t>(art.animation.actions.size() / 8, 1);
                        bool found = false;
                        // Every frame: a part whose frame 0 is image -1 but
                        // later frames draw is still composed (fixed_frame is
                        // taken modulo the part's frame count, paperdoll.cpp
                        // frame_index).
                        for (std::size_t action = 0; action < actions && !found; ++action) {
                            for (unsigned direction = 0; direction < 8 && !found; ++direction) {
                                const auto index = action * 8 + direction;
                                const auto frames = index < art.animation.actions.size()
                                                        ? std::max<std::size_t>(
                                                              art.animation.actions[index].frames.size(), 1)
                                                        : 1;
                                for (std::size_t frame = 0; frame < frames && !found; ++frame) {
                                    found = drawn(doll, action, direction, asset, frame) > 0;
                                }
                            }
                        }
                        state = !found ? "not_composed" : draw_slot == slot ? "ok"
                                                                       : std::string("drawn_as_") + slot_name(draw_slot);
                    }
                } catch (const std::exception& error) {
                    state = std::string("error: ") + error.what();
                }
            }
            // Names and error texts must not split the TSV row.
            const auto field = [](std::string text) {
                std::replace_if(text.begin(), text.end(), [](char c) { return c == '\t' || c == '\r' || c == '\n'; },
                                ' ');
                return text;
            };
            report << item_id << '\t' << field(item.display_name) << '\t' << item.view_id << '\t' << slot_name(slot)
                   << '\t' << source << '\t' << characters << '\t' << field(state) << '\n';
            ++totals[state.starts_with("error") ? std::string("error") : state];
            if (state.starts_with("error") || state == "not_composed") status = 1;
        }
    }
    report.flush();
    if (!report) throw std::runtime_error("Cannot write the report " + args[2]);
    std::cout << "Items by status:";
    for (const auto& [state, count] : totals) std::cout << ' ' << state << '=' << count;
    std::cout << "\nReport: " << args[2] << '\n';
    return status;
} catch (const std::exception& error) {
    std::cerr << "ro_appearance_audit: " << error.what() << '\n';
    return 1;
}
