#include "ro/grf_writer.hpp"
#include "ro/grf.hpp"

#include <algorithm>
#include <array>
#include <climits>
#include <limits>
#include <stdexcept>
#include <utility>
#include <zlib.h>

#ifdef _WIN32
#include <windows.h>
#else
#include <fcntl.h>
#include <unistd.h>
#include <iconv.h>
#endif

// GRF layout written here, and where each part comes from:
//
// Header, 46 bytes (rathena src/common/grfio.cpp grfio_entryread reads 0x2e
// bytes; korangar ragnarok-formats/src/archive.rs `Header`):
//   0  16  magic. 0x200: "Master of Magic\0". 0x300: "Event Horizon\0c\0", the
//          bytes twRO's 0x300 data.grf starts with (checked on
//          assets/twro/data.grf) and rustnarok-client src/grf.rs writes in its
//          0x300 test archive. GrfArchive (grf.cpp) accepts both.
//   16 14  key: 01 02 .. 0E, as in every twRO archive here (data.grf,
//          data0.grf, event.grf). Nothing we read uses it.
//   30     0x200: u32 table offset, u32 seed (0), u32 count = files + seed + 7
//          (rathena grfio.cpp: entrys = count - seed - 7 for 0x1xx and
//          count - 7 for 0x200; grf.cpp subtracts seed + 7).
//          0x300: u64 table offset, u32 count = files (no +7: grf.cpp's
//          wide branch; data.grf stores 156800 for its 156800 records).
//   42  4  version.
// Table offset and file offsets count from the end of the header (grf.cpp
// adds 46; rathena srcpos = offset + 0x2e).
// File table: 0x300 has a zero u32 first (rustnarok-client grf.rs
// `table_pad`; grf.cpp skips it with its 50-byte adjustment; data.grf has 0
// there), then u32 packed size, u32 real size, zlib stream of records:
//   name NUL, u32 packed, u32 aligned, u32 real, u8 flags, offset (u32 on
//   0x200, u64 on 0x300) - ragnarokresearchlab.github.io
//   docs/file-formats/GRF.md (0x200 record), grf.cpp (21-byte 0x300 record).
// Flags 1 = plain file (GRFFILE_FLAG_FILE in rathena grfio.cpp); 2/4 would
// mean DES, which is never written. For plain files aligned == packed: every
// flag-1 entry in twRO's data.grf has that (40448 of 40448).

namespace ro {
namespace {

constexpr std::uint64_t header_size = 46;
// GrfArchive refuses to read a payload or a table above this (grf.cpp
// inflate_bytes / read / the table check), so nothing larger is written.
constexpr std::uint64_t reader_bound = 256ull * 1024 * 1024;
constexpr std::size_t chunk_size = 1 << 20;

// UTF-8 for messages: path::string() throws on Windows for names the ANSI
// code page cannot hold (Hangul under CP950).
std::string display(const std::filesystem::path& path) {
    const auto text = path.u8string();
    return std::string(text.begin(), text.end());
}

void put(std::string& out, std::uint64_t value, unsigned size) {
    for (unsigned i = 0; i < size; ++i) out.push_back(static_cast<char>((value >> (8 * i)) & 0xff));
}

std::uint64_t get(std::string_view bytes, std::size_t at, unsigned size) {
    if (at > bytes.size() || size > bytes.size() - at) throw std::runtime_error("Truncated GRF file table");
    std::uint64_t value = 0;
    for (unsigned i = 0; i < size; ++i) value |= std::uint64_t(static_cast<unsigned char>(bytes[at + i])) << (8 * i);
    return value;
}

std::string read_at(std::ifstream& file, std::uint64_t offset, std::size_t size) {
    std::string bytes(size, '\0');
    file.seekg(static_cast<std::streamoff>(offset));
    file.read(bytes.data(), static_cast<std::streamsize>(size));
    if (!file) throw std::runtime_error("Truncated GRF archive");
    return bytes;
}

// The bytes written so far are on the disk, not in a cache, when this returns.
void sync_to_disk(const std::filesystem::path& path) {
#ifdef _WIN32
    const HANDLE file = CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr,
                                    OPEN_EXISTING, 0, nullptr);
    const bool done = file != INVALID_HANDLE_VALUE && FlushFileBuffers(file);
    if (file != INVALID_HANDLE_VALUE) CloseHandle(file);
#else
    const int file = open(path.c_str(), O_WRONLY);
    const bool done = file >= 0 && fsync(file) == 0;
    if (file >= 0) close(file);
#endif
    if (!done) throw std::runtime_error("Cannot write " + display(path) + " to the disk");
}

std::filesystem::path undo_path(std::filesystem::path archive) {
    archive += ".undo";
    return archive;
}

std::string replace_slashes(std::string name) {
    // '/' (0x2f) and '\' (0x5c) are never CP949 trail bytes (0x41-0x5a,
    // 0x61-0x7a, 0x81-0xfe), so they can be swapped on the raw bytes.
    std::ranges::replace(name, '/', '\\');
    return name;
}

class Deflater {
public:
    explicit Deflater(int level) {
        if (deflateInit(&stream_, level) != Z_OK) throw std::runtime_error("deflateInit failed");
    }
    ~Deflater() { deflateEnd(&stream_); }
    Deflater(const Deflater&) = delete;
    Deflater& operator=(const Deflater&) = delete;

