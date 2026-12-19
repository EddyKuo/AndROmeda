// ActorSprites (moved out of main.cpp: refactor stage A).
#pragma once

#include "ro/appearance.hpp"

#include <cstdint>
#include <iostream>
#include <map>
#include <memory>

namespace client {

// Body-only dolls of NPCs and monsters, shared by every unit of the same job.
class ActorSprites {
public:
    std::shared_ptr<const ro::ResolvedAppearance> get(const ro::AppearanceDb& db, const ro::Vfs& files,
                                                      std::uint32_t job) {
        if (const auto found = cache_.find(job); found != cache_.end()) return found->second;
        std::shared_ptr<const ro::ResolvedAppearance> doll;
        if (db.has_actor(job)) {
            try {
                doll = std::make_shared<const ro::ResolvedAppearance>(db.resolve_actor(files, job));
            } catch (const std::exception& error) {
                std::cerr << "actor " << job << ": " << error.what() << '\n';
            }
        } else {
            std::cerr << "actor " << job << ": not in the appearance table\n";
        }
        cache_.emplace(job, doll);
        return doll;
    }

private:
    std::map<std::uint32_t, std::shared_ptr<const ro::ResolvedAppearance>> cache_;
};

} // namespace client
