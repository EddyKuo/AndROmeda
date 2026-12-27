// game_api: stable names for units and items across frames (266 §5, §13). Pure logic, main thread only.
#pragma once

#include <cstdint>
#include <map>
#include <optional>
#include <string>

namespace client::game_api {

// "unitId:firstSeenSeq". A unit that left sight and came back gets a new key, so an order for the old
// one can never hit whatever uses the id now. Units and floor items each have their own instance.
class UnitKeys {
public:
    const std::string& seen(std::uint32_t id) {
        auto [it, fresh] = keys_.try_emplace(id);
        if (fresh) it->second = std::to_string(id) + ":" + std::to_string(++next_);
        return it->second;
    }
    void lost(std::uint32_t id) { keys_.erase(id); }
    void clear() { keys_.clear(); } // map change, new session; numbering goes on
    [[nodiscard]] const std::string* key_of(std::uint32_t id) const {
        const auto it = keys_.find(id);
        return it == keys_.end() ? nullptr : &it->second;
    }
    [[nodiscard]] std::optional<std::uint32_t> id_of(const std::string& key) const {
        std::uint32_t id = 0;
        std::size_t i = 0;
        for (; i < key.size() && i < 10 && key[i] >= '0' && key[i] <= '9'; ++i) id = id * 10 + std::uint32_t(key[i] - '0');
        const auto* now = i ? key_of(id) : nullptr;
        return now && *now == key ? std::optional(id) : std::nullopt;
    }
    [[nodiscard]] const std::map<std::uint32_t, std::string>& all() const { return keys_; }

private:
    std::map<std::uint32_t, std::string> keys_;
    std::uint64_t next_ = 0;
};

} // namespace client::game_api
