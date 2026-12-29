#include "ro/grf.hpp"
#include "grf_cipher.hpp"
#include "mapped_file.hpp"

#include <algorithm>
#include <array>
#include <climits>
#include <cstdint>
#include <fstream>
#include <span>
#include <stdexcept>
#include <type_traits>
#include <unordered_map>
#include <unordered_set>
#include <utility>
#include <zlib.h>

#ifdef _WIN32
#include <windows.h>
#else
#include <iconv.h>
#endif

namespace ro {
namespace {

using Bytes = std::vector<std::byte>;

template<class UInt>
UInt little(std::span<const std::byte> bytes, std::size_t offset) {
    if (offset > bytes.size() || bytes.size() - offset < sizeof(UInt)) {
        throw std::runtime_error("Truncated GRF record");
    }
    UInt value = 0;
    for (std::size_t i = 0; i < sizeof(UInt); ++i) {
        value |= static_cast<UInt>(std::to_integer<unsigned>(bytes[offset + i])) << (8 * i);
    }
    return value;
}

Bytes inflate_bytes(std::span<const std::byte> packed, std::uint32_t size) {
    constexpr std::uint32_t max_decoded_bytes = 256 * 1024 * 1024;
    if (size > max_decoded_bytes) {
        throw std::runtime_error("GRF decoded data exceeds the configured size bound");
    }
    // zlib cannot expand by more than about 1032:1, so a larger claimed size is
    // invalid and must not drive the allocation below.
    if (size > static_cast<std::uint64_t>(packed.size()) * 1032 + 64) {
        throw std::runtime_error("GRF decoded size exceeds the zlib expansion limit");
    }
    Bytes decoded(size ? size : 1);
    uLongf length = static_cast<uLongf>(decoded.size());
    if (uncompress(reinterpret_cast<Bytef*>(decoded.data()), &length,
                   reinterpret_cast<const Bytef*>(packed.data()),
                   static_cast<uLong>(packed.size())) != Z_OK || length != size) {
        throw std::runtime_error("Invalid GRF zlib stream or decoded size");
    }
    decoded.resize(size);
    return decoded;
}

std::string normalized(std::string name) {
    for (char& c : name) {
        if (c == '\\') c = '/';
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c + ('a' - 'A'));
    }
    return name;
}

class PathDecoder {
public:
    PathDecoder() {
#ifndef _WIN32
        if (converter_ == reinterpret_cast<iconv_t>(-1)) {
            throw std::runtime_error("CP949 conversion is unavailable");
        }
#endif
    }
    ~PathDecoder() {
#ifndef _WIN32
        iconv_close(converter_);
#endif
    }
    PathDecoder(const PathDecoder&) = delete;
    PathDecoder& operator=(const PathDecoder&) = delete;

    std::string utf8(std::string_view source) {
        auto result = try_utf8(source);
        if (!result) throw std::runtime_error("Invalid CP949 archive path");
        return std::move(*result);
    }

    // Returns nullopt when the bytes are not valid CP949.
    std::optional<std::string> try_utf8(std::string_view source) {
        if (std::ranges::all_of(source, [](unsigned char c) { return c < 128; })) {
            return std::string(source);
        }
#ifdef _WIN32
        // review ro_core#6: the Win32 calls take an int length (a negative
        // one means "up to the NUL"), and both passes must write what the
        // sizing pass promised.
        if (source.size() > std::size_t(INT_MAX)) return std::nullopt;
        const auto length = static_cast<int>(source.size());
        const int wide_size = MultiByteToWideChar(949, MB_ERR_INVALID_CHARS, source.data(),
                                                  length, nullptr, 0);
        if (wide_size <= 0) return std::nullopt;
        std::wstring wide(wide_size, L'\0');
        if (MultiByteToWideChar(949, MB_ERR_INVALID_CHARS, source.data(), length, wide.data(), wide_size) !=
            wide_size) {
            return std::nullopt;
        }
        const int size = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, wide.data(),
                                             wide_size, nullptr, 0, nullptr, nullptr);
        if (size <= 0) return std::nullopt;
        std::string result(size, '\0');
        if (WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, wide.data(), wide_size,
                                result.data(), size, nullptr, nullptr) != size) {
            return std::nullopt;
        }
        return result;
#else
        // review ro_core#6: one CP949 byte gives at most 3 UTF-8 bytes; 4
        // leaves room, and the product must not wrap.
        if (source.size() > SIZE_MAX / 4) return std::nullopt;
        std::string result(source.size() * 4, '\0');
        char* input = const_cast<char*>(source.data());
        char* output = result.data();
        std::size_t remaining = source.size();
        std::size_t available = result.size();
        iconv(converter_, nullptr, nullptr, nullptr, nullptr); // reset shift state
        // A positive return counts irreversible (substituted) characters;
        // treat those like invalid bytes, and require all input consumed.
        if (iconv(converter_, &input, &remaining, &output, &available) != 0 || remaining != 0) {
            return std::nullopt;
        }
        result.resize(result.size() - available);
        return result;
#endif
    }

