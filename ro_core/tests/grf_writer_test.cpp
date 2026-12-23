#include <ro/grf.hpp>
#include <ro/grf_writer.hpp>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

using Bytes = std::vector<std::byte>;
namespace fs = std::filesystem;

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

class FixtureDirectory {
public:
    FixtureDirectory() {
        const auto tick = std::chrono::steady_clock::now().time_since_epoch().count();
        path = fs::temp_directory_path() / ("ro_grf_writer_test_" + std::to_string(tick));
        require(fs::create_directory(path), "Cannot create fixture directory");
    }
    ~FixtureDirectory() {
        std::error_code ignored;
        fs::remove_all(path, ignored);
    }
    fs::path path;
};

Bytes text(std::string_view value) {
    Bytes bytes(value.size());
    std::ranges::transform(value, bytes.begin(), [](char c) { return std::byte(static_cast<unsigned char>(c)); });
    return bytes;
}

Bytes noise(std::size_t size, std::uint32_t seed) {
    Bytes bytes(size);
    for (auto& b : bytes) {
        seed = seed * 1664525u + 1013904223u; // LCG, Numerical Recipes constants
        b = std::byte(seed >> 24);
    }
    return bytes;
}

Bytes file_bytes(const fs::path& path) {
    std::ifstream input(path, std::ios::binary);
    std::vector<char> raw((std::istreambuf_iterator<char>(input)), std::istreambuf_iterator<char>());
    Bytes bytes(raw.size());
    std::ranges::transform(raw, bytes.begin(), [](char c) { return std::byte(static_cast<unsigned char>(c)); });
    return bytes;
}

std::uint64_t little(const Bytes& bytes, std::size_t offset, unsigned size) {
    std::uint64_t value = 0;
    for (unsigned i = 0; i < size; ++i) value |= std::uint64_t(std::to_integer<unsigned>(bytes[offset + i])) << (8 * i);
    return value;
}

// "유저인터페이스" (user interface), the folder twRO keeps most UI textures in.
const std::string korean_utf8 = "data\\texture\\\xEC\x9C\xA0\xEC\xA0\x80\xEC\x9D\xB8\xED\x84\xB0"
                                "\xED\x8E\x98\xEC\x9D\xB4\xEC\x8A\xA4\\Basic.BMP";

void round_trip(const fs::path& folder, std::uint32_t version, int level) {
    const auto output = folder / ("v" + std::to_string(version) + "_l" + std::to_string(level) + ".grf");
    struct Item { std::string name; Bytes data; };
    std::vector<Item> items;
    items.push_back({"data\\empty.txt", {}});
    items.push_back({"data\\binary.bin", noise(70000, 7)});
    items.push_back({"data/forward/slash.txt", text("separators are stored as backslashes")});
    items.push_back({korean_utf8, noise(1234, 3)});
    for (int i = 0; i < 300; ++i) {
        items.push_back({"data\\many\\file" + std::to_string(i) + ".txt",
                         text(std::string(static_cast<std::size_t>(i * 7), char('a' + i % 26)))});
    }
    // > 1 MiB through add_file so the reader loop runs more than one chunk.
    const auto big_source = folder / "big.bin";
    const auto big = noise(3 * 1024 * 1024 + 17, 11);
    {
        std::ofstream out(big_source, std::ios::binary);
        out.write(reinterpret_cast<const char*>(big.data()), static_cast<std::streamsize>(big.size()));
    }

    ro::GrfWriter writer(output, {version, level});
    for (const auto& item : items) {
        auto raw = ro::encode_cp949_path(item.name);
        require(raw.has_value(), "encode " + item.name);
        require(!writer.add(*raw, item.data), "unexpected replace");
    }
    require(!writer.add_file("data\\big.bin", big_source), "unexpected replace (file)");
    const auto summary = writer.finish();
    require(summary.files == items.size() + 1, "summary files");
    require(summary.archive_bytes == fs::file_size(output), "summary archive size");
    require(!fs::exists(fs::path(output).concat(".partial")), "partial left behind");

    const auto header = file_bytes(output);
    require(little(header, 42, 4) == version, "header version");
    if (version == 0x300) {
        require(std::string(reinterpret_cast<const char*>(header.data()), 16) == std::string("Event Horizon\0c\0", 16),
                "0x300 magic");
        require(little(header, 38, 4) == items.size() + 1, "0x300 count");
    } else {
        require(std::string(reinterpret_cast<const char*>(header.data()), 16) == std::string("Master of Magic\0", 16),
                "0x200 magic");
        require(little(header, 34, 4) == 0 && little(header, 38, 4) == items.size() + 1 + 7, "0x200 seed/count");
    }

    const ro::GrfArchive archive(output);
    require(archive.version() == version, "reader version");
    require(archive.skipped_entries() == 0 && archive.escaped_names() == 0, "reader skipped or escaped");
    require(archive.paths().size() == items.size() + 1, "reader count");
    for (const auto& item : items) {
        const auto read = archive.read(item.name);
        require(read.has_value(), "missing " + item.name);
        require(*read == item.data, "bytes differ " + item.name);
    }
    require(archive.read("data/big.bin") == big, "big file differs");
    // GrfArchive lists names decoded to UTF-8, lowercase, '/' separators.
    const auto paths = archive.paths();
    require(std::ranges::find(paths, ro::decode_legacy_path(*ro::encode_cp949_path(korean_utf8))) != paths.end(),
            "korean path not listed");
    require(std::ranges::find(paths, "data/forward/slash.txt") != paths.end(), "slash path");

    if (level == 0) {
        // Stored zlib stream: never smaller than the data.
        require(summary.archive_bytes > summary.input_bytes, "level 0 should store");
    }
}