    // Compresses `input` (finish: last chunk) and passes every output chunk on.
    template<class Sink>
    void run(std::span<const std::byte> input, bool finish, Sink&& sink) {
        stream_.next_in = reinterpret_cast<Bytef*>(const_cast<std::byte*>(input.data()));
        stream_.avail_in = static_cast<uInt>(input.size());
        const int flush = finish ? Z_FINISH : Z_NO_FLUSH;
        int result = Z_OK;
        do {
            stream_.next_out = out_.data();
            stream_.avail_out = static_cast<uInt>(out_.size());
            result = deflate(&stream_, flush);
            if (result == Z_STREAM_ERROR) throw std::runtime_error("deflate failed");
            sink(std::span<const unsigned char>(out_.data(), out_.size() - stream_.avail_out));
        } while (stream_.avail_out == 0 || (finish && result != Z_STREAM_END));
    }

private:
    z_stream stream_{};
    std::array<unsigned char, 1 << 18> out_{};
};

} // namespace

std::optional<std::string> encode_cp949_path(std::string_view utf8_path) {
    if (std::ranges::all_of(utf8_path, [](unsigned char c) { return c < 128; })) {
        return std::string(utf8_path);
    }
#ifdef _WIN32
    if (utf8_path.size() > std::size_t(INT_MAX)) return std::nullopt;
    const auto length = static_cast<int>(utf8_path.size());
    const int wide_size = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, utf8_path.data(), length,
                                              nullptr, 0);
    if (wide_size <= 0) return std::nullopt;
    std::wstring wide(wide_size, L'\0');
    if (MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, utf8_path.data(), length, wide.data(),
                            wide_size) != wide_size) {
        return std::nullopt;
    }
    // WC_NO_BEST_FIT_CHARS + the default-char flag: a character CP949 lacks
    // fails instead of turning into '?' or a look-alike.
    BOOL defaulted = FALSE;
    const int size = WideCharToMultiByte(949, WC_NO_BEST_FIT_CHARS, wide.data(), wide_size, nullptr, 0,
                                         nullptr, &defaulted);
    if (size <= 0 || defaulted) return std::nullopt;
    std::string result(size, '\0');
    if (WideCharToMultiByte(949, WC_NO_BEST_FIT_CHARS, wide.data(), wide_size, result.data(), size,
                            nullptr, &defaulted) != size || defaulted) {
        return std::nullopt;
    }
    return result;
#else
    iconv_t converter = iconv_open("CP949", "UTF-8");
    if (converter == reinterpret_cast<iconv_t>(-1)) throw std::runtime_error("CP949 conversion is unavailable");
    // One UTF-8 character (1-4 bytes) becomes at most 2 CP949 bytes.
    std::string result(utf8_path.size() * 2, '\0');
    char* input = const_cast<char*>(utf8_path.data());
    char* output = result.data();
    std::size_t remaining = utf8_path.size();
    std::size_t available = result.size();
    const auto status = iconv(converter, &input, &remaining, &output, &available);
    iconv_close(converter);
    if (status != 0 || remaining != 0) return std::nullopt;
    result.resize(result.size() - available);
    return result;
#endif
}

std::string grf_name_key(std::string_view raw_name) {
    try {
        // Same decoding and normalising GrfArchive applies to stored names.
        return decode_legacy_path(raw_name);
    } catch (const std::exception&) {
        // Not CP949: GrfArchive keys it %XX-escaped; the raw bytes with ASCII
        // folded are an equally unique key here.
        std::string key(raw_name);
        for (char& c : key) {
            if (c == '\\') c = '/';
            if (c >= 'A' && c <= 'Z') c = static_cast<char>(c + ('a' - 'A'));
        }
        return "\x01" + key;
    }
}

