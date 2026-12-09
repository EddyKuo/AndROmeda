#include "ro/char_manage.hpp"

#include <algorithm>
#include <cstring>

namespace ro::protocol {
namespace {

std::uint16_t get16(std::span<const std::uint8_t> p, std::size_t at) { return std::uint16_t(p[at] | p[at + 1] << 8); }
std::uint32_t get32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(get16(p, at)) | std::uint32_t(get16(p, at + 2)) << 16;
}
void put16(Bytes& b, std::size_t at, std::uint16_t v) {
    b[at] = std::uint8_t(v);
    b[at + 1] = std::uint8_t(v >> 8);
}
void put32(Bytes& b, std::size_t at, std::uint32_t v) {
    put16(b, at, std::uint16_t(v));
    put16(b, at + 2, std::uint16_t(v >> 16));
}

constexpr std::size_t accept_enter_header = 27; // char_select.cpp

} // namespace

CharAddons decode_char_addons(std::span<const std::uint8_t> r) {
    CharAddons addons;
    if (r.size() < character_info_size) return addons;
    addons.name_changed = std::int16_t(get16(r, addon_name_changed));
    addons.slot_moves = std::int32_t(get32(r, addon_slot_moves));
    addons.renames = std::int32_t(get32(r, addon_renames));
    return addons;
}

std::vector<CharAddons> decode_list_addons(std::span<const std::uint8_t> p) {
    std::vector<CharAddons> out;
    if (p.size() < 4) return out;
    const std::size_t length = std::min<std::size_t>(get16(p, 2), p.size());
    for (std::size_t at = accept_enter_header; at + character_info_size <= length; at += character_info_size) {
        out.push_back(decode_char_addons(p.subspan(at, character_info_size)));
    }
    return out;
}

Bytes encode_rename(std::uint32_t char_id, std::string_view new_name) {
    if (new_name.size() >= 24) throw ProtocolError("character name longer than 23 bytes");
    Bytes b(30);
    put16(b, 0, ch_req_change_charactername);
    put32(b, 2, char_id);
    std::memcpy(b.data() + 6, new_name.data(), new_name.size());
    return b;
}

std::uint32_t decode_rename_result(std::span<const std::uint8_t> p) {
    if (p.size() < 6) throw ProtocolError("HC_ACK_CHANGE_CHARACTERNAME: too short");
    return get32(p, 2);
}

Bytes encode_move_slot(std::uint16_t from, std::uint16_t to, std::uint16_t remaining) {
    Bytes b(8);
    put16(b, 0, ch_req_change_character_slot);
    put16(b, 2, from);
    put16(b, 4, to);
    put16(b, 6, remaining);
    return b;
}

MoveSlotAnswer decode_move_slot_answer(std::span<const std::uint8_t> p) {
    if (p.size() < 8) throw ProtocolError("HC_ACK_CHANGE_CHARACTER_SLOT: too short");
    return {get16(p, 4), get16(p, 6)};
}

} // namespace ro::protocol
