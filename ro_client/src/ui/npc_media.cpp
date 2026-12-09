#include "ui/npc_media.hpp"

#include "audio/audio.hpp"
#include "audio/bgm.hpp"

#include "ro/mp3_table.hpp"

#include <algorithm>
#include <iostream>

namespace npc_media {
namespace {

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint16_t(p[at] | (p[at + 1] << 8));
}
std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(p[at]) | (std::uint32_t(p[at + 1]) << 8) | (std::uint32_t(p[at + 2]) << 16) |
           (std::uint32_t(p[at + 3]) << 24);
}
// Bytes up to the first NUL (or the end of the field).
std::string c_string(std::span<const std::uint8_t> p, std::size_t at, std::size_t size) {
    std::string out;
    for (std::size_t i = at; i < at + size && i < p.size() && p[i]; ++i) out.push_back(char(p[i]));
    return out;
}

} // namespace

std::optional<NpcBgm> decode_npc_bgm(std::span<const std::uint8_t> packet) {
    if (packet.size() < 2) return std::nullopt;
    const auto id = u16(packet, 0);
    if (id == zc_play_npc_bgm) {
        if (packet.size() < 5) return std::nullopt;
        const std::size_t length = std::min<std::size_t>(u16(packet, 2), packet.size());
        if (length < 5) return std::nullopt;
        return NpcBgm{c_string(packet, 5, length - 5), packet[4]};
    }
    if (id == zc_play_npc_bgm_old) {
        if (packet.size() < 26) return std::nullopt;
        return NpcBgm{c_string(packet, 2, 24), 0};
    }
    return std::nullopt;
}

std::optional<NpcSound> decode_sound(std::span<const std::uint8_t> packet) {
    if (packet.size() < 35 || u16(packet, 0) != zc_sound) return std::nullopt;
    return NpcSound{c_string(packet, 2, 24), packet[26], u32(packet, 27), u32(packet, 31)};
}

std::string npc_bgm_file(std::string_view name) {
    std::string file(name);
    // NPC.js onBGM: /\.mp3$/i
    const auto ends_mp3 = [&] {
        if (file.size() < 4) return false;
        const auto tail = file.substr(file.size() - 4);
        return tail[0] == '.' && (tail[1] | 0x20) == 'm' && (tail[2] | 0x20) == 'p' && tail[3] == '3';
    };
    if (file.empty()) return {};
    if (!ends_mp3()) file += ".mp3";
    return ro::bgm_file_name(file);
}

} // namespace npc_media

bool NpcMedia::handle(std::span<const std::uint8_t> packet) {
    if (auto music = npc_media::decode_npc_bgm(packet)) {
        music_.push_back(std::move(*music));
        return true;
    }
    if (auto sound = npc_media::decode_sound(packet)) {
        sounds_.push_back(std::move(*sound));
        return true;
    }
    return false;
}

void NpcMedia::play(Bgm* bgm, Audio& audio, double now_ms, bool trace) {
    for (const auto& music : music_) {
        const auto file = npc_media::npc_bgm_file(music.name);
        if (trace) {
            std::cerr << "npc bgm \"" << music.name << "\" type " << int(music.play_type) << " -> "
                      << (file.empty() ? "(nothing)" : file) << (bgm ? "" : " (--no-bgm)") << '\n';
        }
        // BGM.play: the same file already playing is kept.
        if (bgm && !file.empty()) bgm->play(file);
    }
    music_.clear();
    for (const auto& sound : sounds_) {
        switch (sound.act) {
        case 0:
        case 1: {
            // SoundManager.play(fileName) without a volume: 1 (times the 0.5 preference).
            const bool played = audio.play(sound.name, 1.0f, now_ms);
            if (trace) {
                std::cerr << "npc sound " << sound.name << " act " << int(sound.act) << " unit " << sound.unit
                          << (played ? (audio.open() ? "" : " (no device)") : " (skipped)") << '\n';
            }
            break;
        }
        case 2: {
            const int stopped = audio.stop(sound.name);
            if (trace) std::cerr << "npc sound " << sound.name << " stop (" << stopped << " playing)\n";
            break;
        }
        default:
            if (trace) std::cerr << "npc sound " << sound.name << " act " << int(sound.act) << " ignored\n";
            break;
        }
    }
    sounds_.clear();
}
