#pragma once

#include <cstddef>
#include <functional>
#include <list>
#include <map>
#include <utility>

// Keeps what was used last and lets go of the oldest once it weighs too much
// (tests/recent_cache_test.cpp). A value stays where it is until trim() or
// clear() drops it, so a reference lasts as long as neither is called.
template <class Key, class Value>
class RecentCache {
public:
    // Also makes it the last one to go. Nothing: not here.
    [[nodiscard]] Value* find(const Key& key) {
        const auto found = index_.find(key);
        if (found == index_.end()) return nullptr;
        entries_.splice(entries_.begin(), entries_, found->second);
        return &found->second->value;
    }

    // Only for a key that find() does not have.
    Value& add(const Key& key, Value value, std::size_t weight) {
        entries_.push_front({key, std::move(value), weight});
        index_[key] = entries_.begin();
        weight_ += weight;
        return entries_.front().value;
    }

    // Drops the oldest until all together weigh no more than this.
    void trim(std::size_t weight, const std::function<void(Value&)>& dropped = {}) {
        while (weight_ > weight && !entries_.empty()) {
            auto& oldest = entries_.back();
            if (dropped) dropped(oldest.value);
            weight_ -= oldest.weight;
            index_.erase(oldest.key);
            entries_.pop_back();
        }
    }

    void clear(const std::function<void(Value&)>& dropped = {}) {
        if (dropped)
            for (auto& entry : entries_) dropped(entry.value);
        entries_.clear();
        index_.clear();
        weight_ = 0;
    }

    [[nodiscard]] std::size_t size() const { return entries_.size(); }
    [[nodiscard]] std::size_t weight() const { return weight_; }

private:
    struct Entry {
        Key key;
        Value value;
        std::size_t weight;
    };
    std::list<Entry> entries_; // the last used first
    std::map<Key, typename std::list<Entry>::iterator> index_;
    std::size_t weight_ = 0;
};
