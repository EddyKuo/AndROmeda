// --mount-check OUT.tsv: for every player class in the appearance table and
// each body variant it has, resolve the body each mount puts it in (the
// class mounts and the all-jobs mount, mount_body.hpp) against the mounted
// resources, and write one row per (class, variant, mount). No window.

#include "world/mount_check.hpp"

#include "world/mount_body.hpp"

#include "ro/appearance.hpp"
#include "ro/grf.hpp"

#include <filesystem>
#include <fstream>
#include <iostream>
#include <set>
#include <sstream>

namespace client {
namespace {

bool resolves(const ro::AppearanceDb& db, const ro::Vfs& files, ro::BodyVariant variant, std::uint32_t body,
              std::string& why) {
    ro::Appearance appearance{variant, {}, {}, {}};
    appearance.ids[std::size_t(ro::DollSlot::body)] = body;
    try {
        (void)db.resolve(files, appearance);
        return true;
    } catch (const std::exception& error) {
        why = error.what();
        return false;
    }
}

// Not classes a player is: the mounted and outfit bodies themselves
// (rathena mmo.hpp JOB_KNIGHT2 ..., JOB_WEDDING 22, JOB_XMAS 26 ..
// JOB_SUMMER2 30), the NPC-only JOB_GANGSI 4050 .. JOB_DARK_COLLECTOR 4052,
// and the body styles JOB_SECOND_JOB_START 4331 .. 4350 (LOOK_BODY2).
bool is_class(std::uint32_t job, const std::set<std::uint32_t>& mounted) {
    if (mounted.contains(job)) return false;
    if (job == 22 || (job >= 26 && job <= 31)) return false;
    if (job >= 4050 && job <= 4052) return false;
    if (job >= 4331 && job <= 4350) return false;
    return true;
}

} // namespace

int mount_check(const std::string& appearance_path, const ro::Vfs& files, const std::string& out_path) {
    std::ifstream file(std::filesystem::path(reinterpret_cast<const char8_t*>(appearance_path.c_str())),
                       std::ios::binary);
    if (!file) {
        std::cerr << "mount-check: cannot open the appearance table " << appearance_path << '\n';
        return 2;
    }
    std::stringstream json;
    json << file.rdbuf();
    const auto db = ro::AppearanceDb::from_json(json.str());

    std::set<std::uint32_t> mounted;
    for (const auto& job : db.jobs()) {
        for (const auto bit : mount_body::class_mount_options) {
            if (const auto to = mount_body::drawn_job(std::uint16_t(job.id), bit, false); to != job.id) mounted.insert(to);
        }
        if (const auto to = mount_body::drawn_job(std::uint16_t(job.id), 0, true); to != job.id) mounted.insert(to);
    }

    std::ofstream out(std::filesystem::path(reinterpret_cast<const char8_t*>(out_path.c_str())));
    out << "class\tname\tvariant\tmount\tbody\tstatus\tdetail\n";
    int classes = 0, ok = 0, missing = 0, no_mount = 0;
    for (const auto& job : db.jobs()) {
        if (!is_class(job.id, mounted)) continue;
        for (const auto variant : {ro::BodyVariant::male, ro::BodyVariant::female}) {
            const char* sex = variant == ro::BodyVariant::male ? "male" : "female";
            std::string why;
            if (!resolves(db, files, variant, job.id, why)) continue; // not this sex (Bard, Dancer...) or not in twRO
            ++classes;
            const auto row = [&](const char* mount, std::uint32_t body) {
                std::string detail;
                const bool good = resolves(db, files, variant, body, detail);
                (good ? ok : missing) += 1;
                out << job.id << '\t' << job.name << '\t' << sex << '\t' << mount << '\t' << body << '\t'
                    << (good ? "ok" : "missing") << '\t' << detail << '\n';
            };
            const auto all = mount_body::drawn_job(std::uint16_t(job.id), 0, true);
            if (all == job.id) {
                ++no_mount;
                out << job.id << '\t' << job.name << '\t' << sex << "\tall_riding\t" << job.id << "\tno_mount\t\n";
            } else {
                row("all_riding", all);
            }
            for (const auto bit : mount_body::class_mount_options) {
                if (const auto to = mount_body::drawn_job(std::uint16_t(job.id), bit, false); to != job.id) {
                    std::ostringstream name;
                    name << "option 0x" << std::hex << bit;
                    row(name.str().c_str(), to);
                }
            }
        }
    }
    std::cerr << "mount-check: " << classes << " class bodies, " << ok << " mounted bodies found, " << missing
              << " missing, " << no_mount << " classes without an all-jobs mount -> " << out_path << '\n';
    return missing || no_mount ? 1 : 0;
}

} // namespace client