bool grf_offsets_fit(std::uint32_t version, std::uint64_t data_end) noexcept {
    if (version == 0x200) return data_end <= std::numeric_limits<std::uint32_t>::max();
    return data_end <= std::numeric_limits<std::uint64_t>::max() - header_size;
}

GrfWriter::GrfWriter(std::filesystem::path output, GrfWriteOptions options)
    : output_(std::move(output)), options_(options) {
    if (options_.version != 0x200 && options_.version != 0x300) {
        throw std::invalid_argument("GRF version must be 0x200 or 0x300");
    }
    if (options_.level < 0 || options_.level > 9) throw std::invalid_argument("zlib level must be 0..9");
    std::error_code error;
    if (std::filesystem::exists(std::filesystem::symlink_status(output_, error))) {
        throw std::runtime_error("Output already exists: " + display(output_));
    }
    partial_ = output_;
    partial_ += ".partial";
    file_.open(partial_, std::ios::binary | std::ios::trunc);
    if (!file_) throw std::runtime_error("Cannot create " + display(partial_));
    // Header placeholder; finish() writes the real one once the table offset is known.
    const std::array<char, header_size> blank{};
    file_.write(blank.data(), blank.size());
    if (!file_) throw std::runtime_error("Cannot write " + display(partial_));
}

GrfWriter GrfWriter::append(std::filesystem::path archive, int level) {
    return GrfWriter(Append{}, std::move(archive), level);
}

GrfWriter::GrfWriter(Append, std::filesystem::path archive, int level)
    : output_(std::move(archive)), partial_(output_) {
    options_.level = level;
    if (level < 0 || level > 9) throw std::invalid_argument("zlib level must be 0..9");
    std::ifstream input(output_, std::ios::binary);
    if (!input) throw std::runtime_error("Cannot open " + display(output_));
    const auto size = std::filesystem::file_size(output_);
    auto header = read_at(input, 0, header_size);
    options_.version = static_cast<std::uint32_t>(get(header, 42, 4));
    const bool wide = options_.version == 0x300;
    if ((!header.starts_with("Master of Magic") && !header.starts_with("Event Horizon")) ||
        (!wide && options_.version != 0x200)) {
        throw std::runtime_error("Only GRF 0x200 and 0x300 archives can be added to: " + display(output_));
    }
    const auto table = header_size + (wide ? get(header, 30, 8) + 4 : get(header, 30, 4));
    const std::uint64_t count = wide ? get(header, 38, 4) : get(header, 38, 4) - get(header, 34, 4) - 7;
    const auto sizes = read_at(input, table, 8);
    const auto packed_size = get(sizes, 0, 4);
    const auto real_size = get(sizes, 4, 4);
    if (packed_size > reader_bound || real_size > reader_bound) throw std::runtime_error("GRF index is too large");
    const auto packed = read_at(input, table + 8, static_cast<std::size_t>(packed_size));
    std::string records(static_cast<std::size_t>(real_size), '\0');
    uLongf decoded = static_cast<uLongf>(real_size);
    if (uncompress(reinterpret_cast<Bytef*>(records.data()), &decoded, reinterpret_cast<const Bytef*>(packed.data()),
                   static_cast<uLong>(packed.size())) != Z_OK || decoded != real_size) {
        throw std::runtime_error("Cannot read the GRF file table");
    }
    std::size_t at = 0;
    for (std::uint64_t i = 0; i < count; ++i) {
        const auto end = records.find('\0', at);
        if (end == std::string::npos) throw std::runtime_error("Truncated GRF file table");
        Entry entry{records.substr(at, end - at),
                    static_cast<std::uint32_t>(get(records, end + 1, 4)),
                    static_cast<std::uint32_t>(get(records, end + 5, 4)),
                    static_cast<std::uint32_t>(get(records, end + 9, 4)),
                    static_cast<std::uint8_t>(get(records, end + 13, 1)),
                    get(records, end + 14, wide ? 8 : 4)};
        at = end + (wide ? 22 : 18);
        if (!by_key_.try_emplace(grf_name_key(entry.name), entries_.size()).second) {
            throw std::runtime_error("Two entries of the archive have the same name, pack it again: " + entry.name);
        }
        entries_.push_back(std::move(entry));
    }
    input.close();
    position_ = size - header_size;
    file_.open(output_, std::ios::binary | std::ios::in | std::ios::out);
    file_.seekp(static_cast<std::streamoff>(size));
    if (!file_) throw std::runtime_error("Cannot write " + display(output_) + " (is it in use?)");
    old_header_ = std::move(header);
    old_size_ = size;
}

