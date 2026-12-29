#include "plugins/plugin_manifest.hpp"

#include "control/control_json.hpp"

#include <algorithm>
#include <array>
#include <cctype>
#include <fstream>
#include <set>
#include <sstream>
#include <system_error>

namespace client::plugins {

namespace {

using control::Json;
namespace fs = std::filesystem;

std::string utf8(const fs::path& path) {
    const auto text = path.u8string();
    return {text.begin(), text.end()};
}

fs::path from_utf8(const std::string& text) { return {reinterpret_cast<const char8_t*>(text.c_str())}; }

// Well-formed UTF-8 without control characters: these strings reach the font, file names and CreateProcessW.
bool clean_text(std::string_view text, bool allow_empty = false) {
    if (text.empty()) return allow_empty;
    for (std::size_t i = 0; i < text.size();) {
        const auto c = static_cast<unsigned char>(text[i]);
        if (c < 0x20 || c == 0x7f) return false;
        std::size_t more = c < 0x80 ? 0 : c >= 0xc2 && c <= 0xdf ? 1 : (c & 0xf0) == 0xe0 ? 2 : c >= 0xf0 && c <= 0xf4 ? 3 : 9;
        if (more == 9 || i + more >= text.size() + (more ? 0 : 1)) return false;
        std::uint32_t code = more == 0 ? c : more == 1 ? c & 0x1f : more == 2 ? c & 0x0f : c & 0x07;
        for (std::size_t k = 1; k <= more; ++k) {
            const auto next = static_cast<unsigned char>(text[i + k]);
            if ((next & 0xc0) != 0x80) return false;
            code = code << 6 | (next & 0x3f);
        }
        if ((more == 2 && code < 0x800) || (more == 3 && (code < 0x10000 || code > 0x10ffff)) ||
            (code >= 0xd800 && code <= 0xdfff) || (code >= 0x80 && code < 0xa0)) {
            return false;
        }
        i += more + 1;
    }
    return true;
}

bool device_name(std::string_view name) {
    static constexpr std::string_view names[]{"con", "prn", "aux", "nul"};
    if (std::ranges::find(names, name) != std::end(names)) return true;
    return name.size() == 4 && (name.starts_with("com") || name.starts_with("lpt")) &&
           std::isdigit(static_cast<unsigned char>(name[3]));
}

// MAJOR.MINOR.PATCH with an optional -pre / +build tail.
bool valid_version(std::string_view text) {
    if (text.empty() || text.size() > 32) return false;
    std::size_t at = 0;
    for (int part = 0; part < 3; ++part) {
        const auto from = at;
        while (at < text.size() && std::isdigit(static_cast<unsigned char>(text[at]))) ++at;
        if (at == from) return false;
        if (part < 2 && (at >= text.size() || text[at++] != '.')) return false;
    }
    if (at == text.size()) return true;
    if (text[at] != '-' && text[at] != '+') return false;
    return at + 1 < text.size() && std::ranges::all_of(text.substr(at + 1), [](unsigned char c) {
               return std::isalnum(c) || c == '.' || c == '-' || c == '+';
           });
}

bool inside(const fs::path& child, const fs::path& parent) {
    auto c = child.begin();
    for (auto p = parent.begin(); p != parent.end(); ++p, ++c) {
        if (p->empty()) continue; // a trailing separator
        if (c == child.end() || *c != *p) return false;
    }
    return c != child.end();
}

// Why this entry point is refused, or empty.
std::string check_entrypoint(const std::string& text, const fs::path& folder) {
    if (!clean_text(text) || text.size() > 260) return "執行檔路徑無效";
    // ':' covers drive letters and alternate data streams.
    if (text.find_first_of(":*?\"<>|") != std::string::npos) return "執行檔路徑含有不允許的字元";
    const auto relative = from_utf8(text);
    if (relative.is_absolute() || relative.has_root_directory() || relative.has_root_name()) {
        return "執行檔必須是外掛資料夾內的相對路徑";
    }
    for (const auto& part : relative) {
        const auto name = utf8(part);
        if (name == "..") return "執行檔路徑不得離開外掛資料夾";
        // Windows drops trailing dots and spaces, so "a.exe." would open another name than the one checked.
        if (name != "." && !name.empty() && (name.back() == '.' || name.back() == ' ')) return "執行檔路徑無效";
    }
#ifdef _WIN32
    // Only a real program: CreateProcessW hands .bat and .cmd to cmd.exe, which is a shell.
    auto extension = utf8(relative.extension());
    std::ranges::transform(extension, extension.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    if (extension != ".exe") return "執行檔必須是 .exe";
#endif
    std::error_code error;
    const auto full = folder / relative;
    if (!fs::is_regular_file(full, error)) return "找不到執行檔 " + text;
    const auto real = fs::canonical(full, error);
    if (error) return "無法讀取執行檔 " + text;
    const auto real_folder = fs::canonical(folder, error);
    if (error || !inside(real, real_folder)) return "執行檔路徑不得離開外掛資料夾";
    return {};
}

// skip_unknown: for names that a client of a later version may know.
bool read_permissions(const Json& list, std::set<std::string>& seen, std::vector<std::string>& out, std::string& why,
                      bool skip_unknown = false) {
    if (list.is_null()) return true;
    if (!list.is_array()) return why = "permissions 必須是字串清單", false;
    for (const auto& entry : list.as_array()) {
        if (!entry.is_string()) return why = "permissions 必須是字串清單", false;
        const auto& name = entry.as_string();
        if (skip_unknown && !is_known_permission(name)) continue;
        if (!is_known_permission(name)) return why = "不認得的權限 " + (clean_text(name) ? name.substr(0, 64) : "（無法顯示）"), false;
        if (seen.insert(name).second) out.push_back(name);
    }
    return true;
}

std::optional<int> whole(const Json& value) {
    const double n = value.as_number(-1);
    if (!value.is_number() || n < 0 || n > 1e6 || n != double(int(n))) return std::nullopt;
    return int(n);
}

} // namespace

const std::vector<std::string>& known_permissions() {
    static const std::vector<std::string> names{
        "read.self", "read.world", "read.bag", "read.skills", "read.party", "query.catalog", "query.path",
        "ui.panel", "ui.map_overlay", "command.local", "input.binding", "store.own",
        "control.acquire", "act.session.login", "act.char.select", "act.char.create",
        "act.move", "act.attack", "act.skill", "act.item", "act.pickup", "act.equip", "act.companion", "act.party",
        "act.navigate", "act.dialog", "act.shop.buy", "act.shop.sell", "act.shop.repair", "act.refine",
        "act.storage.deposit", "act.storage.withdraw", "act.allocate.stat", "act.allocate.skill",
    };
    return names;
}

bool is_known_permission(std::string_view name) { return std::ranges::find(known_permissions(), name) != known_permissions().end(); }

bool valid_plugin_id(std::string_view id) {
    if (id.empty() || id.size() > 32 || id.front() == '-' || id.back() == '-' || device_name(id)) return false;
    return std::ranges::all_of(id, [](char c) { return (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'; });
}

std::optional<Manifest> parse_manifest(std::string_view text, const fs::path& folder, std::string* error) {
    const auto fail = [&](std::string why) -> std::optional<Manifest> {
        if (error) *error = std::move(why);
        return std::nullopt;
    };
    if (text.size() > max_manifest_bytes) return fail("plugin.json 超過 64 KiB");
    std::string parse_error;
    const auto json = Json::parse(text, &parse_error);
    if (!json || !json->is_object()) return fail("plugin.json 不是有效的 JSON 物件" + (parse_error.empty() ? "" : "：" + parse_error));

    Manifest out;
    out.folder = folder;
    out.id = (*json)["id"].as_string();
    if (!valid_plugin_id(out.id)) return fail("id 無效（小寫英數與 -，最多 32 字）");
    out.name = (*json)["name"].as_string();
    if (!clean_text(out.name) || out.name.size() > 96) return fail("name 無效");
    out.version = (*json)["version"].as_string();
    if (!valid_version(out.version)) return fail("version 必須是 1.2.3 形式");

    const auto& api = (*json)["client_api"];
    const auto major = whole(api["major"]);
    const auto minor = api.has("min_minor") ? whole(api["min_minor"]) : std::optional<int>(0);
    if (!major || !minor) return fail("client_api 無效");
    if (*major != client_api_major || *minor > client_api_minor) {
        return fail("需要外掛介面 " + std::to_string(*major) + "." + std::to_string(*minor) + "，本客戶端是 " +
                    std::to_string(client_api_major) + "." + std::to_string(client_api_minor));
    }
    out.protocol_major = *major, out.protocol_minor = *minor;

#if defined(_WIN32)
    constexpr const char* platform = "windows";
#elif defined(__APPLE__)
    constexpr const char* platform = "macos";
#else
    constexpr const char* platform = "linux";
#endif
    out.entrypoint = (*json)["executable"][platform].as_string();
    if (out.entrypoint.empty()) return fail("沒有這個作業系統的執行檔");
    if (auto why = check_entrypoint(out.entrypoint, folder); !why.empty()) return fail(std::move(why));

    if (const auto& args = (*json)["args"]; !args.is_null()) {
        if (!args.is_array() || args.as_array().size() > max_args) return fail("args 無效");
        for (const auto& arg : args.as_array()) {
            if (!arg.is_string() || arg.as_string().size() > max_arg_bytes || !clean_text(arg.as_string(), true)) {
                return fail("args 無效");
            }
            out.args.push_back(arg.as_string());
        }
    }
    std::set<std::string> seen;
    std::string why;
    if (!read_permissions((*json)["permissions"], seen, out.permissions, why) ||
        !read_permissions((*json)["optional_permissions"], seen, out.optional_permissions, why) ||
        !read_permissions((*json)["newer_permissions"], seen, out.optional_permissions, why, true)) {
        return fail(why);
    }
    return out;
}

std::optional<Manifest> load_manifest(const fs::path& folder, std::string* error) {
    const auto fail = [&](std::string why) -> std::optional<Manifest> {
        if (error) *error = std::move(why);
        return std::nullopt;
    };
    std::error_code code;
    const auto file = folder / "plugin.json";
    if (!fs::is_regular_file(file, code)) return fail("沒有 plugin.json");
    std::ifstream in(file, std::ios::binary);
    if (!in) return fail("無法讀取 plugin.json");
    std::string text(max_manifest_bytes + 1, '\0'); // one more than allowed, so a longer file is seen as too long
    in.read(text.data(), std::streamsize(text.size()));
    text.resize(std::size_t(in.gcount()));
    auto manifest = parse_manifest(text, folder, error);
    if (manifest && utf8(folder.filename()) != manifest->id) return fail("資料夾名稱必須和 id（" + manifest->id + "）相同");
    return manifest;
}

ManifestScan scan_plugins(const fs::path& root) {
    ManifestScan out;
    std::error_code error;
    std::vector<fs::path> folders;
    for (fs::directory_iterator it(root, error), end; !error && it != end; it.increment(error)) {
        std::error_code ignored;
        if (it->is_directory(ignored) && fs::exists(it->path() / "plugin.json", ignored)) folders.push_back(it->path());
    }
    std::ranges::sort(folders);
    for (const auto& folder : folders) {
        const auto name = utf8(folder.filename());
        if (out.manifests.size() >= max_plugins) {
            out.bad.push_back({name, "外掛超過 " + std::to_string(max_plugins) + " 個"});
            continue;
        }
        std::string why;
        try {
            if (auto manifest = load_manifest(folder, &why)) out.manifests.push_back(std::move(*manifest));
            else out.bad.push_back({name, why});
        } catch (const std::exception& e) { // file names the C++ library cannot convert
            out.bad.push_back({name, e.what()});
        }
    }
    return out;
}

} // namespace client::plugins
