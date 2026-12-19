// Known-answer tests for the GRF DES variant and the legacy (0x1xx) archive path.
// Expected digests were produced with roBrowserLegacy src/Loaders/GameFileDecrypt.js
// (decodeFullJS / decodeHeaderJS, pure JS path) on the same generated input; the
// JS side must use Math.imul for the 32-bit LCG to generate identical bytes.
#include "../src/grf_cipher.hpp"

#include <ro/grf.hpp>

#include <algorithm>
#include <array>
#include <chrono>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>
#include <zlib.h>

namespace {

using Buffer = std::vector<unsigned char>;

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

std::vector<std::byte> generated(std::size_t size) {
    std::vector<std::byte> bytes(size);
    std::uint32_t state = 12345;
    for (auto& byte : bytes) {
        state = state * 1103515245u + 12345u;
        byte = std::byte(state >> 24);
    }
    return bytes;
}

std::string fnv(std::span<const std::byte> bytes) {
    std::uint64_t hash = 0xcbf29ce484222325ull;
    for (const auto byte : bytes) {
        hash ^= std::to_integer<std::uint64_t>(byte);
        hash *= 0x100000001b3ull;
    }
    char text[17];
    std::snprintf(text, sizeof text, "%016llx", static_cast<unsigned long long>(hash));
    return text;
}

void known_answers() {
    struct Case { std::size_t length; std::uint32_t packed; const char* full; const char* header; };
    for (const Case& test : {Case{512, 500, "086879a29208e30d", "4b6365cecf76d441"},
                             Case{4096, 4093, "80f8a3427ba6a502", "c716fe4688dcade0"}}) {
        auto full = generated(test.length);
        ro::grf_detail::decode_body(full, test.packed, true);
        if (fnv(full) != test.full) {
            std::cerr << "mixed length " << test.length << ": got " << fnv(full) << ", expected " << test.full << '\n';
            throw std::runtime_error("Mixed-mode GRF decoding differs from roBrowserLegacy");
        }
        auto header = generated(test.length);
        ro::grf_detail::decode_body(header, test.packed, false);
        require(fnv(header) == test.header, "Header-only GRF decoding differs from roBrowserLegacy");
    }
}

// Inverse of decode_body. The single-round DES without swap is an involution,
// so encrypting a block is decoding it again; shuffled blocks need the inverse
// permutation.
void encode_body(std::vector<std::byte>& data, std::uint32_t packed_size) {
    const auto blocks = data.size() / 8;
    for (std::size_t i = 0; i < std::min<std::size_t>(blocks, 20); ++i) {
        ro::grf_detail::decode_block(std::span(data).subspan(i * 8).first<8>());
    }
    unsigned digits = 1;
    for (auto size = packed_size; size >= 10; size /= 10) ++digits;
    const auto cycle = digits < 3 ? 1 : digits < 5 ? digits + 1 : digits < 7 ? digits + 9 : digits + 15;
    unsigned plain = 0;
    for (std::size_t i = 20; i < blocks; ++i) {
        auto block = std::span(data).subspan(i * 8).first<8>();
        if (i % cycle == 0) {
            ro::grf_detail::decode_block(block);
            continue;
        }
        if (plain != 0 && plain % 7 == 0) {
            // unshuffle writes out[i] = in[order[i]]; invert it.
            const std::array order{3u, 4u, 6u, 0u, 1u, 2u, 5u};
            std::array<std::byte, 7> original{};
            std::copy_n(block.begin(), 7, original.begin());
            for (unsigned k = 0; k < order.size(); ++k) block[order[k]] = original[k];
            constexpr std::array pairs{0x00, 0x2b, 0x6c, 0x80, 0x01, 0x68, 0x48, 0x77,
                                       0x60, 0xff, 0xb9, 0xc0, 0xfe, 0xeb};
            const auto found = std::ranges::find(pairs, std::to_integer<int>(block[7]));
            if (found != pairs.end()) block[7] = std::byte(pairs[(found - pairs.begin()) ^ 1]);
        }
        ++plain;
    }
}

void append(Buffer& bytes, std::uint64_t number, unsigned size) {
    for (unsigned i = 0; i < size; ++i) bytes.push_back(static_cast<unsigned char>((number >> (8 * i)) & 0xff));
}

struct LegacyEntry {
    std::string name;            // CP949 bytes
    std::vector<std::byte> data; // plain payload
    bool corrupt_offset = false;
};

void write_legacy(const std::filesystem::path& path, unsigned version, const std::vector<LegacyEntry>& entries) {
    Buffer body, table;
    for (const auto& entry : entries) {
        uLongf size = compressBound(static_cast<uLong>(entry.data.size()));
        std::vector<std::byte> packed(size);
        require(compress(reinterpret_cast<Bytef*>(packed.data()), &size,
                         reinterpret_cast<const Bytef*>(entry.data.data()),
                         static_cast<uLong>(entry.data.size())) == Z_OK, "Fixture compression failed");
        packed.resize(size);
        const auto packed_size = static_cast<std::uint32_t>(size);
        packed.resize((size + 7) / 8 * 8);
        const bool header_only = entry.name.ends_with(".gat") || entry.name.ends_with(".act");
        if (header_only) {
            for (std::size_t i = 0; i < std::min<std::size_t>(packed.size() / 8, 20); ++i) {
                ro::grf_detail::decode_block(std::span(packed).subspan(i * 8).first<8>());
            }
        } else {
            encode_body(packed, packed_size);
        }
        const auto offset = body.size();
        for (auto b : packed) body.push_back(std::to_integer<unsigned char>(b));

        std::vector<std::byte> name(entry.name.size() + 1);
        for (std::size_t i = 0; i < entry.name.size(); ++i) name[i] = std::byte(static_cast<unsigned char>(entry.name[i]));
        name.resize((name.size() + 7) / 8 * 8);
        for (std::size_t i = 0; i < name.size(); i += 8) {
            auto block = std::span(name).subspan(i).first<8>();
            ro::grf_detail::decode_block(block);
            for (auto& b : block) {
                const auto v = std::to_integer<unsigned>(b);
                b = std::byte(((v << 4) | (v >> 4)) & 0xff);
            }
        }
        append(table, name.size() + 6, 4);
        table.push_back(0); table.push_back(0);
        for (auto b : name) table.push_back(std::to_integer<unsigned char>(b));
        // rAthena grfio: the name spans [6, L) and the fields start at L + 4.
        append(table, 0, 4);
        append(table, std::uint64_t(packed_size) + entry.data.size() + 715, 4);
        append(table, packed.size() + 37579, 4);
        append(table, entry.data.size(), 4);
        table.push_back(1);
        append(table, entry.corrupt_offset ? 0x7fffffff : offset, 4);
    }
    Buffer file;
    for (char c : std::string_view("Master of Magic")) file.push_back(static_cast<unsigned char>(c));
    file.resize(30);
    append(file, body.size(), 4);
    append(file, 0, 4);
    append(file, entries.size() + 7, 4);
    append(file, version, 4);
    file.insert(file.end(), body.begin(), body.end());
    file.insert(file.end(), table.begin(), table.end());
    std::ofstream out(path, std::ios::binary);
    out.write(reinterpret_cast<const char*>(file.data()), static_cast<std::streamsize>(file.size()));
    require(bool(out), "Cannot write legacy GRF fixture");
}

void legacy_archive(const std::filesystem::path& directory) {
    const auto large = generated(3000);        // mixed mode with shuffled blocks
    const auto small = generated(40);
    const auto path = directory / "legacy.grf";
    write_legacy(path, 0x103, {
        {"data\\\xb0\xa1\\Large.spr", large},
        {"data\\map.gat", small},
        {"data\\broken.spr", small, true},
        {"data\\\xa4\x40.txt", small}, // Big5 bytes, not valid CP949
    });
    const ro::GrfArchive archive(path);
    require(archive.version() == 0x103, "0x1xx archive version not accepted");
    require(archive.skipped_entries() == 1, "Malformed legacy entry was not skipped");
    const auto read_large = archive.read("data/\xea\xb0\x80/large.spr");
    require(read_large && *read_large == large, "Mixed-mode legacy payload decoded incorrectly");
    const auto read_small = archive.read("DATA\\MAP.GAT");
    require(read_small && *read_small == small, "Header-only legacy payload decoded incorrectly");
    require(!archive.read("data/broken.spr"), "Skipped entry is still readable");
    require(archive.escaped_names() == 1, "Non-CP949 name was not escaped");
    const auto big5 = archive.read("data/%A4@.txt");
    require(big5 && *big5 == small, "Escaped non-CP949 entry is not readable");
}

} // namespace

int main() try {
    known_answers();
    const auto tick = std::chrono::steady_clock::now().time_since_epoch().count();
    const auto directory = std::filesystem::temp_directory_path() / ("ro_grf_cipher_" + std::to_string(tick));
    std::filesystem::create_directory(directory);
    try {
        legacy_archive(directory);
    } catch (...) {
        std::filesystem::remove_all(directory);
        throw;
    }
    std::filesystem::remove_all(directory);
    std::cout << "GRF cipher known answers and legacy archive checks passed\n";
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
