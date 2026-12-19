#include "ro/pincode.hpp"

#include <algorithm>

namespace ro::protocol {

namespace {

bool digits(std::string_view pin) {
    return pin.size() == pincode_length && std::ranges::all_of(pin, [](char c) { return c >= '0' && c <= '9'; });
}

void put16(Bytes& b, std::size_t at, std::uint16_t v) {
    b[at] = std::uint8_t(v);
    b[at + 1] = std::uint8_t(v >> 8);
}

void put32(Bytes& b, std::size_t at, std::uint32_t v) {
    put16(b, at, std::uint16_t(v));
    put16(b, at + 2, std::uint16_t(v >> 16));
}

// The 4-byte pin field: the digits as ASCII, no terminator
// (PACKET_CH_SECOND_PASSWD_ACK char pin[4]).
void put_pin(Bytes& b, std::size_t at, std::string_view pin, std::uint32_t seed) {
    const auto wire = encrypt_pincode(pin, seed);
    if (!wire) throw ProtocolError("PIN must be exactly 4 digits");
    std::copy(wire->begin(), wire->end(), b.begin() + std::ptrdiff_t(at));
}

} // namespace

std::array<std::uint8_t, 10> pincode_table(std::uint32_t seed) {
    // rathena char_pincode_decrypt: a Fisher–Yates-like shuffle driven by a
    // 32-bit LCG (multiplier 0x3498, increment 0x881234), unsigned wrap-around.
    std::array<std::uint8_t, 10> tab{0, 1, 2, 3, 4, 5, 6, 7, 8, 9};
    for (std::uint32_t i = 1; i < 10; ++i) {
        seed = 0x881234u + seed * 0x3498u;
        const auto pos = seed % (i + 1);
        if (i != pos) std::swap(tab[i], tab[pos]);
    }
    return tab;
}

std::array<std::uint8_t, 10> pincode_keypad(std::uint32_t seed) {
    const auto tab = pincode_table(seed);
    std::array<std::uint8_t, 10> keypad{};
    for (std::uint8_t i = 0; i < 10; ++i) keypad[tab[i]] = i;
    return keypad;
}

std::optional<std::string> encrypt_pincode(std::string_view pin, std::uint32_t seed) {
    if (!digits(pin)) return std::nullopt;
    const auto keypad = pincode_keypad(seed);
    std::string out;
    for (const char c : pin) out += char('0' + keypad[std::size_t(c - '0')]);
    return out;
}

std::optional<std::string> decrypt_pincode(std::string_view wire, std::uint32_t seed) {
    if (!digits(wire)) return std::nullopt;
    const auto tab = pincode_table(seed);
    std::string out;
    for (const char c : wire) out += char('0' + tab[std::size_t(c - '0')]);
    return out;
}

Bytes encode_pincode_check(std::uint32_t account_id, std::string_view pin, std::uint32_t seed) {
    Bytes b(10);
    put16(b, 0, ch_second_passwd_ack);
    put32(b, 2, account_id);
    put_pin(b, 6, pin, seed);
    return b;
}

Bytes encode_pincode_set(std::uint32_t account_id, std::string_view pin, std::uint32_t seed) {
    Bytes b(10);
    put16(b, 0, ch_make_second_passwd);
    put32(b, 2, account_id);
    put_pin(b, 6, pin, seed);
    return b;
}

Bytes encode_pincode_change(std::uint32_t account_id, std::string_view old_pin, std::string_view new_pin,
                            std::uint32_t seed) {
    Bytes b(14);
    put16(b, 0, ch_edit_second_passwd);
    put32(b, 2, account_id);
    put_pin(b, 6, old_pin, seed);
    put_pin(b, 10, new_pin, seed);
    return b;
}

Bytes encode_pincode_window_request(std::uint32_t account_id) {
    Bytes b(6);
    put16(b, 0, ch_available_second_passwd);
    put32(b, 2, account_id);
    return b;
}

std::string pincode_step_text(std::uint16_t result) {
    switch (PincodeStep(result)) {
    case PincodeStep::passed: return "PIN passed (or not enabled)";
    case PincodeStep::ask: return "PIN required";
    case PincodeStep::not_set:
    case PincodeStep::create: return "no PIN yet; a new one must be set";
    case PincodeStep::expired: return "PIN expired; it must be changed";
    case PincodeStep::illegal: return "that PIN is not allowed (repeated or sequential digits)";
    case PincodeStep::kssn: return "PIN refused (KSSN)";
    case PincodeStep::passed_old: return "PIN passed";
    case PincodeStep::wrong: return "wrong PIN";
    }
    return "PIN state " + std::to_string(result);
}

} // namespace ro::protocol
