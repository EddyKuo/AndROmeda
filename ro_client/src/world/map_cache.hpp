#pragma once

#include <map>
#include <memory>
#include <utility>

// What was read from the game's files and may be asked for again: the bodies
// of monsters and NPCs, the sprites of effects. Whoever goes from map to map
// for hours sees more and more of them, so what nobody holds and what was not
// asked for on this map and the two before it goes
// (tests/map_cache_test.cpp). Within a map nothing goes: no reading again
// while it is played.
inline constexpr unsigned maps_kept = 3;

template <class Key, class T>
class MapCache {
public:
    // Nothing: never asked for, or gone. A null pointer: asked for and not there.
    [[nodiscard]] const std::shared_ptr<T>* find(const Key& key) {
        const auto found = entries_.find(key);
        if (found == entries_.end()) return nullptr;
        found->second.map = map_;
        return &found->second.value;
    }
    const std::shared_ptr<T>& add(const Key& key, std::shared_ptr<T> value) {
        return entries_.insert_or_assign(key, Entry{std::move(value), map_}).first->second.value;
    }
    // At a change to another map. Pointers taken out of a shared_ptr are over.
    void next_map() {
        ++map_;
        std::erase_if(entries_, [&](const auto& entry) {
            return entry.second.value.use_count() <= 1 && map_ - entry.second.map >= maps_kept;
        });
    }
    [[nodiscard]] std::size_t size() const { return entries_.size(); }
    // Each that is there, for the log of what the client holds.
    template <class See>
    void each(See see) const {
        for (const auto& [key, entry] : entries_)
            if (entry.value) see(*entry.value);
    }

private:
    struct Entry {
        std::shared_ptr<T> value;
        unsigned map = 0; // the last one it was asked for on
    };
    std::map<Key, Entry> entries_;
    unsigned map_ = 0;
};
