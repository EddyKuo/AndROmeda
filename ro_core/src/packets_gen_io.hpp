// Byte readers and writers behind the generated packet codecs
// (packets_gen.cpp, from protocol/packets.yaml). Same rules as the
// hand-written helpers in protocol.cpp: little-endian integers, NUL-padded
// text that keeps its NUL, IPs in network order, rathena's WBUFPOS/WBUFPOS2
// cell packing, and variable packets read up to the smaller of the declared
// length (u16 at offset 2) and the bytes received.
#pragma once

#include "ro/packets_gen.hpp"

#include <algorithm>
#include <charconv>
#include <cstring>
#include <format>
#include <limits>
#include <type_traits>
#include <string_view>

namespace ro::protocol::gen {

class Out {
public:
    Out(std::size_t size, const char* what) : bytes_(size), what_(what) {}

    template <class T> void put(std::size_t at, T value) {
        auto v = static_cast<std::uint64_t>(static_cast<std::make_unsigned_t<T>>(value));
        for (std::size_t i = 0; i < sizeof(T); ++i, v >>= 8) bytes_.at(at + i) = std::uint8_t(v & 0xff);
    }
    // At most size - 1 bytes so the field keeps its NUL (protocol.cpp Writer::text).
    void text(std::size_t at, std::size_t size, std::string_view value, const char* field) {
        if (value.size() >= size) throw ProtocolError(std::format("Text longer than {} bytes", size - 1));
        (void)field;
        std::copy(value.begin(), value.end(), bytes_.begin() + std::ptrdiff_t(at));
    }
    template <std::size_t N> void raw(std::size_t at, const std::array<std::uint8_t, N>& value) {
        std::copy(value.begin(), value.end(), bytes_.begin() + std::ptrdiff_t(at));
    }
    // "a.b.c.d" in byte order a, b, c, d (rathena htonl()).
    void ip(std::size_t at, std::string_view value) {
        for (int i = 0; i < 4; ++i) {
            const auto dot = i < 3 ? value.find('.') : value.size();
            if (dot == std::string_view::npos) throw ProtocolError(std::format("{}: bad IP address", what_));
            unsigned part = 0;
            const auto [end, error] = std::from_chars(value.data(), value.data() + dot, part);
            if (error != std::errc{} || end != value.data() + dot || part > 255) {
                throw ProtocolError(std::format("{}: bad IP address", what_));
            }
            bytes_.at(at + std::size_t(i)) = std::uint8_t(part);
            value.remove_prefix(std::min(value.size(), dot + 1));
        }
    }
    // rathena clif.cpp WBUFPOS: x>>2, (x<<6)|((y>>4)&0x3f), (y<<4)|(dir&0xf).
    void pos(std::size_t at, const Pos& p) {
        bytes_.at(at) = std::uint8_t(p.x >> 2);
        bytes_.at(at + 1) = std::uint8_t((p.x << 6) | ((p.y >> 4) & 0x3f));
        bytes_.at(at + 2) = std::uint8_t((p.y << 4) | (p.dir & 0x0f));
    }
    // rathena clif.cpp WBUFPOS2.
    void pos2(std::size_t at, const Pos2& p) {
        bytes_.at(at) = std::uint8_t(p.x0 >> 2);
        bytes_.at(at + 1) = std::uint8_t((p.x0 << 6) | ((p.y0 >> 4) & 0x3f));
        bytes_.at(at + 2) = std::uint8_t((p.y0 << 4) | ((p.x1 >> 6) & 0x0f));
        bytes_.at(at + 3) = std::uint8_t((p.x1 << 2) | ((p.y1 >> 8) & 0x03));
        bytes_.at(at + 4) = std::uint8_t(p.y1);
        bytes_.at(at + 5) = std::uint8_t((p.sx << 4) | (p.sy & 0x0f));
    }
    // The text and its NUL at the end of a variable packet (the size already counts both).
    void tail_text(std::size_t at, std::string_view value) {
        std::copy(value.begin(), value.end(), bytes_.begin() + std::ptrdiff_t(at));
    }
    // A count written from the data it counts (M0-1): refused when it does not fit the field.
    template <class T> T fit(std::size_t n, const char* field) const {
        if (n > std::size_t(std::numeric_limits<T>::max()))
            throw ProtocolError(std::format("{}: {} entries in {}, the count field holds {}", what_, n, field,
                                            std::size_t(std::numeric_limits<T>::max())));
        return T(n);
    }
    Bytes take() { return std::move(bytes_); }

private:
    Bytes bytes_;
    const char* what_;
};

class In {
public:
    In(std::span<const std::uint8_t> bytes, std::size_t minimum, const char* what) : p_(bytes), what_(what) {
        if (p_.size() < minimum) {
            throw ProtocolError(std::format("{}: {} bytes, expected at least {}", what, p_.size(), minimum));
        }
    }