private:
#ifndef _WIN32
    iconv_t converter_ = iconv_open("UTF-8", "CP949");
#endif
};

// Deterministic key for a name that is not valid CP949 (for example a Big5 name
// added by a regional patch): ASCII is kept and other bytes become %XX.
std::string escaped_name(std::string_view source) {
    constexpr std::string_view digits = "0123456789ABCDEF";
    std::string result;
    for (const unsigned char c : source) {
        if (c < 128 && c != '%') {
            result.push_back(static_cast<char>(c));
        } else {
            result += '%';
            result.push_back(digits[c >> 4]);
            result.push_back(digits[c & 15]);
        }
    }
    return result;
}

struct Entry {
    std::uint64_t offset;
    std::uint32_t packed, aligned;
    std::uint32_t decoded;
    unsigned flags;
};

} // namespace

struct GrfArchive::Index {
    std::shared_ptr<const grf_detail::MappedFile> file;
    std::uint32_t version;
    std::unordered_map<std::string, Entry> entries;
    std::size_t skipped = 0;
    std::size_t escaped = 0;
};

std::string decode_legacy_path(std::string_view cp949_path) {
    PathDecoder decoder;
    return normalized(decoder.utf8(cp949_path));
}

std::optional<std::string> cp949_to_utf8(std::string_view cp949) { return PathDecoder().try_utf8(cp949); }

