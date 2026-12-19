// UnitModels: the Granny models of the jobs that have one (318-gr2.md), read once
// per file and shared by every unit of those jobs, like ActorSprites.
#pragma once

#include "ro/appearance.hpp"
#include "ro/grf.hpp"
#include "world/unit_model.hpp"

#include <cstdint>
#include <iostream>
#include <map>
#include <memory>
#include <string>

namespace client {

class UnitModels {
public:
    // The job's model, or nullptr when it has none, the file is missing or it
    // does not parse (the unit is then drawn as a marker).
    std::shared_ptr<const unit_model::Prepared> get(const ro::AppearanceDb& db, const ro::Vfs& files,
                                                    std::uint32_t job) {
        if (const auto found = jobs_.find(job); found != jobs_.end()) return found->second;
        return jobs_[job] = load(files, db.actor_model(job));
    }

    // A model by its path in the archives (--gr2-preview).
    std::shared_ptr<const unit_model::Prepared> load(const ro::Vfs& files, const std::string& path) {
        if (path.empty()) return nullptr;
        if (const auto found = files_.find(path); found != files_.end()) return found->second;
        std::shared_ptr<const unit_model::Prepared> prepared;
        try {
            const auto bytes = files.read(path);
            if (!bytes) throw std::runtime_error("not found");
            const auto* data = reinterpret_cast<const std::uint8_t*>(bytes->data());
            auto model = unit_model::prepare(ro::gr2::read_model({data, bytes->size()}), path);
            using unit_model::Action;
            for (const auto action : {Action::move, Action::attack, Action::damage, Action::dead}) {
                const auto bank = unit_model::bank_path(path, action);
                const auto raw = files.read(bank);
                if (!raw) continue; // that action plays the model's own animation
                try {
                    const auto* bank_data = reinterpret_cast<const std::uint8_t*>(raw->data());
                    auto read = ro::gr2::read_model({bank_data, raw->size()}, true);
                    if (!read.animations.empty()) model.actions[action] = std::move(read.animations.front());
                } catch (const std::exception& error) {
                    std::cerr << "unit model " << bank << ": " << error.what() << '\n';
                }
            }
            prepared = std::make_shared<const unit_model::Prepared>(std::move(model));
        } catch (const std::exception& error) {
            std::cerr << "unit model " << path << ": " << error.what() << '\n';
        }
        return files_[path] = prepared;
    }

private:
    std::map<std::uint32_t, std::shared_ptr<const unit_model::Prepared>> jobs_;
    std::map<std::string, std::shared_ptr<const unit_model::Prepared>> files_;
};

} // namespace client
