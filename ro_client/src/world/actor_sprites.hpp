// ActorSprites (moved out of main.cpp: refactor stage A).
#pragma once

#include "ro/appearance.hpp"

#include <cstdint>
#include <iostream>
#include <map>
#include <memory>
#include <string>
#include <utility>

namespace client {

// Body-only dolls of NPCs and monsters, shared by every unit of the same job
// (and, for a pet, of the same accessory animation).
class ActorSprites {
public:
    std::shared_ptr<const ro::ResolvedAppearance> get(const ro::AppearanceDb& db, const ro::Vfs& files,
                                                      std::uint32_t job, const std::string& act = {}) {
        if (const auto found = cache_.find({job, act}); found != cache_.end()) return found->second;
        std::shared_ptr<const ro::ResolvedAppearance> doll;
        if (db.has_actor(job)) {
            try {
                doll = std::make_shared<const ro::ResolvedAppearance>(db.resolve_actor(files, job, act));
            } catch (const std::exception& error) {
                std::cerr << "actor " << job << ": " << error.what() << '\n';
                if (!act.empty()) doll = get(db, files, job); // Pet.js: no accessory file, the pet's own .act
            }
        } else {
            std::cerr << "actor " << job << ": not in the appearance table\n";
        }
        cache_.emplace(std::pair{job, act}, doll);
        return doll;
    }

private:
    std::map<std::pair<std::uint32_t, std::string>, std::shared_ptr<const ro::ResolvedAppearance>> cache_;
};

} // namespace client