GrfArchive::GrfArchive(std::filesystem::path file) {
    auto mapped = std::make_shared<grf_detail::MappedFile>(file);
    const auto size = mapped->size();
    const auto header = mapped->slice(0, 46);
    const std::string_view signature(reinterpret_cast<const char*>(header.data()), 15);
    if (signature != "Master of Magic" && !signature.starts_with("Event Horizon")) {
        throw std::runtime_error("Invalid GRF signature");
    }
    const auto version = little<std::uint32_t>(header, 42);
    // rAthena grfio accepts every 0x1xx archive with the 0x102 table layout.
    const bool legacy_version = (version >> 8) == 1;
    if (!legacy_version && version != 0x200 && version != 0x300) {
        throw std::runtime_error("Unsupported GRF version");
    }

    const bool wide = version == 0x300;
    const std::uint64_t offset = wide ? little<std::uint64_t>(header, 30)
                                      : little<std::uint32_t>(header, 30);
    const auto adjustment = wide ? 50u : 46u;
    if (size < adjustment || offset > size - adjustment) {
        throw std::runtime_error("Invalid GRF table offset");
    }
    const auto table_offset = offset + adjustment;
    auto count = little<std::uint32_t>(header, 38);
    if (!wide) {
        const std::uint64_t skip = little<std::uint32_t>(header, 34);
        if (count < skip + 7) throw std::runtime_error("Invalid GRF entry count");
        count -= static_cast<std::uint32_t>(skip + 7);
    }
    Bytes decoded_table;
    std::span<const std::byte> records;
    if (legacy_version) {
        const auto table_size = size - table_offset;
        if (table_size > 256 * 1024 * 1024) throw std::runtime_error("GRF index is too large");
        records = mapped->slice(table_offset, table_size);
    } else {
        const auto sizes = mapped->slice(table_offset, 8);
        const auto packed_size = little<std::uint32_t>(sizes, 0);
        const auto real_size = little<std::uint32_t>(sizes, 4);
        if (packed_size > 256 * 1024 * 1024) throw std::runtime_error("GRF index is too large");
        decoded_table = inflate_bytes(mapped->slice(table_offset + 8, packed_size), real_size);
        records = decoded_table;
    }
    const std::size_t entry_size = wide ? 21 : 17;
    if (count > records.size() / (entry_size + 1)) throw std::runtime_error("Truncated GRF index");

    auto index = std::make_shared<Index>(Index{std::move(mapped), version, {}});
    index->entries.reserve(count);
    PathDecoder decoder;
    std::size_t position = 0;
    for (std::uint32_t i = 0; i < count; ++i) {
        const auto record_start = position;
        const auto tail = records.subspan(record_start);
        const bool legacy = legacy_version;
        const auto length = legacy ? little<std::uint32_t>(tail, 0) :
            static_cast<std::size_t>(std::ranges::find(tail, std::byte{0}) - tail.begin());
        const auto prefix = legacy ? 4u : 1u;
        if (length > tail.size() || tail.size() - length < prefix + entry_size) {
            throw std::runtime_error("Truncated GRF entry");
        }
        const auto fields = tail.subspan(length + prefix);
        position += length + prefix + entry_size;

        auto flags = std::to_integer<unsigned>(fields[12]);
        if (!(flags & 1)) continue;
        std::string name;
        auto packed = little<std::uint32_t>(fields, 0);
        auto aligned = little<std::uint32_t>(fields, 4);
        const auto decoded = little<std::uint32_t>(fields, 8);
        // A single malformed entry is skipped and counted rather than making the
        // whole archive unusable; rAthena and roBrowserLegacy do not reject it either.
        const auto decode = [&](std::string_view raw) {
            auto text = decoder.try_utf8(raw);
            if (!text) {
                ++index->escaped;
                return normalized(escaped_name(raw));
            }
            return normalized(std::move(*text));
        };
        if (legacy) {
            if (length < 6 || (length - 6) % 8 != 0 ||
                std::uint64_t(packed) < std::uint64_t(decoded) + 715 || aligned < 37579) {
                ++index->skipped;
                continue;
            }
            const auto field = tail.subspan(6, length - 6);
            Bytes encoded(field.begin(), field.end());
            grf_detail::decode_name(encoded);
            const auto zero = std::ranges::find(encoded, std::byte{0});
            if (zero == encoded.end()) {
                ++index->skipped;
                continue;
            }
            name = decode({reinterpret_cast<const char*>(encoded.data()),
                           static_cast<std::size_t>(zero - encoded.begin())});
            packed -= decoded + 715;
            aligned -= 37579;
            flags |= (name.ends_with(".gnd") || name.ends_with(".gat") ||
                      name.ends_with(".act") || name.ends_with(".str")) ? 4u : 2u;
        } else {
            name = decode({reinterpret_cast<const char*>(tail.data()), length});
        }

        const auto relative = wide ? little<std::uint64_t>(fields, 13)
                                   : little<std::uint32_t>(fields, 13);
        if (relative > offset || packed > aligned || aligned > offset - relative) {
            ++index->skipped;
            continue;
        }
        index->entries.insert_or_assign(std::move(name),
            Entry{relative + 46, packed, aligned, decoded, flags});
    }
    index_ = std::move(index);
}

std::uint32_t GrfArchive::version() const noexcept { return index_->version; }
std::size_t GrfArchive::skipped_entries() const noexcept { return index_->skipped; }
std::size_t GrfArchive::escaped_names() const noexcept { return index_->escaped; }

std::vector<std::string> GrfArchive::paths() const {
    std::vector<std::string> names;
    names.reserve(index_->entries.size());
    for (const auto& item : index_->entries) names.push_back(item.first);
    std::ranges::sort(names);
    return names;
}

