#pragma once

#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <memory>
#include <optional>
#include <string>
#include <string_view>
#include <variant>
#include <vector>

namespace ro {

// Resolve names referenced inside legacy assets to normalized VFS paths.
[[nodiscard]] std::string decode_legacy_path(std::string_view cp949_path);
// CP949 as UTF-8, or nothing when the bytes are not valid CP949.
[[nodiscard]] std::optional<std::string> cp949_to_utf8(std::string_view cp949);

class GrfArchive {
public:
    // Accepts 0x1xx, 0x200 and 0x300. Malformed entries are skipped and counted
    // instead of failing the archive; names that are not valid CP949 are kept
    // under a %XX-escaped key.
    explicit GrfArchive(std::filesystem::path file);

    [[nodiscard]] std::uint32_t version() const noexcept;
    [[nodiscard]] std::size_t skipped_entries() const noexcept;
    [[nodiscard]] std::size_t escaped_names() const noexcept;
    [[nodiscard]] std::vector<std::string> paths() const;
    [[nodiscard]] std::optional<std::vector<std::byte>> read(std::string_view utf8_path) const;

private:
    struct Index;
    std::shared_ptr<const Index> index_;
};

class Vfs {
public:
    // Mount in increasing priority. The last source containing a path wins.
    // Finish mounting before sharing the VFS between reader threads.
    void mount(GrfArchive archive);
    void mount_directory(const std::filesystem::path& directory);
    [[nodiscard]] std::vector<std::string> paths() const;
    [[nodiscard]] std::optional<std::vector<std::byte>> read(std::string_view utf8_path) const;

private:
    struct Directory;
    using Source = std::variant<GrfArchive, std::shared_ptr<const Directory>>;
    std::vector<Source> sources_;
};

} // namespace ro
