#include "ui/hotkeys.hpp"

#include "app/preferences.hpp"
#include "ui/ui.hpp"

#include <SDL3/SDL_filesystem.h>
#include <SDL3/SDL_stdinc.h>

#include <algorithm>
#include <chrono>
#include <cstdio>
#include <fstream>

#define STB_IMAGE_WRITE_IMPLEMENTATION
#define STB_IMAGE_WRITE_STATIC
#include <stb_image_write.h>

using namespace ui;

namespace hotkeys {

// --- History.js ---

void ChatHistory::push(const std::string& line) {
    constexpr std::size_t cache_size = 50; // History.js CACHE_SIZE
    if (list_.empty() || list_.back() != line) {
        if (unique_) std::erase(list_, line);
        if (list_.size() >= cache_size) list_.erase(list_.begin());
        list_.push_back(line);
    }
    index_ = list_.size();
}

std::string ChatHistory::previous() {
    if (index_ > 0) --index_;
    return index_ < list_.size() ? list_[index_] : std::string{};
}

std::string ChatHistory::next() {
    if (index_ < list_.size()) ++index_;
    return index_ < list_.size() ? list_[index_] : std::string{};
}

TextFocus text_focus(bool game_windows_typing, bool chat_typing, bool amount_open, bool npc_input) {
    // The order SDL_EVENT_TEXT_INPUT always used (client_events.cpp).
    if (game_windows_typing) return TextFocus::game_windows;
    if (chat_typing) return TextFocus::chat;
    if (amount_open) return TextFocus::amount;
    if (npc_input) return TextFocus::npc;
    return TextFocus::none;
}

ClipboardKey clipboard_key(SDL_Keycode key, SDL_Keymod mod) {
    const bool ctrl = (mod & SDL_KMOD_CTRL) != 0, shift = (mod & SDL_KMOD_SHIFT) != 0;
    if (mod & (SDL_KMOD_ALT | SDL_KMOD_MODE)) return ClipboardKey::none; // AltGraph: typing
    if (ctrl && !shift) {
        if (key == SDLK_V) return ClipboardKey::paste;
        if (key == SDLK_C || key == SDLK_INSERT) return ClipboardKey::copy;
        if (key == SDLK_X) return ClipboardKey::cut;
    }
    if (shift && !ctrl && key == SDLK_INSERT) return ClipboardKey::paste;
    return ClipboardKey::none;
}

std::vector<std::string> pasted_characters(std::string_view clipboard) {
    constexpr std::size_t most = 200; // ChatBox::type takes no more bytes than this either
    std::vector<std::string> out;
    std::size_t blanks = 0; // at the end of out
    for (std::size_t at = 0; at < clipboard.size() && out.size() < most;) {
        const auto lead = static_cast<unsigned char>(clipboard[at]);
        if (lead == '\n' || lead == '\r') {
            if (!out.empty()) break;
            ++at;
            continue;
        }
        const std::size_t size = lead < 0x80 ? 1 : (lead & 0xe0) == 0xc0 ? 2 : (lead & 0xf0) == 0xe0 ? 3 : (lead & 0xf8) == 0xf0 ? 4 : 0;
        if (size == 0 || at + size > clipboard.size()) { // not UTF-8
            ++at;
            continue;
        }
        const auto one = clipboard.substr(at, size);
        at += size;
        const bool blank = lead == ' ' || lead == '\t';
        if ((blank && out.empty()) || (!blank && lead < 0x20) || lead == 0x7f || one == "\xef\xbb\xbf") continue;
        out.emplace_back(blank ? std::string_view(" ") : one);
        blanks = blank ? blanks + 1 : 0;
    }
    out.resize(out.size() - blanks);
    return out;
}

bool chat_passes_shortcut(SDL_Keycode key, SDL_Keymod mod) {
    if (key >= SDLK_F1 && key <= SDLK_F10) return true;
    if (key >= SDLK_F13 && key <= SDLK_F24) return true;
    if (key == SDLK_F11 || key == SDLK_F12) return false;
    const bool alt = (mod & SDL_KMOD_ALT) != 0, ctrl = (mod & SDL_KMOD_CTRL) != 0;
    if ((mod & SDL_KMOD_MODE) || (alt && ctrl)) return false; // AltGraph: typing
    switch (key) {
    case SDLK_LALT:
    case SDLK_RALT:
    case SDLK_LCTRL:
    case SDLK_RCTRL:
    case SDLK_LSHIFT:
    case SDLK_RSHIFT: return false;
    default: break;
    }
    if (ctrl) {
        return key != SDLK_C && key != SDLK_V && key != SDLK_X && key != SDLK_A && key != SDLK_Z && key != SDLK_Y;
    }
    if (alt) {
        return key != SDLK_LEFT && key != SDLK_RIGHT && key != SDLK_UP && key != SDLK_DOWN && key != SDLK_BACKSPACE &&
               key != SDLK_DELETE && key != SDLK_HOME && key != SDLK_END;
    }
    return false;
}

// --- ChatBox.js updateHeight ---

int chat_height_lines(int index) {
    // HeightList[index] / MAGIC_NUMBER * 3 lines; index 1 is the input line only.
    return index >= 2 && index < chat_height_count ? (index - 1) * 3 : 0;
}

int next_chat_height(int index, bool always_visible) {
    int next = (index + 1) % chat_height_count;
    if (next == 0 && always_visible) next = 1;
    return next;
}

// --- ShortCuts.js ---

const std::array<std::string, 10>& default_macros() {
    // _MACRO_INIT: Num_0 '/...', Num_1 '/hide', Num_2 '/?', Num_3 '/ho',
    // Num_4 '/lv', Num_5 '/swt', Num_6 '/ic', Num_7 '/an', Num_8 '/ag', Num_9 '/$'.
    static const std::array<std::string, 10> list{"/...", "/hide", "/?", "/ho", "/lv",
                                                  "/swt", "/ic",   "/an", "/ag", "/$"};
    return list;
}

std::optional<std::string> macro_line(const std::string& macro) {
    // executeCmd: "Nothing to submit" for an empty line or '/hide'.
    if (macro.empty() || macro == "/hide") return std::nullopt;
    return macro;
}

namespace {
constexpr int macro_w = 300, macro_row_h = 24, label_w = 70;
// ShortCuts.html order: Macro 1..9, then Macro 0.
constexpr std::array<int, 10> macro_rows{1, 2, 3, 4, 5, 6, 7, 8, 9, 0};
} // namespace

void MacroWindow::refresh(const TextRenderer& text) {
    if (!dirty_ && panel.width()) return;
    dirty_ = false;
    const int h = title_h + 8 + int(macro_rows.size()) * macro_row_h + 36;
    panel.begin(text, macro_w, h, "巨集", "Alt+M");
    int y = title_h + 8;
    for (const int n : macro_rows) {
        panel.label(text, pad, y + 3, "Macro " + std::to_string(n), white, 12);
        panel.field(text, pad + label_w, y, macro_w - 2 * pad - label_w, macros[std::size_t(n)], focus_ == n, field, n);
        y += macro_row_h;
    }
    // The footer's emoticon button (ShortCuts.html .footer button.emoticons).
    panel.button(text, pad, h - 30, 90, 22, "表情", emoticons);
    panel.label(text, pad + 100, h - 27, "Alt+數字 執行，/hide 停用", dim, 11);
}

int MacroWindow::on_hot(const ui::Hot& hot) {
    dirty_ = true;
    if (hot.action == field) {
        // A click on a box focuses it and selects its text (input.select()):
        // typing replaces it. Here the text is kept and typing appends
        // (this client's boxes have no selection; inference).
        if (focus_ != hot.arg) stop_typing();
        focus_ = hot.arg;
        before_ = macros[std::size_t(focus_)];
        return field;
    }
    if (hot.action == emoticons) return emoticons;
    return 0;
}

void MacroWindow::type(const std::string& utf8) {
    if (focus_ < 0) return;
    auto& line = macros[std::size_t(focus_)];
    if (line.size() + utf8.size() > 100) return; // ChatBox.js MAX_LENGTH
    line += utf8;
    dirty_ = true;
}

void MacroWindow::backspace() {
    if (focus_ < 0) return;
    auto& line = macros[std::size_t(focus_)];
    if (line.empty()) return;
    std::size_t at = line.size() - 1;
    while (at > 0 && (static_cast<unsigned char>(line[at]) & 0xc0) == 0x80) --at;
    line.erase(at);
    dirty_ = true;
}

bool MacroWindow::stop_typing() {
    if (focus_ < 0) return false;
    const bool changed = macros[std::size_t(focus_)] != before_;
    focus_ = -1;
    dirty_ = true;
    if (changed) changed_ = true;
    return changed;
}

void MacroWindow::set_focused_text(const std::string& value) {
    if (focus_ < 0) return;
    macros[std::size_t(focus_)] = value;
    dirty_ = true;
}

void MacroWindow::load(const Preferences& prefs) {
    for (std::size_t n = 0; n < macros.size(); ++n) {
        if (const auto value = prefs.get("_MACRO_CMD.Num_" + std::to_string(n))) macros[n] = *value;
    }
    dirty_ = true;
}

void MacroWindow::store(Preferences& prefs) const {
    for (std::size_t n = 0; n < macros.size(); ++n) prefs.set("_MACRO_CMD.Num_" + std::to_string(n), macros[n]);
}

// --- ScreenShot.js ---

std::string screenshot_stamp(std::time_t seconds, int millis, int utc_offset_minutes) {
    std::tm local{};
#ifdef _WIN32
    localtime_s(&local, &seconds);
#else
    localtime_r(&seconds, &local);
#endif
    char buffer[64];
    std::snprintf(buffer, sizeof buffer, "%04d-%02d-%02d %02d:%02d:%02d.%03d", local.tm_year + 1900, local.tm_mon + 1,
                  local.tm_mday, local.tm_hour, local.tm_min, local.tm_sec, millis);
    // timezone = getTimezoneOffset() / 60 (minutes behind UTC, so -8 in
    // Taiwan): "(GMT " + (timezone > 0 ? '-' : '+') + |timezone| + ")".
    const double timezone = -utc_offset_minutes / 60.0;
    char zone[32];
    const double magnitude = timezone < 0 ? -timezone : timezone;
    if (magnitude == double(int(magnitude))) std::snprintf(zone, sizeof zone, "%d", int(magnitude));
    else std::snprintf(zone, sizeof zone, "%g", magnitude);
    return std::string(buffer) + " (GMT " + (timezone > 0 ? "-" : "+") + zone + ")";
}

std::string screenshot_file_name(const std::string& stamp) {
    std::string name = stamp;
    std::ranges::replace(name, ':', '-');
    std::ranges::replace(name, '/', '-');
    return "ScreenShot (" + name + ").png";
}

std::filesystem::path screenshot_folder(const std::string& dir) {
    const auto from_utf8 = [](const char* text) {
        return std::filesystem::path(reinterpret_cast<const char8_t*>(text));
    };
    if (!dir.empty()) return from_utf8(dir.c_str());
    if (const char* pictures = SDL_GetUserFolder(SDL_FOLDER_PICTURES)) return from_utf8(pictures) / "ro_client";
    if (char* pref = SDL_GetPrefPath("ro-research", "ro_client")) {
        auto out = from_utf8(pref) / "ScreenShot";
        SDL_free(pref);
        return out;
    }
    return "ScreenShot";
}

std::string screenshot_stamp_now() {
    using namespace std::chrono;
    const auto now = system_clock::now();
    const auto seconds = system_clock::to_time_t(now);
    const int millis = int(duration_cast<milliseconds>(now.time_since_epoch()).count() % 1000);
    std::tm local{}, utc{};
#ifdef _WIN32
    localtime_s(&local, &seconds);
    gmtime_s(&utc, &seconds);
#else
    localtime_r(&seconds, &local);
    gmtime_r(&seconds, &utc);
#endif
    utc.tm_isdst = local.tm_isdst;
    const auto offset = int(std::difftime(std::mktime(&local), std::mktime(&utc)) / 60);
    return screenshot_stamp(seconds, millis, offset);
}

namespace {

// Straight-alpha "over" onto an opaque pixel.
void blend(std::uint8_t* dst, const ro::Rgba& src) {
    const int a = src[3];
    if (!a) return;
    for (int c = 0; c < 3; ++c) dst[c] = std::uint8_t((src[c] * a + dst[c] * (255 - a)) / 255);
    dst[3] = 255;
}

void put(std::vector<std::uint8_t>& rgba, int width, int height, const ro::TextureImage& image, int left, int top,
         std::optional<ro::Rgba> tint = std::nullopt) {
    for (unsigned y = 0; y < image.height; ++y) {
        const int sy = top + int(y);
        if (sy < 0 || sy >= height) continue;
        for (unsigned x = 0; x < image.width; ++x) {
            const int sx = left + int(x);
            if (sx < 0 || sx >= width) continue;
            auto pixel = image.pixels[std::size_t(y) * image.width + x];
            if (tint) pixel = {(*tint)[0], (*tint)[1], (*tint)[2], pixel[3]};
            blend(&rgba[(std::size_t(sy) * std::size_t(width) + std::size_t(sx)) * 4], pixel);
        }
    }
}

} // namespace

bool write_screenshot(const std::filesystem::path& file, std::vector<std::uint8_t> rgba, int width, int height,
                      const ro::RasterImage& stamp, const ro::TextureImage& logo) {
    if (width <= 0 || height <= 0 || rgba.size() < std::size_t(width) * std::size_t(height) * 4) return false;
    for (std::size_t i = 3; i < rgba.size(); i += 4) rgba[i] = 255; // the frame buffer's alpha is not the picture's
    // context.fillText(date, 20, height - 5) + strokeText in black: the
    // outline drawn as the text moved by one pixel each way, then the text.
    const auto& text = stamp.image;
    const int left = 20, top = height - 5 - int(text.height);
    for (const auto& [dx, dy] : {std::pair{-1, 0}, std::pair{1, 0}, std::pair{0, -1}, std::pair{0, 1}}) {
        put(rgba, width, height, text, left + dx, top + dy, ro::Rgba{0, 0, 0, 255});
    }
    put(rgba, width, height, text, left, top);
    // data/texture/scr_logo.bmp at (width - logo.width - 20, height - logo.height - 5).
    if (logo.width && logo.height) {
        put(rgba, width, height, logo, width - int(logo.width) - 20, height - int(logo.height) - 5);
    }
    std::string png;
    const auto sink = [](void* context, void* data, int size) {
        static_cast<std::string*>(context)->append(static_cast<const char*>(data), std::size_t(size));
    };
    if (!stbi_write_png_to_func(sink, &png, width, height, 4, rgba.data(), width * 4)) return false;
    std::error_code error;
    std::filesystem::create_directories(file.parent_path(), error);
    std::ofstream out(file, std::ios::binary);
    out.write(png.data(), std::streamsize(png.size()));
    return bool(out);
}

} // namespace hotkeys
