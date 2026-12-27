#include "game_api/item_fingerprint.hpp"

#include <array>
#include <cstdint>

namespace client::game_api {

std::string item_fingerprint(const ro::protocol::InventoryItem& item) {
    std::uint64_t hash = 0xcbf29ce484222325; // FNV-1a, 64 bit
    const auto add = [&hash](std::uint64_t value) {
        for (int i = 0; i < 8; ++i) {
            hash = (hash ^ (value >> (8 * i) & 0xff)) * 0x100000001b3;
        }
    };
    add(item.item_id);
    add(item.refine);
    add(item.grade);
    for (const auto card : item.cards) add(card);
    add(item.option_count);
    for (std::size_t i = 0; i < item.option_count && i < item.options.size(); ++i) {
        add(std::uint16_t(item.options[i].index));
        add(std::uint16_t(item.options[i].value));
        add(item.options[i].param);
    }
    add(item.bind_on_equip);
    add(item.damaged);
    add(item.identified);
    add(std::uint32_t(item.expire_time));
    std::string out(16, '0');
    for (std::size_t i = 0; i < out.size(); ++i) out[out.size() - 1 - i] = "0123456789abcdef"[hash >> (4 * i) & 0xf];
    return out;
}

} // namespace client::game_api
