// ItemSprites (moved out of main.cpp: refactor stage A).
#pragma once

#include "ro/appearance.hpp"

#include <cstdint>
#include <iostream>
#include <map>
#include <memory>

namespace client {

class ItemSprites {
public:
    std::shared_ptr<const ro::ResolvedAppearance> get(const ro::AppearanceDb& db, const ro::Vfs& files,
                                                      std::uint32_t item_id) {
        if (const auto found = cache_.find(item_id); found != cache_.end()) return found->second;
        std::shared_ptr<const ro::ResolvedAppearance> doll;
        try {
            doll = std::make_shared<const ro::ResolvedAppearance>(db.resolve_item(files, item_id));
        } catch (const std::exception& error) {
            std::cerr << "item " << item_id << ": " << error.what() << '\n';
        }
        cache_.emplace(item_id, doll);
        return doll;
    }

    [[nodiscard]] std::size_t size() const { return cache_.size(); }

private:
    std::map<std::uint32_t, std::shared_ptr<const ro::ResolvedAppearance>> cache_;
};

} // namespace client
