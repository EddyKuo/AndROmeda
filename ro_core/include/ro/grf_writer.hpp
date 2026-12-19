#pragma once

#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <optional>
#include <span>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace ro {

// Encodes a UTF-8 archive path to the CP949 bytes GRF tables store; the
// inverse of the decoding GrfArchive applies to names. nullopt when a
// character has no CP949 form.
[[nodiscard]] std::optional<std::string> encode_cp949_path(std::string_view utf8_path);

// Key GrfArchive looks names up by for raw (CP949) archive names: ASCII
// lowercase, '/' and '\' alike. Two names with the same key are one entry.
[[nodiscard]] std::string grf_name_key(std::string_view raw_name);

// Whether an archive whose file data ends `data_end` bytes after the 46-byte
// header can store its offsets in `version`'s fields: 0x200 stores the table
// offset and each file offset in 32 bits, 0x300 in 64 bits.
[[nodiscard]] bool grf_offsets_fit(std::uint32_t version, std::uint64_t data_end) noexcept;

struct GrfWriteOptions {
    std::uint32_t version = 0x300; // 0x200 or 0x300
    int level = 6;                 // zlib level 0..9; 0 stores the bytes in a zlib stream
};

struct GrfWriteSummary {
    std::size_t files = 0;           // entries in the table
    std::size_t replaced = 0;        // add() calls that replaced an earlier entry
    std::uint64_t input_bytes = 0;   // decoded bytes of the entries in the table
    std::uint64_t archive_bytes = 0; // size of the finished archive
};

// Writes a GRF archive (0x200 or 0x300) that GrfArchive reads back: every
// file is a plain zlib stream (flag 1, no DES). File data is streamed to
// disk as it is added; only the file table is kept in memory. The archive is
// written to OUTPUT.partial and renamed by finish(); a writer destroyed
// without finish() removes the partial file. The output must not exist.
class GrfWriter {
public:
    GrfWriter(std::filesystem::path output, GrfWriteOptions options = {});
    ~GrfWriter();
    GrfWriter(const GrfWriter&) = delete;
    GrfWriter& operator=(const GrfWriter&) = delete;

    // `raw_name` is the stored name, in CP949 bytes, with '\' separators
    // (e.g. "data\\texture\\..."). A name with the key of an earlier entry
    // replaces it (last one wins); returns true then. The earlier data stays
    // in the file as unused bytes.
    bool add(std::string raw_name, std::span<const std::byte> data);
    bool add_file(std::string raw_name, const std::filesystem::path& source);

    GrfWriteSummary finish();

private:
    struct Entry {
        std::string name;
        std::uint32_t packed;
        std::uint32_t decoded;
        std::uint64_t offset; // relative to the end of the 46-byte header
    };
    template<class Reader>
    bool add_stream(std::string raw_name, Reader&& next_chunk);

    std::filesystem::path output_, partial_;
    GrfWriteOptions options_;
    std::ofstream file_;
    std::uint64_t position_ = 0; // bytes written after the header
    std::vector<Entry> entries_;
    std::unordered_map<std::string, std::size_t> by_key_;
    std::size_t replaced_ = 0;
    bool finished_ = false;
};

} // namespace ro
