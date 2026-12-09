#include <ro/grf.hpp>

#include <array>
#include <chrono>
#include <filesystem>
#include <fstream>
#include <future>
#include <iostream>
#include <stdexcept>
#include <zlib.h>

namespace {

using Buffer = std::vector<unsigned char>;

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

void append(Buffer& bytes, std::uint64_t number, unsigned size) {
    for (unsigned i = 0; i < size; ++i) {
        bytes.push_back(static_cast<unsigned char>((number >> (8 * i)) & 0xff));
    }
}

Buffer compress_bytes(const Buffer& input) {
    uLongf size = compressBound(static_cast<uLong>(input.size()));
    Buffer result(size);
    require(compress(result.data(), &size, input.data(), static_cast<uLong>(input.size())) == Z_OK,
            "Fixture compression failed");
    result.resize(size);
    return result;
}

class FixtureDirectory {
public:
    FixtureDirectory() {
        const auto tick = std::chrono::steady_clock::now().time_since_epoch().count();
        path = std::filesystem::temp_directory_path() / ("ro_grf_test_" + std::to_string(tick));
        require(std::filesystem::create_directory(path), "Cannot create fixture directory");
    }

    ~FixtureDirectory() {
        std::error_code ignored;
        std::filesystem::remove_all(path, ignored);
    }

    std::filesystem::path path;
};

void write_archive(const std::filesystem::path& path, unsigned version,
                   unsigned char payload, bool truncate_index = false) {
    constexpr std::string_view signature = "Master of Magic";
    constexpr std::array<unsigned char, 15> name{
        'D','A','T','A','\\',0xb0,0xa1,'\\','T','e','s','t','.','x',0
    };
    auto packed = compress_bytes({payload});

    Buffer index(name.begin(), name.end());
    append(index, packed.size(), 4);
    append(index, packed.size(), 4);
    append(index, 1, 4);
    append(index, 1, 1);
    append(index, 0, version == 0x300 ? 8 : 4);
    const auto compressed_index = compress_bytes(index);

    Buffer file(signature.begin(), signature.end());
    file.resize(30);
    append(file, packed.size(), version == 0x300 ? 8 : 4);
    if (version == 0x200) append(file, 0, 4);
    append(file, version == 0x300 ? 1 : 8, 4);
    append(file, version, 4);
    file.insert(file.end(), packed.begin(), packed.end());
    if (version == 0x300) append(file, 0, 4);
    append(file, compressed_index.size(), 4);
    append(file, index.size(), 4);
    file.insert(file.end(), compressed_index.begin(), compressed_index.end());
    if (truncate_index) file.pop_back();

    std::ofstream out(path, std::ios::binary);
    out.write(reinterpret_cast<const char*>(file.data()), static_cast<std::streamsize>(file.size()));
    require(bool(out), "Cannot write GRF fixture");
}

void check_value(const ro::Vfs& files, unsigned char expected) {
    const auto bytes = files.read("DATA/\xea\xb0\x80/Test.X");
    require(bytes && *bytes == std::vector{std::byte(expected)}, "Incorrect GRF payload");
}

} // namespace

int main() try {
    // review ro_core#6: CP949 to UTF-8 checks every conversion step.
    require(ro::decode_legacy_path("data/\xb0\xa1") == "data/\xea\xb0\x80", "CP949 path not converted");
    bool invalid = false;
    try {
        (void)ro::decode_legacy_path("data/\xff\xff\x80");
    } catch (const std::runtime_error&) {
        invalid = true;
    }
    require(invalid, "Invalid CP949 path accepted");
    FixtureDirectory fixture;
    write_archive(fixture.path / "base.grf", 0x200, 'a');
    write_archive(fixture.path / "overlay.grf", 0x300, 'b');
    write_archive(fixture.path / "truncated.grf", 0x300, 'c', true);
    const ro::GrfArchive base(fixture.path / "base.grf");
    const ro::GrfArchive overlay(fixture.path / "overlay.grf");
    require(base.version() == 0x200 && overlay.version() == 0x300, "Incorrect GRF version");
    require(base.paths() == std::vector<std::string>{"data/\xea\xb0\x80/test.x"}, "Incorrect CP949 conversion");

    ro::Vfs vfs;
    vfs.mount(base);
    check_value(vfs, 'a');
    vfs.mount(overlay);
    check_value(vfs, 'b');
    require(!vfs.read("missing"), "Missing entry unexpectedly resolved");
    std::vector<std::future<void>> workers;
    for (unsigned i = 0; i < 4; ++i) {
        workers.push_back(std::async(std::launch::async, [&vfs] {
            for (unsigned n = 0; n < 50; ++n) check_value(vfs, 'b');
        }));
    }
    for (auto& worker : workers) worker.get();

    const auto directory = fixture.path / "loose";
    const auto korean = std::filesystem::path(u8"\uac00");
    std::filesystem::create_directories(directory / "Data" / korean);
    std::ofstream(directory / "Data" / korean / "Test.X", std::ios::binary).put('c');
    std::ofstream(directory / "Data" / "Extra.X", std::ios::binary).close();
    vfs.mount_directory(directory);
    check_value(vfs, 'c');
    require(vfs.paths() == std::vector<std::string>{"data/extra.x", "data/\xea\xb0\x80/test.x"},
            "VFS should list each virtual path once");
    const auto empty = vfs.read("DATA\\Extra.X");
    require(empty && empty->empty(), "Missing empty loose file");
    require(!vfs.read("../base.grf"), "Loose mount exposed an unindexed path");
    vfs.mount(overlay);
    check_value(vfs, 'b');

    bool rejected = false;
    try {
        const ro::GrfArchive corrupt(fixture.path / "truncated.grf");
    } catch (const std::runtime_error&) {
        rejected = true;
    }
    require(rejected, "Truncated index was accepted");
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}
