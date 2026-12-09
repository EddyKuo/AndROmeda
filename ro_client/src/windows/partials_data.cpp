#include "windows/partials_data.hpp"

#include "ui/ui_polish.hpp"

#include <algorithm>
#include <cctype>
#include <cstring>

using namespace partials;
using ro::protocol::Bytes;

namespace {

std::uint16_t id_of(std::span<const std::uint8_t> p) { return p.size() < 2 ? 0 : std::uint16_t(p[0] | (p[1] << 8)); }

// PrivateMessage.js onPrivateMessage: msg.replace(/\|\d{2}/, '') (the
// first "|NN" only).
std::string strip_pipe_code(std::string text) {
    for (std::size_t i = 0; i + 2 < text.size(); ++i) {
        if (text[i] == '|' && std::isdigit(static_cast<unsigned char>(text[i + 1])) &&
            std::isdigit(static_cast<unsigned char>(text[i + 2]))) {
            text.erase(i, 3);
            break;
        }
    }
    return text;
}

} // namespace

void PartialsData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // sizeof PACKET_CZ_PRIVATE_AIRSHIP_REQUEST (2 + 16 + 4, ItemID 4 bytes at
    // PACKETVER_MAIN_NUM >= 20181121) and PACKET_ZC_PRIVATE_AIRSHIP_RESPONSE.
    lengths.set(cz_private_airship_request, 22);
    lengths.set(zc_private_airship_response, 6);
}

void PartialsData::observe(std::span<const std::uint8_t> packet, double now_ms) {
    using namespace ro::protocol;
    const auto id = id_of(packet);
    try {
        if (id == zc_broadcast || id == zc_broadcast2) {
            // Main.js onGlobalAnnounce: the packet's colour, else "blue"
            // (#00FFFF) or "ssss" (#FFFF00) prefixes, else yellow #FFFF00.
            auto line = decode_chat(packet);
            ro::Rgba color{255, 255, 0, 255};
            if (line.color) {
                color = {std::uint8_t(line.color >> 16), std::uint8_t(line.color >> 8), std::uint8_t(line.color), 255};
            } else if (line.text.starts_with("blue")) {
                color = {0, 255, 255, 255};
                line.text.erase(0, 4);
            } else if (line.text.starts_with("ssss")) {
                line.text.erase(0, 4);
            }
            announce = Announce{line.text, color, now_ms};
            ++announce_version;
        } else if (id == zc_item_pickup_ack) {
            const auto got = decode_pickup_result(packet);
            if (got.result == 0) {
                obtained = Obtained{got.as_item(), got.amount, now_ms};
                obtained->item.refine = got.item.refine;
                obtained->item.cards = got.item.cards;
                obtained->item.grade = got.item.grade;
                ++obtained_version;
            }
        } else if (id == zc_whisper && whisper_boxes) {
            const auto heard = decode_whisper(packet);
            if (!takes_whisper_from(heard.from)) return; // ui-polish: open1to1Stranger / Friend
            // PrivateMessage.js: WhisperBox.addText(sender, sender + ' : ' + msg, '#b5deef').
            whisper_lines_.push_back({heard.from, heard.from + " : " + strip_pipe_code(heard.text),
                                      ro::Rgba{0xb5, 0xde, 0xef, 255}, true});
        } else if (id == zc_ack_whisper) {
            // onPrivateMessageSent: result 0 puts "<own name> : msg" (#ffff00)
            // in the box; failures stay in the chat box (main.cpp).
            const auto result = decode_whisper_result(packet);
            if (!pending_.empty()) {
                const auto sent = pending_.front();
                pending_.pop_front();
                if (result == 0 && takes_whisper_from(sent.to)) {
                    whisper_lines_.push_back({sent.to, self_name + " : " + sent.text, ro::Rgba{255, 255, 0, 255}, false});
                }
            }
        }
    } catch (const ro::protocol::ProtocolError&) {
        // A short packet: main.cpp's own decoding reports it.
    }
}

bool PartialsData::handle(std::span<const std::uint8_t> packet) {
    if (id_of(packet) != zc_private_airship_response) return false;
    // PrivateAirship.js onResponse: 0 closes the window, else a notice line.
    airship_result = packet.size() >= 6 ? int(packet[2] | (packet[3] << 8) | (packet[4] << 16) | (packet[5] << 24)) : 1;
    airship_sent_ms_ = -1;
    ++airship_version;
    return true;
}

bool PartialsData::takes_whisper_from(const std::string& name) const {
    if (!whisper_boxes) return false;
    return ui_polish::whisper_to_box(open_boxes.contains(name), is_friend && is_friend(name), open_friend,
                                     open_stranger);
}

void PartialsData::whisper(const std::string& to, const std::string& text) {
    if (to.empty() || text.empty()) return;
    try {
        outbox_.push_back(ro::protocol::encode_whisper(to, text));
        pending_.push_back({to, text});
    } catch (const ro::protocol::ProtocolError&) {
        notices_.push_back({"name too long: " + to, ro::Rgba{255, 120, 120, 255}});
    }
}

void PartialsData::airship(const std::string& map, std::uint32_t item, double now_ms) {
    // PrivateAirship.sendRequest: mapName = target + ".gat", ItemID.
    Bytes b(22, 0);
    b[0] = std::uint8_t(cz_private_airship_request), b[1] = std::uint8_t(cz_private_airship_request >> 8);
    const std::string name = map + ".gat";
    std::memcpy(b.data() + 2, name.data(), std::min<std::size_t>(name.size(), 15));
    for (int i = 0; i < 4; ++i) b[std::size_t(18 + i)] = std::uint8_t(item >> (8 * i));
    outbox_.push_back(std::move(b));
    airship_sent_ms_ = now_ms;
    airship_result = -1;
}