void duplicates(const fs::path& folder) {
    const auto output = folder / "dup.grf";
    ro::GrfWriter writer(output);
    require(!writer.add("data\\Same.txt", text("first")), "first add");
    require(!writer.add("data\\other.txt", text("other")), "other add");
    require(writer.add("DATA/same.TXT", text("second")), "duplicate not reported");
    const auto summary = writer.finish();
    require(summary.files == 2 && summary.replaced == 1, "duplicate summary");
    const ro::GrfArchive archive(output);
    require(archive.paths().size() == 2, "duplicate count");
    require(archive.read("data/same.txt") == text("second"), "last one wins");
}

// append: only the named entries change, and until finish() the archive is the old one.
void append(const fs::path& folder, std::uint32_t version) {
    const auto archive = folder / ("append" + std::to_string(version) + ".grf");
    const auto undo = fs::path(archive).concat(".undo");
    {
        ro::GrfWriter writer(archive, {version, 6});
        writer.add("data\\keep.bin", noise(5000, 5));
        writer.add("data\\Town.glb", noise(9000, 6));
        writer.add(*ro::encode_cp949_path(korean_utf8), text("korean"));
        writer.finish();
    }
    const auto before = file_bytes(archive);

    {
        auto writer = ro::GrfWriter::append(archive);
        require(writer.contains("DATA/town.glb") && !writer.contains("data\\other.glb"), "append contains");
        writer.add("data\\town.glb", noise(20000, 8));
        const auto during = file_bytes(archive);
        require(std::equal(before.begin(), before.end(), during.begin()), "the old archive is whole before finish");
    }
    require(file_bytes(archive) == before && !fs::exists(undo), "an abandoned append changed the archive");

    ro::GrfWriteSummary summary;
    {
        auto writer = ro::GrfWriter::append(archive);
        require(writer.add("data\\town.glb", noise(20000, 8)), "append replaces");
        require(!writer.add("data\\new.txt", text("new")), "append adds");
        summary = writer.finish();
    }
    require(summary.files == 4 && summary.replaced == 1 && summary.archive_bytes == fs::file_size(archive), "append summary");
    const auto after = file_bytes(archive);
    require(std::equal(before.begin() + 46, before.end(), after.begin() + 46), "append wrote over old data");
    {
        const ro::GrfArchive read(archive);
        require(read.version() == version && read.paths().size() == 4 && read.skipped_entries() == 0, "append index");
        require(read.read("data/town.glb") == noise(20000, 8), "replaced entry");
        require(read.read("data/keep.bin") == noise(5000, 5), "kept entry");
        require(read.read("data/new.txt") == text("new"), "added entry");
        require(read.read(korean_utf8) == text("korean"), "kept korean entry");
    }

    ro::undo_grf_append(archive);
    require(file_bytes(archive) == before && !fs::exists(undo), "undo gives the old archive back");
    bool threw = false;
    try { ro::undo_grf_append(archive); } catch (const std::runtime_error&) { threw = true; }
    require(threw, "undo without a record");

    // The record of another archive is refused.
    {
        auto writer = ro::GrfWriter::append(archive);
        writer.add("data\\town.glb", text("x"));
        writer.finish();
    }
    fs::remove(archive);
    {
        ro::GrfWriter writer(archive, {version, 6});
        writer.add("data\\a.txt", text("a"));
        writer.finish();
    }
    const auto other = file_bytes(archive);
    threw = false;
    try { ro::undo_grf_append(archive); } catch (const std::runtime_error&) { threw = true; }
    require(threw && file_bytes(archive) == other, "undo of another archive");
}