std::optional<Bytes> GrfArchive::read(std::string_view utf8_path) const {
    const auto it = index_->entries.find(normalized(std::string(utf8_path)));
    if (it == index_->entries.end()) return std::nullopt;
    const auto& entry = it->second;
    if (entry.flags & ~7u) throw std::runtime_error("Unsupported GRF payload flags");
    if (entry.aligned > 256 * 1024 * 1024) throw std::runtime_error("GRF payload is too large");
    if (!entry.packed && !entry.decoded) return Bytes{};
    const bool mixed = (entry.flags & 2) != 0;
    const bool encrypted = mixed || (entry.flags & 4) != 0;
    const auto source = index_->file->slice(entry.offset, encrypted ? entry.aligned : entry.packed);
    if (!encrypted) return inflate_bytes(source, entry.decoded);

    Bytes packed(source.begin(), source.end());
    const auto& name = it->first;
    // roBrowserLegacy GameFile.js applies this extension rule to every version.
    // rAthena grfio.cpp only derives it while reading 0x1xx tables and uses the
    // stored flag as is for 0x200; this follows roBrowserLegacy.
    const bool header_extension = name.ends_with(".gnd") || name.ends_with(".gat") ||
                                  name.ends_with(".act") || name.ends_with(".str");
    grf_detail::decode_body(packed, entry.packed, mixed && !header_extension);
    return inflate_bytes(std::span(packed).first(entry.packed), entry.decoded);
}

struct Vfs::Directory {
    std::filesystem::path root;
    std::unordered_map<std::string, std::filesystem::path> entries;
    std::size_t duplicates = 0;

    std::optional<Bytes> read(const std::string& path) const {
        const auto entry = entries.find(path);
        if (entry == entries.end()) return std::nullopt;
        std::error_code missing;
        const auto file = std::filesystem::canonical(root / entry->second, missing);
        // A file removed after mounting falls through to lower-priority sources.
        if (missing) return std::nullopt;
        const auto relative = file.lexically_relative(root);
        if (relative.empty() || *relative.begin() == ".." ||
            !std::filesystem::is_regular_file(file)) {
            throw std::runtime_error("VFS directory entry outside mounted root or not a regular file");
        }
        std::ifstream input(file, std::ios::binary | std::ios::ate);
        const auto size = input.tellg();
        if (size < 0 || size > 256 * 1024 * 1024) {
            throw std::runtime_error("Invalid VFS directory entry size");
        }
        Bytes bytes(static_cast<std::size_t>(size));
        input.seekg(0);
        if (!input || (!bytes.empty() && !input.read(reinterpret_cast<char*>(bytes.data()),
                                                      static_cast<std::streamsize>(bytes.size())))) {
            throw std::runtime_error("Cannot read VFS directory entry");
        }
        return bytes;
    }
};

void Vfs::mount(GrfArchive archive) { sources_.emplace_back(std::move(archive)); }

void Vfs::mount_directory(const std::filesystem::path& directory) {
    auto source = std::make_shared<Directory>();
    source->root = std::filesystem::canonical(directory);
    // Paths differing only in case (possible on Linux) map to one key; the
    // lexicographically smallest relative path wins so mounting is deterministic.
    for (const auto& file : std::filesystem::recursive_directory_iterator(
             source->root, std::filesystem::directory_options::skip_permission_denied)) {
        if (!std::filesystem::is_regular_file(file.symlink_status())) continue;
        const auto relative = file.path().lexically_relative(source->root);
        const auto utf8 = relative.generic_u8string();
        const auto key = normalized(std::string(utf8.begin(), utf8.end()));
        const auto [existing, inserted] = source->entries.emplace(key, relative);
        if (!inserted) {
            ++source->duplicates;
            if (relative.generic_u8string() < existing->second.generic_u8string()) existing->second = relative;
        }
    }
    sources_.emplace_back(std::move(source));
}

std::vector<std::string> Vfs::paths() const {
    std::unordered_set<std::string> keys;
    for (const auto& source : sources_) {
        if (const auto* archive = std::get_if<GrfArchive>(&source)) {
            auto names = archive->paths();
            for (auto& name : names) keys.insert(std::move(name));
        } else {
            for (const auto& entry : std::get<std::shared_ptr<const Directory>>(source)->entries) {
                keys.insert(entry.first);
            }
        }
    }
    std::vector<std::string> result(keys.begin(), keys.end());
    std::ranges::sort(result);
    return result;
}

std::optional<Bytes> Vfs::read(std::string_view utf8_path) const {
    const auto key = normalized(std::string(utf8_path));
    for (auto it = sources_.rbegin(); it != sources_.rend(); ++it) {
        auto contents = std::visit([&](const auto& source) -> std::optional<Bytes> {
            if constexpr (std::is_same_v<std::decay_t<decltype(source)>, GrfArchive>) {
                return source.read(key);
            } else {
                return source->read(key);
            }
        }, *it);
        if (contents) return contents;
    }
    return std::nullopt;
}

} // namespace ro