    template <class T> [[nodiscard]] T get(std::size_t at) const {
        std::uint64_t v = 0;
        for (std::size_t i = 0; i < sizeof(T); ++i) v |= std::uint64_t(p_[at + i]) << (8 * i);
        return static_cast<T>(static_cast<std::make_unsigned_t<T>>(v));
    }
    [[nodiscard]] std::string text(std::size_t at, std::size_t size) const {
        const auto* begin = reinterpret_cast<const char*>(p_.data() + at);
        return {begin, std::find(begin, begin + size, '\0')};
    }
    template <std::size_t N> void raw(std::size_t at, std::array<std::uint8_t, N>& out) const {
        std::copy_n(p_.begin() + std::ptrdiff_t(at), N, out.begin());
    }
    [[nodiscard]] std::string ip(std::size_t at) const {
        return std::format("{}.{}.{}.{}", p_[at], p_[at + 1], p_[at + 2], p_[at + 3]);
    }
    [[nodiscard]] Pos pos(std::size_t at) const {
        return {std::uint16_t((p_[at] << 2) | (p_[at + 1] >> 6)),
                std::uint16_t(((p_[at + 1] & 0x3f) << 4) | (p_[at + 2] >> 4)), std::uint8_t(p_[at + 2] & 0x0f)};
    }
    [[nodiscard]] Pos2 pos2(std::size_t at) const {
        return {std::uint16_t((p_[at] << 2) | (p_[at + 1] >> 6)),
                std::uint16_t(((p_[at + 1] & 0x3f) << 4) | (p_[at + 2] >> 4)),
                std::uint16_t(((p_[at + 2] & 0x0f) << 6) | (p_[at + 3] >> 2)),
                std::uint16_t(((p_[at + 3] & 0x03) << 8) | p_[at + 4]),
                std::uint8_t(p_[at + 5] >> 4), std::uint8_t(p_[at + 5] & 0x0f)};
    }
    // Fields read at a running offset (M0-1): n bytes at at must lie before end.
    void need(std::size_t at, std::size_t n, std::size_t end) const {
        if (at + n > end || end > p_.size())
            throw ProtocolError(std::format("{}: {} bytes at offset {} run past the end ({})", what_, n, at, end));
    }
    // A count read from an earlier field: never negative.
    template <class T> [[nodiscard]] std::size_t count(T value, const char* field) const {
        if constexpr (std::is_signed_v<T>) {
            if (value < 0) throw ProtocolError(std::format("{}: negative count for {}", what_, field));
        }
        return std::size_t(value);
    }
    // Variable packets: the declared length, but never past the bytes received.
    [[nodiscard]] std::size_t length() const { return std::min<std::size_t>(get<std::uint16_t>(2), p_.size()); }
    [[nodiscard]] std::string tail_text(std::size_t at) const {
        const auto end = length();
        if (at >= end) return {};
        return text(at, end - at);
    }

private:
    std::span<const std::uint8_t> p_;
    const char* what_;
};

} // namespace ro::protocol::gen