bool GrfWriter::contains(std::string_view raw_name) const {
    return by_key_.contains(grf_name_key(raw_name));
}

GrfWriter::~GrfWriter() {
    if (finished_) return;
    file_.close();
    std::error_code ignored;
    if (!old_header_.empty()) {
        std::filesystem::resize_file(output_, old_size_, ignored);
        return;
    }
    std::filesystem::remove(partial_, ignored);
}

template<class Reader>
bool GrfWriter::add_stream(std::string raw_name, Reader&& next_chunk) {
    if (finished_) throw std::logic_error("GrfWriter::add after finish");
    raw_name = replace_slashes(std::move(raw_name));
    if (raw_name.empty() || raw_name.find('\0') != std::string::npos) {
        throw std::invalid_argument("Invalid GRF entry name");
    }
    const auto start = position_;
    std::uint64_t decoded = 0;
    Deflater deflater(options_.level);
    const auto sink = [&](std::span<const unsigned char> bytes) {
        file_.write(reinterpret_cast<const char*>(bytes.data()), static_cast<std::streamsize>(bytes.size()));
        position_ += bytes.size();
    };
    for (;;) {
        const auto chunk = next_chunk();
        decoded += chunk.size();
        if (decoded > reader_bound) {
            throw std::runtime_error("GRF entry larger than 256 MiB, which GrfArchive refuses to read: " + raw_name);
        }
        deflater.run(chunk, chunk.empty(), sink);
        if (chunk.empty()) break;
    }
    if (!file_) throw std::runtime_error("Cannot write " + display(partial_));
    const auto packed = position_ - start;
    if (packed > reader_bound) {
        throw std::runtime_error("GRF entry compresses to more than 256 MiB: " + raw_name);
    }
    if (!grf_offsets_fit(options_.version, position_)) {
        throw std::runtime_error("GRF 0x200 offsets are 32-bit and the data passed 4 GiB; use version 0x300");
    }

    // GRFFILE_FLAG_FILE, no DES; aligned == packed for plain files
    Entry entry{std::move(raw_name), static_cast<std::uint32_t>(packed), static_cast<std::uint32_t>(packed),
                static_cast<std::uint32_t>(decoded), 1, start};
    auto key = grf_name_key(entry.name);
    const auto [it, inserted] = by_key_.try_emplace(std::move(key), entries_.size());
    if (inserted) {
        entries_.push_back(std::move(entry));
        return false;
    }
    entries_[it->second] = std::move(entry);
    ++replaced_;
    return true;
}

bool GrfWriter::add(std::string raw_name, std::span<const std::byte> data) {
    bool given = false;
    return add_stream(std::move(raw_name), [&]() -> std::span<const std::byte> {
        if (given) return {};
        given = true;
        // An empty file ends the stream at once; the zlib stream is still written.
        return data;
    });
}

bool GrfWriter::add_file(std::string raw_name, const std::filesystem::path& source) {
    std::ifstream input(source, std::ios::binary);
    if (!input) throw std::runtime_error("Cannot open " + display(source));
    std::vector<std::byte> buffer(chunk_size);
    return add_stream(std::move(raw_name), [&]() -> std::span<const std::byte> {
        input.read(reinterpret_cast<char*>(buffer.data()), static_cast<std::streamsize>(buffer.size()));
        if (input.bad()) throw std::runtime_error("Cannot read " + display(source));
        return std::span<const std::byte>(buffer.data(), static_cast<std::size_t>(input.gcount()));
    });
}