void empty_archive(const fs::path& folder) {
    for (const std::uint32_t version : {0x200u, 0x300u}) {
        const auto output = folder / ("empty" + std::to_string(version) + ".grf");
        ro::GrfWriter writer(output, {version, 6});
        require(writer.finish().files == 0, "empty summary");
        const ro::GrfArchive archive(output);
        require(archive.paths().empty(), "empty archive lists files");
    }
}

void refusals(const fs::path& folder) {
    // 0x200 stores offsets in 32 bits; checked by logic, no 4 GiB file.
    require(ro::grf_offsets_fit(0x200, 0xffffffffull), "0x200 at 4 GiB - 1");
    require(!ro::grf_offsets_fit(0x200, 0x100000000ull), "0x200 past 4 GiB");
    require(ro::grf_offsets_fit(0x300, 0x100000000ull * 64), "0x300 past 4 GiB");

    const auto existing = folder / "exists.grf";
    std::ofstream(existing) << "x";
    bool threw = false;
    try { ro::GrfWriter writer(existing); } catch (const std::runtime_error&) { threw = true; }
    require(threw, "existing output accepted");
    require(fs::file_size(existing) == 1, "existing output touched");

    threw = false;
    try { ro::GrfWriter writer(folder / "bad.grf", {0x201, 6}); } catch (const std::invalid_argument&) { threw = true; }
    require(threw, "bad version accepted");
    threw = false;
    try { ro::GrfWriter writer(folder / "bad.grf", {0x300, 10}); } catch (const std::invalid_argument&) { threw = true; }
    require(threw, "bad level accepted");

    const auto abandoned = folder / "abandoned.grf";
    {
        ro::GrfWriter writer(abandoned);
        writer.add("data\\a.txt", text("a"));
    }
    require(!fs::exists(abandoned) && !fs::exists(fs::path(abandoned).concat(".partial")),
            "abandoned writer left a file");

    // CP949 has no emoji; the encoder must refuse rather than write '?'.
    require(!ro::encode_cp949_path("data\\\xF0\x9F\x98\x80.txt").has_value(), "emoji encoded");
    require(ro::encode_cp949_path("data\\plain.txt") == "data\\plain.txt", "ascii changed");
    const auto korean = ro::encode_cp949_path(korean_utf8);
    require(korean && korean->size() == korean_utf8.size() - 7, "korean is 2 bytes per syllable in CP949");
}

} // namespace

int main() try {
    FixtureDirectory folder;
    for (const std::uint32_t version : {0x200u, 0x300u}) {
        for (const int level : {0, 6, 9}) round_trip(folder.path, version, level);
    }
    duplicates(folder.path);
    append(folder.path, 0x200);
    append(folder.path, 0x300);
    empty_archive(folder.path);
    refusals(folder.path);
    std::cout << "ro_grf_writer_test passed\n";
    return 0;
} catch (const std::exception& error) {
    std::cerr << "ro_grf_writer_test: " << error.what() << '\n';
    return 1;
}
