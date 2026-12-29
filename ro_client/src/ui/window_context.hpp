#pragma once

#include "windows/mail_refine_data.hpp"
#include "locale/fallback_names.hpp"
#include "windows/shop_enchant_data.hpp"
#include "windows/companion_data.hpp"
#include "windows/equip_misc_data.hpp"
#include "render/text.hpp"
#include "ui/window_data.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstddef>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <string>
#include <vector>

class WorldInfoData; // world_info_data.hpp
class PartialsData;  // partials_data.hpp
class SocialData;    // social_data.hpp
class MemorialData;  // memorial_data.hpp
class BgQueueData;   // bg_queue_data.hpp
namespace client::game_api {
class PluginHost; // host_api.hpp
}

// What the windows in game_windows.hpp read while drawing: the font, the
// server state (null offline), the bag and item names and icons.
struct WindowContext {
    const TextRenderer& text;
    WindowData* data = nullptr;
    const std::map<std::uint16_t, ro::protocol::InventoryItem>* inventory = nullptr;
    std::function<std::string(std::uint32_t)> item_name;
    std::function<const ro::TextureImage*(std::uint32_t)> item_icon;
    // PartialsDb::option: the text of a random option, %d for its value.
    std::function<std::string(int)> option_text;
    // RODEX mail and the refine UI (mail_refine_data.hpp; null offline).
    MailRefineData* mail = nullptr;
    CompanionData* companions = nullptr; // companion_data.hpp (null offline)
    EquipMiscData* equip_misc = nullptr; // equip_misc_data.hpp (null offline)
    // Cash shop, roulette, enchant, Laphine, cart and guild dialogs (shop_enchant_data.hpp; null offline).
    ShopEnchantData* shop = nullptr;
    // World map, navigation, achievements, bank, ... (world_info_data.hpp;
    // null offline) and a GRF file reader for their pictures.
    WorldInfoData* world = nullptr;
    std::function<std::optional<std::vector<std::byte>>(const std::string&)> read_file;
    // Announcements, pickups, whispers, Private Airship (partials_data.hpp; null offline).
    PartialsData* partials = nullptr;
    // Party, guild, titles, pets and other social packets (social_data.hpp; null offline).
    SocialData* social = nullptr;
    // Memorial Dungeon state (memorial_data.hpp; null offline).
    MemorialData* memorial = nullptr;
    // Battleground queue (bg_queue_data.hpp; null offline).
    BgQueueData* bg_queue = nullptr;
    // The plugin host (host_api.hpp; null: this run has no plugins).
    client::game_api::PluginHost* plugins = nullptr;

    [[nodiscard]] std::string name(std::uint32_t item_id) const {
        auto out = item_name ? item_name(item_id) : std::string{};
        return out.empty() ? fallback_names::item(item_id) : out;
    }
    [[nodiscard]] const ro::protocol::InventoryItem* item_at(std::uint16_t index) const {
        if (!inventory) return nullptr;
        const auto found = inventory->find(index);
        return found == inventory->end() ? nullptr : &found->second;
    }
};