GrfWriteSummary GrfWriter::finish() {
    if (finished_) throw std::logic_error("GrfWriter::finish twice");
    const bool wide = options_.version == 0x300;
    const auto table_offset = position_;

    std::string records;
    GrfWriteSummary summary;
    for (const auto& entry : entries_) {
        records += entry.name;
        records.push_back('\0');
        put(records, entry.packed, 4);
        put(records, entry.aligned, 4);
        put(records, entry.decoded, 4);
        records.push_back(static_cast<char>(entry.flags));
        put(records, entry.offset, wide ? 8 : 4);
        summary.input_bytes += entry.decoded;
    }
    if (records.size() > std::numeric_limits<std::uint32_t>::max()) {
        throw std::runtime_error("GRF file table is too large");
    }
    uLongf packed_size = compressBound(static_cast<uLong>(records.size()));
    std::string packed(packed_size, '\0');
    if (compress2(reinterpret_cast<Bytef*>(packed.data()), &packed_size,
                  reinterpret_cast<const Bytef*>(records.data()), static_cast<uLong>(records.size()),
                  Z_BEST_COMPRESSION) != Z_OK) {
        throw std::runtime_error("Cannot compress the GRF file table");
    }
    packed.resize(packed_size);
    if (packed.size() > reader_bound || records.size() > reader_bound) {
        throw std::runtime_error("GRF file table exceeds 256 MiB, which GrfArchive refuses to read");
    }

    std::string table;
    if (wide) put(table, 0, 4);
    put(table, packed.size(), 4);
    put(table, records.size(), 4);
    table += packed;
    file_.write(table.data(), static_cast<std::streamsize>(table.size()));

    std::string header = wide ? std::string("Event Horizon\0c\0", 16) : std::string("Master of Magic\0", 16);
    for (char key = 1; key <= 14; ++key) header.push_back(key);
    if (wide) {
        put(header, table_offset, 8);
        put(header, entries_.size(), 4);
    } else {
        put(header, table_offset, 4);
        put(header, 0, 4);                    // seed
        put(header, entries_.size() + 7, 4);  // rathena grfio.cpp: count - seed - 7
    }
    put(header, options_.version, 4);
    summary.files = entries_.size();
    summary.replaced = replaced_;
    summary.archive_bytes = header_size + table_offset + table.size();
    if (!old_header_.empty()) {
        // The data has to be on the disk before the header points at it.
        file_.flush();
        if (!file_) throw std::runtime_error("Cannot write " + display(output_));
        sync_to_disk(output_);
        std::string undo = old_header_;
        put(undo, old_size_, 8);
        undo += header;
        put(undo, summary.archive_bytes, 8);
        {
            std::ofstream out(undo_path(output_), std::ios::binary | std::ios::trunc);
            out.write(undo.data(), static_cast<std::streamsize>(undo.size()));
            if (!out.flush()) throw std::runtime_error("Cannot write " + display(undo_path(output_)));
        }
        sync_to_disk(undo_path(output_));
        finished_ = true; // from here on the header may be the new one: nothing is cut off
        file_.seekp(0);
        file_.write(header.data(), static_cast<std::streamsize>(header.size()));
        file_.close();
        if (!file_) throw std::runtime_error("Cannot write the header of " + display(output_));
        sync_to_disk(output_);
        return summary;
    }
    file_.seekp(0);
    file_.write(header.data(), static_cast<std::streamsize>(header.size()));
    file_.close();
    if (!file_) throw std::runtime_error("Cannot write " + display(partial_));

    std::error_code error;
    if (std::filesystem::exists(std::filesystem::symlink_status(output_, error))) {
        throw std::runtime_error("Output already exists: " + display(output_));
    }
    std::filesystem::rename(partial_, output_);
    finished_ = true;
    return summary;
}

void undo_grf_append(const std::filesystem::path& archive) {
    const auto undo = undo_path(archive);
    std::string record, header;
    {
        std::ifstream input(undo, std::ios::binary);
        if (!input) throw std::runtime_error("Nothing to undo: no " + display(undo));
        record = read_at(input, 0, 2 * (header_size + 8));
        std::ifstream current(archive, std::ios::binary);
        if (!current) throw std::runtime_error("Cannot open " + display(archive));
        header = read_at(current, 0, header_size);
    }
    const auto old_size = get(record, header_size, 8);
    const auto new_size = get(record, 2 * header_size + 8, 8);
    if (header != record.substr(header_size + 8, header_size) || std::filesystem::file_size(archive) != new_size ||
        old_size > new_size) {
        throw std::runtime_error("The archive is not the one " + display(undo) + " was made for");
    }
    std::fstream file(archive, std::ios::binary | std::ios::in | std::ios::out);
    file.write(record.data(), static_cast<std::streamsize>(header_size));
    file.close();
    if (!file) throw std::runtime_error("Cannot write " + display(archive) + " (is it in use?)");
    sync_to_disk(archive);
    std::filesystem::resize_file(archive, old_size);
    std::filesystem::remove(undo);
}

} // namespace ro
