#pragma once

#include "ro/protocol.hpp"

#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <vector>

class Audio;
class Bgm;

// Music and sounds an NPC script asks for (rathena script commands playBGM /
// playBGMall and soundeffect / soundeffectall).
//
// Packets at PACKETVER 20260219 (rathena/src/map/packets_struct.hpp):
//   0x0b8c ZC_PLAY_NPC_BGM (PACKETVER_MAIN_NUM >= 20220504): type.W len.W
//          playType.B bgm[] (NUL-terminated, length varies). rathena always
//          sends playType 0 ("send loop for the time being",
//          rathena/src/map/clif.cpp clif_playBGM).
//   0x07fe ZC_PLAY_NPC_BGM (older clients): type.W bgm[24]. roBrowserLegacy
//          only knows this one (src/Network/PacketStructure.js).
//   0x01d3 ZC_SOUND: type.W name[24] act.B term.L AID.L (35 bytes).
// Handling: roBrowserLegacy/src/Engine/MapEngine/NPC.js onBGM (adds ".mp3"
// when missing, then BGM.play) and onSound (act 0 and 1 play once, 2 stops
// that sound; term and the NPC's position are not used).
namespace npc_media {

inline constexpr std::uint16_t zc_play_npc_bgm = 0x0b8c;
inline constexpr std::uint16_t zc_play_npc_bgm_old = 0x07fe;
inline constexpr std::uint16_t zc_sound = 0x01d3;

struct NpcBgm {
    std::string name;           // as sent ("01", "bgm\\08.mp3", ...)
    std::uint8_t play_type = 0; // 0x0b8c only; 0 = loop (rathena)
};

struct NpcSound {
    std::string name; // under data/wav/
    std::uint8_t act = 0;
    std::uint32_t term = 0, unit = 0;
};

[[nodiscard]] std::optional<NpcBgm> decode_npc_bgm(std::span<const std::uint8_t> packet);
[[nodiscard]] std::optional<NpcSound> decode_sound(std::span<const std::uint8_t> packet);

// NPC.js onBGM: name + ".mp3" unless it already ends in .mp3 (any case),
// then BGM.js play's folder stripping (ro::bgm_file_name). "" = nothing to play.
[[nodiscard]] std::string npc_bgm_file(std::string_view name);

} // namespace npc_media

// Collects the packets above as Online::handle sees them; the main loop
// plays them (play()).
class NpcMedia {
public:
    // Returns false when the packet is none of the three.
    bool handle(std::span<const std::uint8_t> packet);
    // Starts the music on bgm (may be null: --no-bgm) and plays or stops the
    // sounds on audio. trace prints one line per request.
    void play(Bgm* bgm, Audio& audio, double now_ms, bool trace);
    // Drops what is still queued (reconnect).
    void clear() {
        music_.clear();
        sounds_.clear();
    }

private:
    std::vector<npc_media::NpcBgm> music_;
    std::vector<npc_media::NpcSound> sounds_;
};
