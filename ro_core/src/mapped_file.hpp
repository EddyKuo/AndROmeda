#pragma once

#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <limits>
#include <span>
#include <stdexcept>
#include <system_error>

#ifdef _WIN32
#include <windows.h>
#else
#include <cerrno>
#include <fcntl.h>
#include <sys/mman.h>
#include <sys/stat.h>
#include <unistd.h>
#endif

namespace ro::grf_detail {

// Archive files must remain immutable for the lifetime of the view.
class MappedFile {
public:
    explicit MappedFile(const std::filesystem::path& path) {
#ifdef _WIN32
        const auto file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ,
                                      nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE) fail(GetLastError(), "CreateFileW");
        LARGE_INTEGER length{};
        if (!GetFileSizeEx(file, &length)) {
            const auto error = GetLastError();
            CloseHandle(file);
            fail(error, "GetFileSizeEx");
        }
        if (!valid_size(length.QuadPart)) {
            CloseHandle(file);
            throw std::runtime_error("Invalid archive size for memory mapping");
        }
        const auto mapping = CreateFileMappingW(file, nullptr, PAGE_READONLY, 0, 0, nullptr);
        const auto mapping_error = GetLastError();
        CloseHandle(file);
        if (!mapping) fail(mapping_error, "CreateFileMappingW");
        const auto* view = MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, 0);
        const auto view_error = GetLastError();
        CloseHandle(mapping);
        if (!view) fail(view_error, "MapViewOfFile");
        bytes_ = {static_cast<const std::byte*>(view), static_cast<std::size_t>(length.QuadPart)};
#else
        const int file = open(path.c_str(), O_RDONLY | O_CLOEXEC);
        if (file < 0) fail(errno, "open");
        struct stat info{};
        if (fstat(file, &info) != 0) {
            const auto error = errno;
            close(file);
            fail(error, "fstat");
        }
        if (!S_ISREG(info.st_mode) || !valid_size(info.st_size)) {
            close(file);
            throw std::runtime_error("Invalid archive size or file type for memory mapping");
        }
        const auto length = static_cast<std::size_t>(info.st_size);
        const auto* view = mmap(nullptr, length, PROT_READ, MAP_PRIVATE, file, 0);
        const auto error = errno;
        close(file);
        if (view == MAP_FAILED) fail(error, "mmap");
        bytes_ = {static_cast<const std::byte*>(view), length};
#endif
    }

    ~MappedFile() {
#ifdef _WIN32
        UnmapViewOfFile(bytes_.data());
#else
        munmap(const_cast<std::byte*>(bytes_.data()), bytes_.size());
#endif
    }

    MappedFile(const MappedFile&) = delete;
    MappedFile& operator=(const MappedFile&) = delete;

    std::size_t size() const noexcept { return bytes_.size(); }

    std::span<const std::byte> slice(std::uint64_t offset, std::size_t length) const {
        if (offset > bytes_.size() || length > bytes_.size() - offset) {
            throw std::runtime_error("GRF read outside archive");
        }
        return bytes_.subspan(static_cast<std::size_t>(offset), length);
    }

private:
    static bool valid_size(std::int64_t length) noexcept {
        return length > 0 && static_cast<std::uint64_t>(length) <= std::numeric_limits<std::size_t>::max();
    }

    [[noreturn]] static void fail(int code, const char* operation) {
        throw std::system_error(code, std::system_category(), operation);
    }

    std::span<const std::byte> bytes_;
};

} // namespace ro::grf_detail
