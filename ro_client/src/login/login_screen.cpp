#include "login/login_screen.hpp"

#include "ui/ui_scale.hpp"

#include "app/plugin_session.hpp" // agent
#include "app/window_view.hpp"
#include "audio/audio.hpp"
#include "audio/bgm.hpp"
#include "login/char_manage_ui.hpp"
#include "ui/game_cursor.hpp" // cursor
#include "net/login_channel.hpp" // review client#19
#include "render/gl.hpp"
#include "login/login_messages.hpp"
#include "login/login_steps.hpp"        // agent
#include "login/plugin_consent_box.hpp" // agent
#include "login/login_ui.hpp"
#include "ui/hotkeys.hpp" // the clipboard keys
#include "login/pincode_pad.hpp"
#include "plugins/plugin_consent.hpp" // agent
#include "plugins/plugin_keys.hpp"    // agent
#include "windows/status_window.hpp" // job_name
#include "render/text.hpp"
#include "ui/ui.hpp"
#include "ui/window_chrome.hpp" // window-chrome: neon outline

#include "ro/appearance.hpp"
#include "ro/char_select.hpp"
#include "ro/grf.hpp"
#include "ro/pincode.hpp"
#include "ro/texture.hpp"

#include <SDL3/SDL.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <cstring>
#include <ctime>
#include <deque>
#include <future>
#include <iostream>
#include <map>
#include <memory>
#include <mutex>
#include <sstream>
#include <stdexcept>
#include <vector>

// JPEG only (the login background), functions kept static so the other
// stb_image user (map_water.cpp) cannot clash.
#define STB_IMAGE_STATIC
#define STB_IMAGE_IMPLEMENTATION
#define STBI_ONLY_JPEG
#define STBI_NO_STDIO
#include <stb_image.h>

using namespace gl;

namespace {

// Draws RGBA images at pixel positions; this screen runs before any map (and
// its MapRenderer::draw_overlay) exists.
class ScreenOverlay {
public:
    ScreenOverlay() {
        try {
            make();
        } catch (...) {
            release(); // no destructor for what was not made to the end
            throw;
        }
    }
    ~ScreenOverlay() { release(); }
    ScreenOverlay(const ScreenOverlay&) = delete;
    ScreenOverlay& operator=(const ScreenOverlay&) = delete;

private:
    void make() {
        const char* vs = R"(#version 330 core
layout(location = 0) in vec2 a_pos;
layout(location = 1) in vec2 a_uv;
uniform vec4 u_screen;
out vec2 v_uv;
void main() {
    v_uv = a_uv;
    gl_Position = vec4(a_pos.x / u_screen.x * 2.0 - 1.0, 1.0 - a_pos.y / u_screen.y * 2.0, 0.0, 1.0);
})";
        const char* fs = R"(#version 330 core
in vec2 v_uv;
uniform sampler2D u_image;
out vec4 color;
void main() { color = texture(u_image, v_uv); })";
        program_ = glCreateProgram();
        attach(program_, GL_VERTEX_SHADER, vs);
        attach(program_, GL_FRAGMENT_SHADER, fs);
        glLinkProgram(program_);
        GLint ok = 0;
        glGetProgramiv(program_, GL_LINK_STATUS, &ok);
        if (!ok) throw std::runtime_error("login screen shader link failed");
        u_screen_ = glGetUniformLocation(program_, "u_screen");
        glGenVertexArrays(1, &vao_);
        glGenBuffers(1, &vbo_);
        glBindVertexArray(vao_);
        glBindBuffer(GL_ARRAY_BUFFER, vbo_);
        glEnableVertexAttribArray(0);
        glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 4 * sizeof(float), nullptr);
        glEnableVertexAttribArray(1);
        glVertexAttribPointer(1, 2, GL_FLOAT, GL_FALSE, 4 * sizeof(float), reinterpret_cast<void*>(2 * sizeof(float)));
        glGenTextures(1, &texture_);
        glGenTextures(1, &background_);
        // window-chrome: the neon outline (window_chrome.hpp), triangles
        // with a colour per vertex.
        const char* neon_vs = R"(#version 330 core
layout(location = 0) in vec2 a_pos;
layout(location = 1) in vec4 a_color;
uniform vec4 u_screen;
out vec4 v_color;
void main() {
    v_color = a_color;
    gl_Position = vec4(a_pos.x / u_screen.x * 2.0 - 1.0, 1.0 - a_pos.y / u_screen.y * 2.0, 0.0, 1.0);
})";
        const char* neon_fs = R"(#version 330 core
in vec4 v_color;
out vec4 color;
void main() { color = v_color; })";
        neon_program_ = glCreateProgram();
        attach(neon_program_, GL_VERTEX_SHADER, neon_vs);
        attach(neon_program_, GL_FRAGMENT_SHADER, neon_fs);
        glLinkProgram(neon_program_);
        glGetProgramiv(neon_program_, GL_LINK_STATUS, &ok);
        if (!ok) throw std::runtime_error("login screen neon shader link failed");
        u_neon_screen_ = glGetUniformLocation(neon_program_, "u_screen");
        glGenVertexArrays(1, &neon_vao_);
        glGenBuffers(1, &neon_vbo_);
        glBindVertexArray(neon_vao_);
        glBindBuffer(GL_ARRAY_BUFFER, neon_vbo_);
        glEnableVertexAttribArray(0);
        glVertexAttribPointer(0, 2, GL_FLOAT, GL_FALSE, 6 * sizeof(float), nullptr);
        glEnableVertexAttribArray(1);
        glVertexAttribPointer(1, 4, GL_FLOAT, GL_FALSE, 6 * sizeof(float), reinterpret_cast<void*>(2 * sizeof(float)));
    }
    void release() {
        glDeleteBuffers(1, &neon_vbo_);
        glDeleteVertexArrays(1, &neon_vao_);
        glDeleteProgram(neon_program_);
        glDeleteTextures(1, &background_);
        glDeleteTextures(1, &texture_);
        glDeleteBuffers(1, &vbo_);
        glDeleteVertexArrays(1, &vao_);
        glDeleteProgram(program_);
    }

public:
    // The image at (x, y), scaled to w x h when given.
    // dpi-scale: positions and sizes are logical pixels (ui_scale.hpp); an
    // image with a sharper copy at the current scale draws that copy, one
    // texel to a real pixel, and others are enlarged smoothly.
    void draw(const ro::TextureImage& image, int x, int y, int screen_w, int screen_h, int w = -1, int h = -1) {
        if (!image.width || !image.height) return;
        const float scale = ui_scale::current();
        const auto& d = image.detail;
        const bool sharp = w < 0 && h < 0 && d.scale > 0 && std::abs(d.scale - scale) < 0.001f && !d.pixels.empty();
        if (sharp) {
            upload(texture_, ro::TextureImage{d.width, d.height, d.pixels, {}}, GL_NEAREST);
            const float left = std::round(float(x) * scale) / scale, top = std::round(float(y) * scale) / scale;
            quad(texture_, left, top, float(d.width) / scale, float(d.height) / scale, 0, 0, 1, 1, screen_w, screen_h);
            return;
        }
        upload(texture_, image, std::abs(scale - 1) < 0.001f ? GL_NEAREST : GL_LINEAR);
        quad(texture_, float(x), float(y), float(w < 0 ? int(image.width) : w), float(h < 0 ? int(image.height) : h),
             0, 0, 1, 1, screen_w, screen_h);
    }

    // window-chrome: the neon outline round a window at (x, y), w x h
    // (logical pixels), with added light, as in the game (client_chrome.cpp).
    void neon(float x, float y, float w, float h, int screen_w, int screen_h, double seconds) {
        if (!window_chrome::glow_on()) return; // glow-styles: the settings window's switch
        neon_part(x, y, w, h, screen_w, screen_h, seconds, window_chrome::Part::glow);
        neon_part(x, y, w, h, screen_w, screen_h, seconds, window_chrome::Part::line);
    }
    void neon_part(float x, float y, float w, float h, int screen_w, int screen_h, double seconds,
                   window_chrome::Part part) {
        const auto outline = window_chrome::neon_outline(x, y, w, h, seconds, part, window_chrome::glow_style());
        if (outline.empty() || screen_w <= 0 || screen_h <= 0) return;
        std::vector<float> data;
        data.reserve(outline.size() * 6);
        for (const auto& v : outline) data.insert(data.end(), {v.x, v.y, v.rgba[0], v.rgba[1], v.rgba[2], v.rgba[3]});
        glBindVertexArray(neon_vao_);
        glBindBuffer(GL_ARRAY_BUFFER, neon_vbo_);
        glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(data.size() * sizeof(float)), data.data(), GL_DYNAMIC_DRAW);
        glUseProgram(neon_program_);
        glUniform4f(u_neon_screen_, float(screen_w), float(screen_h), 0, 0);
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, part == window_chrome::Part::glow ? GL_ONE : GL_ONE_MINUS_SRC_ALPHA);
        glDisable(GL_DEPTH_TEST);
        glDrawArrays(GL_TRIANGLES, 0, GLsizei(outline.size()));
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    }

    // The background image, uploaded once.
    void set_background(const ro::TextureImage& image) {
        background_w_ = image.width;
        background_h_ = image.height;
        if (image.width && image.height) upload(background_, image, GL_LINEAR);
    }
    [[nodiscard]] bool has_background() const { return background_w_ && background_h_; }
    // Covers the window, keeping the aspect ratio (cropping the overflow).
    void draw_background(int screen_w, int screen_h) {
        // review client#36: minimised (0 x 0) the scale is 0 and the UVs NaN.
        if (!has_background() || screen_w <= 0 || screen_h <= 0) return;
        const float sx = float(screen_w) / float(background_w_), sy = float(screen_h) / float(background_h_);
        const float scale = std::max(sx, sy);
        const float vw = float(screen_w) / (float(background_w_) * scale), vh = float(screen_h) / (float(background_h_) * scale);
        const float u0 = (1 - vw) / 2, v0 = (1 - vh) / 2;
        quad(background_, 0, 0, float(screen_w), float(screen_h), u0, v0, u0 + vw, v0 + vh, screen_w, screen_h);
    }

private:
    static void upload(GLuint texture, const ro::TextureImage& image, GLint filter) {
        glBindTexture(GL_TEXTURE_2D, texture);
        glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, GLsizei(image.width), GLsizei(image.height), 0, GL_RGBA,
                     GL_UNSIGNED_BYTE, image.pixels.data());
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, filter);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, filter);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
    }
    void quad(GLuint texture, float l, float t, float w, float h, float u0, float v0, float u1, float v1, int screen_w,
              int screen_h) {
        const float r = l + w, b = t + h;
        const std::array<float, 24> v{l, t, u0, v0, r, t, u1, v0, l, b, u0, v1, r, t, u1, v0, r, b, u1, v1, l, b, u0, v1};
        glBindVertexArray(vao_);
        glBindBuffer(GL_ARRAY_BUFFER, vbo_);
        glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(sizeof(v)), v.data(), GL_DYNAMIC_DRAW);
        glUseProgram(program_);
        glUniform4f(u_screen_, float(screen_w), float(screen_h), 0, 0);
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
        glDisable(GL_DEPTH_TEST);
        gl::glActiveTexture(GL_TEXTURE0);
        glBindTexture(GL_TEXTURE_2D, texture);
        glDrawArrays(GL_TRIANGLES, 0, 6);
    }
    // The program owns the shader from here on: it goes with it, also after a throw.
    static void attach(GLuint program, GLenum type, const char* source) {
        const auto shader = glCreateShader(type);
        glAttachShader(program, shader);
        glDeleteShader(shader);
        glShaderSource(shader, 1, &source, nullptr);
        glCompileShader(shader);
        GLint ok = 0;
        glGetShaderiv(shader, GL_COMPILE_STATUS, &ok);
        if (!ok) {
            char log[512]{};
            glGetShaderInfoLog(shader, sizeof(log), nullptr, log);
            throw std::runtime_error(std::string("login screen shader: ") + log);
        }
    }
    GLuint program_ = 0, vao_ = 0, vbo_ = 0, texture_ = 0, background_ = 0;
    unsigned background_w_ = 0, background_h_ = 0;
    GLint u_screen_ = -1;
    GLuint neon_program_ = 0, neon_vao_ = 0, neon_vbo_ = 0; // window-chrome
    GLint u_neon_screen_ = -1;
};

// What the worker thread and the screen share (login_channel.hpp).
using login_channel::Channel;
using login_channel::PinRequest;

PincodePad::Mode pad_mode(std::uint16_t state) {
    using ro::protocol::PincodeStep;
    switch (PincodeStep(state)) {
    case PincodeStep::not_set:
    case PincodeStep::create:
    case PincodeStep::illegal: return PincodePad::Mode::create;
    default: return PincodePad::Mode::enter;
    }
}

// The line above the fields (states: ro/pincode.hpp).
std::string pad_prompt(std::uint16_t state, const std::string& what) {
    using ro::protocol::PincodeStep;
    const bool expired = what.find("expired") != std::string::npos;
    switch (PincodeStep(state)) {
    case PincodeStep::ask: return expired ? "PIN 已過期：先輸入目前的 PIN" : "請輸入 PIN 碼（4 位數字）";
    case PincodeStep::wrong: return "PIN 碼錯誤，請重新輸入";
    case PincodeStep::not_set:
    case PincodeStep::create: return expired ? "PIN 已過期：設定新的 PIN" : "請設定 PIN 碼（4 位數字）";
    case PincodeStep::illegal: return "這組 PIN 不能使用（重複或連續數字），請換一組";
    default: return what;
    }
}

std::filesystem::path font_of(const LoginScreenOptions& options) {
    const auto font = options.font ? options.font : TextRenderer::find_system_font();
    if (!font) throw std::runtime_error("no system font found; pass --font");
    return *font;
}

// The status box at the top centre: a title and the latest log lines.
ro::RasterImage status_box(const TextRenderer& text, const std::string& title, const std::deque<std::string>& lines) {
    constexpr int w = 520;
    const int h = ui::title_h + 12 + 18 * int(std::max<std::size_t>(lines.size(), 1));
    auto box = ui::window(text, w, h, title, "");
    int y = ui::title_h + 6;
    for (const auto& line : lines) {
        y += 18;
        ui::text_left(box.image, text.render(line, 13, ui::dim), ui::pad, y);
    }
    return box;
}

struct Frame {
    // dpi-scale: width / height are logical pixels (the layout's units);
    // pixel_w / pixel_h the real framebuffer (viewport, screenshots).
    int width = 0, height = 0;
    int pixel_w = 0, pixel_h = 0;
};

Frame begin_frame(SDL_Window* window) {
    Frame f;
    ui_scale::update(window);
    SDL_GetWindowSizeInPixels(window, &f.pixel_w, &f.pixel_h);
    f.width = ui_scale::logical(f.pixel_w, ui_scale::current());
    f.height = ui_scale::logical(f.pixel_h, ui_scale::current());
    glViewport(0, 0, f.pixel_w, f.pixel_h);
    glClearColor(0.07f, 0.08f, 0.11f, 1);
    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
    return f;
}

// Where the pad sits: centred, under the status box.
ui::Rect pad_place(const Frame& f) {
    return {(f.width - PincodePad::width) / 2, std::max(140, (f.height - PincodePad::height) / 2 + 40),
            PincodePad::width, PincodePad::height};
}

void draw_screen(ScreenOverlay& overlay, const TextRenderer& text, const Frame& f, const std::string& title,
                 const std::deque<std::string>& lines, const PincodePad& pad, std::optional<ui::Rect> hover) {
    const auto box = status_box(text, title, lines);
    const double seconds = double(SDL_GetTicks()) / 1000.0; // window-chrome
    overlay.neon(float(f.width - int(box.image.width)) / 2, 40, float(box.image.width), float(box.image.height), f.width,
                 f.height, seconds);
    overlay.draw(box.image, (f.width - int(box.image.width)) / 2, 40, f.width, f.height);
    if (pad.visible()) {
        const auto place = pad_place(f);
        const auto image = pad.image(text, hover);
        overlay.neon(float(place.x), float(place.y), float(image.image.width), float(image.image.height), f.width,
                     f.height, seconds);
        overlay.draw(image.image, place.x, place.y, f.width, f.height);
    }
}

// ---------------------------------------------------------------------------
// The login flow.

using login_ui::Field;
using login_ui::Panel;
using ro::net::CharSession;
using Clock = std::chrono::steady_clock;

// The login background (roBrowserLegacy src/UI/Background.js
// getLoginBackgroundName: t_login.jpg from PACKETVER 20221207, the
// t_배경*.bmp grid from 20181114, bgi_temp.bmp before).
ro::TextureImage login_background(const ro::Vfs* files) {
    if (!files) return {};
    const auto read = [&](const char* path) -> std::optional<std::vector<std::byte>> {
        try {
            return files->read(path);
        } catch (const std::exception&) {
            return std::nullopt;
        }
    };
    if (const auto jpg = read("data/texture/유저인터페이스/t_login.jpg")) {
        int w = 0, h = 0, channels = 0;
        if (auto* pixels = stbi_load_from_memory(reinterpret_cast<const stbi_uc*>(jpg->data()), int(jpg->size()), &w,
                                                 &h, &channels, 4)) {
            ro::TextureImage image;
            image.width = unsigned(w);
            image.height = unsigned(h);
            image.pixels.resize(std::size_t(w) * std::size_t(h));
            std::memcpy(image.pixels.data(), pixels, image.pixels.size() * 4);
            stbi_image_free(pixels);
            return image;
        }
    }
    if (const auto bmp = read("data/texture/유저인터페이스/bgi_temp.bmp")) {
        try {
            return ro::read_bmp(*bmp);
        } catch (const std::exception&) {
        }
    }
    return {};
}

// Replaces each %d / %02d in order (msgstringtable 2097 and 3349).
std::string format_numbers(std::string text, std::initializer_list<long long> values) {
    for (const auto value : values) {
        const auto d = text.find("%d"), d2 = text.find("%02d");
        if (d2 != std::string::npos && (d == std::string::npos || d2 < d)) {
            char buffer[24];
            std::snprintf(buffer, sizeof buffer, "%02lld", value);
            text.replace(d2, 4, buffer);
        } else if (d != std::string::npos) {
            text.replace(d, 2, std::to_string(value));
        }
    }
    return text;
}

std::string map_stem(const std::string& map) {
    const auto dot = map.find('.');
    return dot == std::string::npos ? map : map.substr(0, dot);
}

std::string with_commas(std::int64_t value) {
    auto digits = std::to_string(value < 0 ? -value : value);
    for (int at = int(digits.size()) - 3; at > 0; at -= 3) digits.insert(std::size_t(at), ",");
    return value < 0 ? "-" + digits : digits;
}

enum class Stage { login, logging_in, servers, entering, chars, create, selecting };

const char* stage_name(Stage stage) {
    switch (stage) {
    case Stage::login: return "login";
    case Stage::logging_in: return "logging-in";
    case Stage::servers: return "servers";
    case Stage::entering: return "entering";
    case Stage::chars: return "chars";
    case Stage::create: return "create";
    case Stage::selecting: return "selecting";
    }
    return "?";
}

// A message (roBrowserLegacy UIManager.showMessageBox / showPromptBox), with
// an optional input for the birth date asked before a deletion.
struct Modal {
    std::string text;
    bool confirm = false;
    bool input = false;
    std::string input_label;
    Field field;
    std::function<void()> on_ok, on_cancel;
};

// Character creation choices: char_manage::hair_range (CharCreatev4's grid
// for the human and Doram races).
using char_manage::Race;
constexpr int slots_per_page = 15, grid_columns = 5; // CharSelectV4 defaultMaxSlots 15

class LoginFlow : private client::game_api::LoginDriver {
public:
    LoginFlow(SDL_Window* window, ro::net::Account& account, const ro::protocol::PacketLengths& lengths,
              ro::net::Log trace, const LoginScreenOptions& options)
        : window_(window), account_(account), lengths_(lengths), trace_(std::move(trace)), options_(options),
          text_(font_of(options)), audio_(
                                         [files = options.files](const std::string& path)
                                             -> std::optional<std::vector<std::byte>> {
                                             if (!files) return std::nullopt;
                                             try {
                                                 return files->read(path);
                                             } catch (const std::exception&) {
                                                 return std::nullopt;
                                             }
                                         },
                                         options.mute),
          dolls_(nullptr, options.files) {
        if (options.files) messages_.load(*options.files);
        overlay_.set_background(login_background(options.files));
        if (options.make_bgm) bgm_ = options.make_bgm(audio_.device());
        // GameEngine.js / CharEngine.init: BGM.play('01.mp3') on the login and
        // character screens.
        if (bgm_) bgm_->play("01.mp3");
        user_.value = account.user;
        password_.value = account.password;
        password_.secret = true;
        name_.max_bytes = 23;
        if (!options.auto_login) {
            // ui-polish: WinLoginCommon.js onAppend fills the saved ID when saveID is on.
            user_.value = options.save_id && *options.save_id ? options.saved_user : std::string{};
            password_.value.clear();
        }
        focus_ = user_.value.empty() ? &user_ : &password_;
        parse_script(options.script);
        log_ = [channel = channel_](const std::string& line) {
            std::cerr << line << '\n';
            std::lock_guard lock(channel->mutex);
            channel->lines.push_back(line);
            while (channel->lines.size() > 6) channel->lines.pop_front();
        };
        if (options.resume) logged_in(*options.resume); // ui-equip-misc: back from the game
        else if (options.auto_login) auto_login_pending_ = true;
        if (auto_login_pending_ && !asking()) auto_login();
        if (!options.initial_message.empty()) {
            show(options.initial_message);
            error_ = login_error(LoginError::disconnected);
        }
        SDL_StartTextInput(window_);
    }

    ~LoginFlow() {
        for (auto& shot : control_shots_) shot->fail("closed", "the login screens closed");
        if (options_.plugins) options_.plugins->game().leave(); // agent: this flow is its LoginDriver
        SDL_StopTextInput(window_);
    }

    std::optional<ro::net::Ticket> run();

private:
    // --- agent: a plugin's steps (login_steps.hpp) and the question about its permissions
    using LoginError = client::game_api::LoginError;
    using LoginView = client::game_api::LoginView;
    client::control::Json login_call(const std::string& method, const client::control::Json& params,
                                     std::string& error) override;
    void take_step(const login_steps::Step& step);
    [[nodiscard]] LoginView login_view() const;
    [[nodiscard]] bool asking() const {
        const auto* consent = options_.plugins ? options_.plugins->consent() : nullptr;
        return consent && consent->visible();
    }
    // The player used the screens by hand: a plugin takes no more steps on them.
    void player_acted() {
        if (!options_.plugins) return;
        player_took_over_ = true;
        options_.plugins->player_acted(client::game_api::Input::other);
    }
    void auto_login() {
        auto_login_pending_ = false;
        start_login();
    }
    void answer_pin(std::string pin);
    client::plugins::ConsentBox consent_box_;
    bool auto_login_pending_ = false; // --user waits for the answer about the plugin
    bool player_took_over_ = false;
    std::string error_;               // LoginView::error
    bool plugin_password_ = false, password_refused_ = false; // who sent the last one, and what became of it
    bool plugin_pin_ = false, pin_refused_ = false;
    bool making_ = false; // CH_MAKE_CHAR3 is under way

    // --- actions
    void start_login(bool by_plugin = false);
    void logged_in(ro::protocol::LoginAccepted accepted);
    void enter_server(std::size_t index);
    void entered(std::unique_ptr<CharSession> session);
    void back_to_login();
    void start_game();
    void open_create();
    void make_char();
    void reserve_delete();
    void cancel_delete();
    void ask_delete();
    // char-manage: rename and slot move (char_manage_ui.hpp).
    void ask_rename();
    void start_move();
    void ask_move(int to);
    void apply(const CharSession::Event& event);
    void show(std::string text, std::function<void()> on_ok = {});
    void click(const std::string& id);
    void key(SDL_Keycode key);
    void play_button_sound();
    void restore_focus();

    // --- state helpers
    [[nodiscard]] const ro::net::CharEntry* selected_char() const;
    [[nodiscard]] bool busy() const { return login_task_.valid() || enter_task_.valid() || stage_ == Stage::selecting; }
    void set_stage(Stage stage);

    // --- drawing
    void build(const Frame& f, double now_ms);
    Panel login_panel(const Frame& f);
    Panel server_panel(const Frame& f);
    Panel status_panel(const Frame& f, const std::string& title);
    void char_panels(const Frame& f, double now_ms);
    Panel create_panel(const Frame& f, double now_ms);
    Panel modal_panel(const Frame& f);

    // --- script (--login-script)
    void parse_script(const std::string& script);
    bool run_script(bool& quit);
    // --- control socket (--control; LoginScreenOptions::control)
    void serve_control(const Frame& f);
    [[nodiscard]] client::control::Json control_state() const;
    std::vector<std::unique_ptr<client::control::Pending>> control_shots_;
    WindowView window_view_;
    frame_pace::Beat pass_beat_;
    std::uint64_t frame_seq_ = 0;

    SDL_Window* window_;
    ro::net::Account& account_;
    const ro::protocol::PacketLengths& lengths_;
    ro::net::Log trace_, log_;
    const LoginScreenOptions& options_;
    TextRenderer text_;
    Audio audio_;
    std::unique_ptr<Bgm> bgm_;
    ScreenOverlay overlay_;
    LoginMessages messages_;
    login_ui::Dolls dolls_;
    bool dolls_ready_ = false;
    std::shared_ptr<Channel> channel_ = std::make_shared<Channel>();

    Stage stage_ = Stage::login;
    Field user_, password_, name_;
    Field* focus_ = nullptr;
    std::optional<Modal> modal_;
    std::string modal_input_; // the message box's field when it closed
    std::string status_; // the line under the login form

    std::future<ro::protocol::LoginAccepted> login_task_;
    std::future<std::unique_ptr<CharSession>> enter_task_;
    // Set when the window closes so the workers' connects and waits stop
    // (ro::net::CancelFlag; refactor-review P2).
    std::shared_ptr<std::atomic<bool>> cancel_ = std::make_shared<std::atomic<bool>>(false);
    ro::protocol::LoginAccepted accepted_;
    std::size_t server_index_ = 0;
    std::unique_ptr<CharSession> session_;
    bool auto_select_pending_ = false;
    std::optional<ro::net::Ticket> ticket_;

    int selected_slot_ = 0;
    int page_ = 0;
    int hair_ = 1, color_ = 0;
    std::uint8_t sex_ = 1;
    Race race_ = Race::human;
    std::optional<int> move_from_; // picking the slot to move the character in this slot to
    int create_slot_ = 0;

    PincodePad pad_;
    std::shared_ptr<PinRequest> pin_;

    std::vector<Panel> panels_;
    std::optional<ui::Rect> mouse_;
    game_cursor::Runtime cursor_;          // cursor: CursorManager.js on this screen too
    std::optional<ui::Rect> cursor_moved_; // where mouse_ was last frame
    double last_click_ms_ = -1e9;
    std::string last_click_id_;
    double now_ms_ = 0;

    // Script.
    std::vector<std::string> steps_;
    std::size_t step_ = 0;
    int wait_frames_ = 0;
    int until_frames_ = 0;
    std::string pending_shot_;
};

const ro::net::CharEntry* LoginFlow::selected_char() const {
    if (!session_) return nullptr;
    for (const auto& entry : session_->characters()) {
        if (entry.info.slot == selected_slot_) return &entry;
    }
    return nullptr;
}

void LoginFlow::set_stage(Stage stage) {
    if (stage_ == stage) return;
    stage_ = stage;
    std::cerr << "login screen: " << stage_name(stage) << '\n';
}

void LoginFlow::show(std::string text, std::function<void()> on_ok) {
    std::cerr << "login screen: message: " << text << '\n';
    modal_ = Modal{std::move(text), false, false, {}, {}, std::move(on_ok), {}};
}

void LoginFlow::restore_focus() {
    switch (stage_) {
    case Stage::login: focus_ = user_.value.empty() ? &user_ : &password_; break;
    case Stage::create: focus_ = &name_; break;
    default: focus_ = nullptr; break;
    }
}

void LoginFlow::play_button_sound() {
    // LoginEngine.js onConnectionRequest / CharEngine.js onConnectRequest:
    // Sound.play('버튼소리.wav').
    audio_.play("버튼소리.wav", 1.0f, now_ms_);
}

void LoginFlow::start_login(bool by_plugin) {
    auto_login_pending_ = false;
    if (busy()) return;
    plugin_password_ = by_plugin;
    if (options_.plugins && !by_plugin) options_.plugins->plugin_account = false;
    if (user_.value.empty()) {
        status_ = "請輸入帳號";
        focus_ = &user_;
        return;
    }
    play_button_sound();
    account_.user = user_.value;
    account_.password = password_.value;
    error_.clear();
    status_ = "登入中…";
    set_stage(Stage::logging_in);
    auto account = account_;
    account.cancel = cancel_;
    login_task_ = std::async(std::launch::async, [account = std::move(account), &lengths = lengths_, log = log_,
                                                  trace = trace_] {
        return ro::net::login(account, lengths, log, trace);
    });
}

void LoginFlow::logged_in(ro::protocol::LoginAccepted accepted) {
    accepted_ = std::move(accepted);
    if (options_.extra_server) {
        // --server-list-test: a second, unreachable entry.
        accepted_.servers.push_back({"127.0.0.1", 1, "測試用（無法連線）", 0});
    }
    status_.clear();
    server_index_ = 0;
    // LoginEngine.js onConnectionAccepted: with one server (and
    // skipServerList) go straight to it, otherwise WinList.
    if (accepted_.servers.size() == 1) {
        enter_server(0);
    } else {
        set_stage(Stage::servers);
    }
}

void LoginFlow::enter_server(std::size_t index) {
    if (index >= accepted_.servers.size() || enter_task_.valid()) return;
    server_index_ = index;
    error_.clear();
    play_button_sound();
    {
        std::lock_guard lock(channel_->mutex);
        channel_->lines.clear();
    }
    set_stage(Stage::entering);
    auto account = account_;
    account.cancel = cancel_;
    account.ask_pincode_keypad = [channel = channel_](const std::string& what, std::uint16_t state,
                                                      std::uint32_t seed) {
        return channel->ask(what, state, seed); // review client#19: "" once the window closed
    };
    enter_task_ = std::async(std::launch::async, [accepted = accepted_, server = accepted_.servers[index], account,
                                                  &lengths = lengths_, log = log_, trace = trace_] {
        auto session = std::make_unique<CharSession>(accepted, server, lengths, trace);
        session->enter(account, log);
        return session;
    });
}

void LoginFlow::entered(std::unique_ptr<CharSession> session) {
    session_ = std::move(session);
    error_.clear();
    pin_refused_ = false; // the player's own answer passed
    if (session_->characters().empty()) selected_slot_ = 0;
    else selected_slot_ = session_->characters().front().info.slot;
    page_ = selected_slot_ / slots_per_page;
    set_stage(Stage::chars);
    if (options_.auto_select) {
        auto_select_pending_ = true;
    }
}

void LoginFlow::back_to_login() {
    session_.reset();
    making_ = false;
    pad_.close();
    status_.clear();
    password_.value.clear();
    focus_ = user_.value.empty() ? &user_ : &password_;
    set_stage(Stage::login);
}

void LoginFlow::start_game() {
    const auto* entry = selected_char();
    if (!entry || !session_ || stage_ != Stage::chars) return;
    // CharSelectV4 connect(): a character waiting for deletion cannot enter
    // (rathena chclif_parse_charselect also requires delete_date = 0).
    if (entry->delete_at) return;
    play_button_sound();
    std::cerr << "login screen: selecting \"" << entry->info.name << "\" (slot " << int(entry->info.slot) << ")\n";
    error_.clear();
    session_->select(entry->info);
    set_stage(Stage::selecting);
}

void LoginFlow::open_create() {
    if (!session_ || selected_char() || stage_ != Stage::chars) return;
    create_slot_ = selected_slot_;
    name_.value.clear();
    // CharCreateCommon.js cleanup (V4): human, style 1, colour 0.
    race_ = Race::human;
    hair_ = char_manage::hair_range(race_).style_min;
    color_ = char_manage::hair_range(race_).color_min;
    // CharCreate.setAccountSex(Session.Sex): the account's sex to start with.
    sex_ = accepted_.sex == 0 ? 0 : 1;
    focus_ = &name_;
    set_stage(Stage::create);
}

void LoginFlow::make_char() {
    if (!session_ || stage_ != Stage::create) return;
    if (name_.value.empty()) {
        show(messages_.get(11));
        return;
    }
    const auto job = char_manage::job_of(race_);
    std::cerr << "login screen: make \"" << name_.value << "\" slot " << create_slot_ << " hair " << hair_ << " colour "
              << color_ << " sex " << int(sex_) << " job " << job << '\n';
    // CharEngine.js onCharCreationRequest: CH_MAKE_CHAR3 (PACKETVER >= 20151001)
    // with _model.entity.job: 0 human, 4218 Doram (CharCreateCommon.js updateCharacterGrid).
    error_.clear();
    making_ = true;
    session_->make_char(name_.value, std::uint8_t(create_slot_), std::uint16_t(hair_), std::uint16_t(color_), job, sex_);
}

void LoginFlow::reserve_delete() {
    const auto* entry = selected_char();
    if (!entry || entry->delete_at || !session_) return;
    std::cerr << "login screen: reserve deletion of \"" << entry->info.name << "\"\n";
    session_->reserve_delete(entry->info.char_id);
}

void LoginFlow::cancel_delete() {
    const auto* entry = selected_char();
    if (!entry || !entry->delete_at || !session_) return;
    std::cerr << "login screen: cancel deletion of \"" << entry->info.name << "\"\n";
    session_->cancel_delete(entry->info.char_id);
}

void LoginFlow::ask_delete() {
    const auto* entry = selected_char();
    if (!entry || !entry->delete_at || !session_) return;
    const auto char_id = entry->info.char_id;
    const auto name = entry->info.name;
    // CharEngine.js onDeleteRequest: showPromptBox(DB.getMessage(19)), then
    // InputBox 'birthdate'; CH_DELETE_CHAR3 sends the last six digits.
    Modal modal;
    modal.text = messages_.get(19) + "（" + name + "）";
    modal.confirm = true;
    modal.input = true;
    modal.input_label = "出生年月日（YYMMDD 或 YYYYMMDD；帳號沒有設定可留空）";
    modal.field.digits_only = true;
    modal.field.max_bytes = 8;
    std::cerr << "login screen: message: " << modal.text << '\n';
    modal_ = std::move(modal);
    focus_ = &modal_->field;
    modal_->on_ok = [this, char_id, name] {
        auto birth = modal_input_;
        if (birth.size() == 8) birth = birth.substr(2);
        if (!birth.empty() && birth.size() != 6) {
            show(messages_.get(1822));
            return;
        }
        if (!session_) return; // review client#39: as the rename callback
        std::cerr << "login screen: delete \"" << name << "\" (birth date \"" << birth << "\")\n";
        session_->delete_now(char_id, birth);
    };
}

void LoginFlow::ask_rename() {
    const auto* entry = selected_char();
    if (!entry || !session_ || entry->addons.renames <= 0) return;
    const auto char_id = entry->info.char_id;
    Modal modal;
    modal.text = messages_.get(char_manage::msg_rename_button) + "（" + entry->info.name + "）";
    modal.confirm = true;
    modal.input = true;
    modal.input_label = "新的角色名稱（最多 23 個位元組）";
    modal.field.max_bytes = 23;
    std::cerr << "login screen: message: " << modal.text << '\n';
    modal_ = std::move(modal);
    focus_ = &modal_->field;
    modal_->on_ok = [this, char_id] {
        const auto name = modal_input_;
        if (name.empty()) return;
        // MSI_CONFIRM_TO_CHANGE_NAME "請問你要把角色名更改為 '%s'嗎?"
        auto text = messages_.get(char_manage::msg_rename_confirm, "要把角色名稱改成「%s」嗎？");
        if (const auto at = text.find("%s"); at != std::string::npos) text.replace(at, 2, name);
        Modal confirm;
        confirm.text = text;
        confirm.confirm = true;
        confirm.on_ok = [this, char_id, name] {
            if (!session_) return;
            std::cerr << "login screen: rename char " << char_id << " to \"" << name << "\"\n";
            session_->rename(char_id, name);
        };
        std::cerr << "login screen: message: " << confirm.text << '\n';
        modal_ = std::move(confirm);
    };
}

void LoginFlow::start_move() {
    const auto* entry = selected_char();
    if (!entry || !session_ || entry->addons.slot_moves <= 0) return;
    move_from_ = int(entry->info.slot);
    std::cerr << "login screen: moving \"" << entry->info.name << "\" from slot " << *move_from_ << '\n';
}

void LoginFlow::ask_move(int to) {
    if (!move_from_ || !session_) return;
    const int from = *move_from_;
    move_from_.reset();
    if (to == from || to >= session_->usable_slots()) return;
    std::uint16_t moves = 0;
    for (const auto& entry : session_->characters()) {
        if (entry.info.slot == from) moves = std::uint16_t(std::max(0, entry.addons.slot_moves));
    }
    Modal modal;
    modal.text = messages_.get(char_manage::msg_move_confirm, "確定要移動嗎？") + "（欄位 " + std::to_string(from + 1) +
                 " → " + std::to_string(to + 1) + "）";
    modal.confirm = true;
    modal.on_ok = [this, from, to, moves] {
        if (!session_) return;
        std::cerr << "login screen: move slot " << from << " -> " << to << '\n';
        session_->move_slot(std::uint16_t(from), std::uint16_t(to), moves);
        selected_slot_ = to;
        page_ = to / slots_per_page;
    };
    std::cerr << "login screen: message: " << modal.text << '\n';
    modal_ = std::move(modal);
}

void LoginFlow::apply(const CharSession::Event& event) {
    using Type = CharSession::Event::Type;
    switch (event.type) {
    case Type::list: break;
    case Type::made:
        making_ = false;
        // CharEngine.js onCreationSuccess: back to the list with the new character.
        std::cerr << "login screen: made \"" << event.info.name << "\" (char " << event.char_id << ", slot "
                  << int(event.info.slot) << ")\n";
        selected_slot_ = event.info.slot;
        focus_ = nullptr;
        set_stage(Stage::chars);
        break;
    case Type::make_refused:
        making_ = false;
        error_ = login_error(client::game_api::create_refused(event.code), "code " + std::to_string(event.code));
        show(messages_.get(make_refused_message(std::uint32_t(event.code))));
        break;
    case Type::delete_reserved:
        std::cerr << "login screen: deletion reserved, result " << event.code << ", " << event.seconds << " s\n";
        if (event.code != 1) {
            if (const int id = reserve_failed_message(event.code)) show(messages_.get(id));
        }
        break;
    case Type::deleted:
        std::cerr << "login screen: delete result " << event.code << '\n';
        if (event.code != 1) show(messages_.get(delete_failed_message(event.code)));
        break;
    case Type::delete_cancelled:
        std::cerr << "login screen: cancel result " << event.code << '\n';
        // CharSelectCommon.js removedelete: nothing is shown either way.
        break;
    case Type::zone: ticket_ = session_->ticket(); break;
    case Type::select_refused:
        set_stage(Stage::chars);
        error_ = login_error(LoginError::server_refused, "code " + std::to_string(event.code));
        show(messages_.get(select_refused_message(std::uint32_t(event.code))));
        break;
    case Type::map_unavailable:
        set_stage(Stage::chars);
        error_ = login_error(LoginError::server_refused, "the map server is not available");
        show(messages_.get(1811));
        break;
    case Type::banned:
        error_ = login_error(LoginError::server_refused, "code " + std::to_string(event.code));
        show(messages_.get(ban_message(std::uint32_t(event.code))), [this] { back_to_login(); });
        session_.reset();
        break;
    case Type::renamed:
        // rathena chclif_parse_ackrename: 0 then the list again (Type::list).
        std::cerr << "login screen: rename result " << event.code << '\n';
        show(event.code == 0 ? messages_.get(char_manage::msg_rename_ok, "角色名稱已變更")
                             : messages_.get(char_manage::rename_failed_message(std::uint32_t(event.code))));
        break;
    case Type::slot_moved:
        // rathena chclif_moveCharSlotReply: reason 0 then the list again.
        std::cerr << "login screen: move result " << event.code << ", moves left " << event.seconds << '\n';
        if (event.code != 0) show(messages_.get(char_manage::msg_move_failed, "角色欄位移動失敗"));
        break;
    case Type::closed:
        if (!ticket_) {
            error_ = login_error(LoginError::disconnected);
            show(messages_.get(2), [this] { back_to_login(); });
            session_.reset();
        }
        break;
    }
}

void LoginFlow::click(const std::string& id) {
    if (modal_) {
        if (id == "ok" || id == "cancel") {
            auto callback = std::move(id == "ok" ? modal_->on_ok : modal_->on_cancel);
            modal_input_ = modal_->field.value;
            modal_.reset();
            restore_focus();
            if (callback) callback();
        } else if (id == "field") {
            focus_ = &modal_->field;
        }
        return;
    }
    const auto now = now_ms_;
    const bool double_click = id == last_click_id_ && now - last_click_ms_ < 400;
    last_click_id_ = id;
    last_click_ms_ = now;
    switch (stage_) {
    case Stage::login:
        if (id == "user") focus_ = &user_;
        else if (id == "password") focus_ = &password_;
        else if (id == "login") start_login();
        else if (id == "saveid" && options_.save_id) *options_.save_id = !*options_.save_id; // ui-polish: toggleSaveID
        else if (id == "quit") {
            SDL_Event quit{};
            quit.type = SDL_EVENT_QUIT;
            SDL_PushEvent(&quit);
        }
        break;
    case Stage::servers:
        if (id.starts_with("server")) {
            server_index_ = std::size_t(std::stoul(id.substr(6)));
            if (double_click) enter_server(server_index_);
        } else if (id == "connect") {
            enter_server(server_index_);
        } else if (id == "back") {
            back_to_login();
        }
        break;
    case Stage::chars:
        if (id.starts_with("slot") && move_from_) {
            ask_move(std::stoi(id.substr(4)));
        } else if (id == "move-cancel") {
            move_from_.reset();
        } else if (id.starts_with("slot")) {
            selected_slot_ = std::stoi(id.substr(4));
            if (double_click) {
                if (selected_char()) start_game();
                else open_create();
            }
        } else if (id == "start") {
            start_game();
        } else if (id == "create") {
            open_create();
        } else if (id == "reserve") {
            reserve_delete();
        } else if (id == "cancel-delete") {
            cancel_delete();
        } else if (id == "delete") {
            ask_delete();
        } else if (id == "rename") {
            ask_rename();
        } else if (id == "move") {
            start_move();
        } else if (id == "page-") {
            const int pages = std::max(1, (session_->usable_slots() + slots_per_page - 1) / slots_per_page);
            page_ = (page_ + pages - 1) % pages;
            selected_slot_ = page_ * slots_per_page;
        } else if (id == "page+") {
            const int pages = std::max(1, (session_->usable_slots() + slots_per_page - 1) / slots_per_page);
            page_ = (page_ + 1) % pages;
            selected_slot_ = page_ * slots_per_page;
        } else if (id == "back") {
            // CharSelectCommon.js cancel(): DB.getMessage(17) before leaving.
            Modal modal;
            modal.text = messages_.get(17);
            modal.confirm = true;
            modal.on_ok = [this] { back_to_login(); };
            std::cerr << "login screen: message: " << modal.text << '\n';
            modal_ = std::move(modal);
        }
        break;
    case Stage::create:
        if (id == "name") focus_ = &name_;
        else if (id == "hair-" || id == "hair+" || id == "color-" || id == "color+") {
            const auto r = char_manage::hair_range(race_);
            if (id == "hair-") hair_ = hair_ <= r.style_min ? r.style_max : hair_ - 1;
            else if (id == "hair+") hair_ = hair_ >= r.style_max ? r.style_min : hair_ + 1;
            else if (id == "color-") color_ = color_ <= r.color_min ? r.color_max : color_ - 1;
            else color_ = color_ >= r.color_max ? r.color_min : color_ + 1;
        } else if (id == "human" || id == "doram") {
            // CharCreateCommon.js updateRace: switching race resets the style to 1.
            const auto race = id == "doram" ? Race::doram : Race::human;
            if (race != race_) {
                race_ = race;
                hair_ = char_manage::hair_range(race_).style_min;
                color_ = std::min(color_, char_manage::hair_range(race_).color_max);
            }
        } else if (id == "male") sex_ = 1;
        else if (id == "female") sex_ = 0;
        else if (id == "make") make_char();
        else if (id == "cancel") {
            focus_ = nullptr;
            set_stage(Stage::chars);
        }
        break;
    default: break;
    }
}

void LoginFlow::key(SDL_Keycode key) {
    const bool enter = key == SDLK_RETURN || key == SDLK_KP_ENTER;
    if (key == SDLK_BACKSPACE) {
        if (focus_ && (!modal_ || focus_ == &modal_->field)) focus_->erase();
        return;
    }
    if (modal_) {
        if (enter) click("ok");
        else if (key == SDLK_ESCAPE) click(modal_->confirm ? "cancel" : "ok");
        return;
    }
    switch (stage_) {
    case Stage::login:
        if (key == SDLK_TAB) focus_ = focus_ == &user_ ? &password_ : &user_;
        else if (enter) start_login();
        break;
    case Stage::servers:
        if (key == SDLK_UP && server_index_ > 0) --server_index_;
        else if (key == SDLK_DOWN && server_index_ + 1 < accepted_.servers.size()) ++server_index_;
        else if (enter) enter_server(server_index_);
        else if (key == SDLK_ESCAPE) back_to_login();
        break;
    case Stage::chars: {
        // review client#36: no usable slot must not divide by zero, and
        // fewer slots than a row must not give a negative slot.
        const int total = std::max(1, session_ ? session_->usable_slots() : slots_per_page);
        const auto wrap = [total](int slot) { return (slot % total + total) % total; };
        if (key == SDLK_LEFT) selected_slot_ = wrap(selected_slot_ - 1);
        else if (key == SDLK_RIGHT) selected_slot_ = wrap(selected_slot_ + 1);
        else if (key == SDLK_UP) selected_slot_ = wrap(selected_slot_ - grid_columns);
        else if (key == SDLK_DOWN) selected_slot_ = wrap(selected_slot_ + grid_columns);
        else if (enter) {
            if (move_from_) ask_move(selected_slot_);
            else if (selected_char()) start_game();
            else open_create();
        } else if (key == SDLK_ESCAPE) {
            if (move_from_) move_from_.reset();
            else click("back");
        }
        page_ = selected_slot_ / slots_per_page;
        break;
    }
    case Stage::create:
        if (enter) make_char();
        else if (key == SDLK_ESCAPE) click("cancel");
        break;
    default: break;
    }
}

// --- drawing ---------------------------------------------------------------

Panel LoginFlow::login_panel(const Frame& f) {
    const int w = 380, h = options_.save_id ? 240 : 216, down = options_.save_id ? 24 : 0; // ui-polish: the save box
    Panel p(text_, (f.width - w) / 2, std::max(40, f.height - h - 90), w, h, "登入",
            account_.host + ":" + std::to_string(account_.port));
    auto& out = p.image.image;
    const bool idle = stage_ == Stage::login;
    const bool caret = int(now_ms_ / 500) % 2 == 0;
    ui::text_left(out, text_.render("帳號", 14, ui::dim), 20, 64);
    login_ui::field(out, text_, p.control("user", {84, 42, 276, 30}, idle), user_, idle && focus_ == &user_, caret);
    ui::text_left(out, text_.render("密碼", 14, ui::dim), 20, 106);
    login_ui::field(out, text_, p.control("password", {84, 84, 276, 30}, idle), password_,
                    idle && focus_ == &password_, caret);
    if (options_.save_id) {
        // ui-polish: WinLogin's chk_saveon / chk_saveoff box ("save" ID).
        login_ui::button(out, text_, p.control("saveid", {84, 120, 120, 22}, idle),
                         *options_.save_id ? "[v] 記住帳號" : "[  ] 記住帳號", idle && p.hovered("saveid", mouse_), idle);
    }
    if (!status_.empty()) {
        ui::text_left(out, text_.render(status_, 13, idle ? login_ui::warn_text : ui::gold), 20, 142 + down);
    }
    login_ui::button(out, text_, p.control("login", {84, 160 + down, 130, 34}, idle), "登入",
                     idle && p.hovered("login", mouse_), idle, login_ui::ok_face);
    login_ui::button(out, text_, p.control("quit", {230, 160 + down, 130, 34}, idle), "結束",
                     idle && p.hovered("quit", mouse_), idle);
    return p;
}

Panel LoginFlow::server_panel(const Frame& f) {
    const int rows = int(accepted_.servers.size());
    const int w = 420, h = ui::title_h + 20 + rows * 34 + 56;
    Panel p(text_, (f.width - w) / 2, (f.height - h) / 2, w, h, "選擇伺服器", "");
    auto& out = p.image.image;
    for (int i = 0; i < rows; ++i) {
        const auto& server = accepted_.servers[std::size_t(i)];
        const auto& r = p.control("server" + std::to_string(i), {12, ui::title_h + 12 + i * 34, w - 24, 30});
        const bool on = std::size_t(i) == server_index_;
        ui::fill(out, r.x, r.y, r.w, r.h, on ? ui::tab_on : ui::slot_bg);
        ui::frame(out, r.x, r.y, r.w, r.h, on ? login_ui::selected_edge : ui::slot_edge);
        // LoginEngine.js onConnectionAccepted: name + ' ' + msg 483 ("- %d名 ").
        auto users = messages_.get(483, "- %d 人");
        if (const auto at = users.find("%d"); at != std::string::npos) users.replace(at, 2, std::to_string(server.users));
        ui::text_left(out, text_.render(server.name, 15, ui::white), r.x + 10, r.y + 22);
        ui::text_right(out, text_.render(users, 13, ui::dim), r.x + r.w - 10, r.y + 21);
    }
    const int by = h - 44;
    login_ui::button(out, text_, p.control("connect", {w / 2 - 136, by, 130, 32}), "連線", p.hovered("connect", mouse_),
                     true, login_ui::ok_face);
    login_ui::button(out, text_, p.control("back", {w / 2 + 6, by, 130, 32}), "返回", p.hovered("back", mouse_));
    return p;
}

Panel LoginFlow::status_panel(const Frame& f, const std::string& title) {
    std::deque<std::string> lines;
    {
        std::lock_guard lock(channel_->mutex);
        lines = channel_->lines;
    }
    auto box = status_box(text_, title, lines);
    Panel p;
    p.x = (f.width - int(box.image.width)) / 2;
    p.y = 40;
    p.image = std::move(box);
    return p;
}

void LoginFlow::char_panels(const Frame& f, double now_ms) {
    if (!session_) return;
    if (!dolls_ready_) {
        dolls_ = login_ui::Dolls(options_.appearance ? options_.appearance() : nullptr, options_.files);
        dolls_ready_ = true;
    }
    constexpr int cell_w = 128, cell_h = 168, gap = 8;
    const int grid_w = grid_columns * cell_w + (grid_columns - 1) * gap + 24;
    const int rows = slots_per_page / grid_columns;
    const int grid_h = ui::title_h + 12 + rows * cell_h + (rows - 1) * gap + 12;
    constexpr int info_w = 300;
    const int total_w = grid_w + 12 + info_w;
    const int x0 = std::max(8, (f.width - total_w) / 2), y0 = std::max(8, (f.height - grid_h) / 2);
    const bool idle = stage_ == Stage::chars && !modal_;
    const int usable = session_->usable_slots();
    const int pages = std::max(1, (usable + slots_per_page - 1) / slots_per_page);
    const int count = int(session_->characters().size());
    const auto now = Clock::now();

    // The grid of slots.
    Panel grid(text_, x0, y0, grid_w, grid_h, "選擇角色",
               std::to_string(count) + " / " + std::to_string(usable) +
                   (pages > 1 ? "  第 " + std::to_string(page_ + 1) + "/" + std::to_string(pages) + " 頁" : ""));
    auto& out = grid.image.image;
    if (pages > 1) {
        login_ui::button(out, text_, grid.control("page-", {grid_w - 230, 2, 24, 20}, idle), "<",
                         grid.hovered("page-", mouse_), idle);
        login_ui::button(out, text_, grid.control("page+", {grid_w - 202, 2, 24, 20}, idle), ">",
                         grid.hovered("page+", mouse_), idle);
    }
    for (int i = 0; i < slots_per_page; ++i) {
        const int slot = page_ * slots_per_page + i;
        const int cx = 12 + (i % grid_columns) * (cell_w + gap), cy = ui::title_h + 12 + (i / grid_columns) * (cell_h + gap);
        const bool usable_slot = slot < usable;
        const auto& r = grid.control("slot" + std::to_string(slot), {cx, cy, cell_w, cell_h}, usable_slot && idle);
        const bool on = slot == selected_slot_;
        const ro::net::CharEntry* entry = nullptr;
        for (const auto& e : session_->characters()) {
            if (e.info.slot == slot) entry = &e;
        }
        ui::fill(out, r.x, r.y, r.w, r.h, !usable_slot ? ro::Rgba{30, 32, 40, 255} : on ? ui::tab_on : ui::slot_bg);
        ui::frame(out, r.x, r.y, r.w, r.h, on ? login_ui::selected_edge : ui::slot_edge);
        if (!usable_slot) {
            login_ui::centred(out, text_, "無法使用", 12, ui::slot_edge, r);
            continue;
        }
        if (!entry) {
            login_ui::centred(out, text_, on ? "＋ 建立角色" : "空欄位", 13, on ? ui::gold : ui::dim, r);
            continue;
        }
        // CharSelectCommon.js moveCursorTo: the selected character is ready to
        // fight, the others stand; a reserved deletion sits (dead once the
        // time passed).
        std::size_t action = on ? 4 : 0;
        if (entry->delete_at) action = now >= *entry->delete_at ? 8 : 2;
        if (const auto* doll = dolls_.image(entry->info.look, action, 0, on ? now_ms : 0)) {
            grid.sprites.push_back({doll, grid.x + r.x + r.w / 2, grid.y + r.y + 112, 1});
        }
        ui::text_at(out, text_.render(entry->info.name, 13, ui::white), r.x + r.w / 2, r.y + 136);
        ui::text_at(out,
                    text_.render("Lv " + std::to_string(entry->info.base_level) + " " + job_name(entry->info.job), 11,
                                 ui::dim),
                    r.x + r.w / 2, r.y + 154);
        if (entry->delete_at) ui::text_at(out, text_.render("刪除預約中", 11, login_ui::warn_text), r.x + r.w / 2, r.y + 18);
        if (move_from_ && *move_from_ == slot) {
            ui::frame(out, r.x + 2, r.y + 2, r.w - 4, r.h - 4, login_ui::warn_text);
            ui::text_at(out, text_.render("移動中", 11, login_ui::warn_text), r.x + r.w / 2, r.y + 18);
        }
    }
    panels_.push_back(std::move(grid));
    if (move_from_) {
        // Picking the target slot (Esc or the button cancels).
        constexpr int bw = 420;
        Panel note(text_, (f.width - bw) / 2, std::max(8, y0 - ui::title_h - 52), bw, ui::title_h + 44,
                   messages_.get(char_manage::msg_move_button, "移動"), "Esc 取消");
        ui::text_left(note.image.image,
                      text_.render("請選擇要移到的欄位（欄位 " + std::to_string(*move_from_ + 1) + " →）", 13, ui::white),
                      12, ui::title_h + 26);
        login_ui::button(note.image.image, text_, note.control("move-cancel", {bw - 96, ui::title_h + 8, 84, 28}, !modal_),
                         "取消", note.hovered("move-cancel", mouse_), !modal_);
        panels_.push_back(std::move(note));
    }

    // The selected character's details and the buttons.
    const auto* entry = selected_char();
    Panel info(text_, x0 + grid_w + 12, y0, info_w, grid_h, entry ? entry->info.name : "空欄位",
               "欄位 " + std::to_string(selected_slot_ + 1));
    auto& io = info.image.image;
    int y = ui::title_h + 8;
    if (entry) {
        const auto& c = entry->info;
        std::size_t action = 4;
        if (entry->delete_at) action = now >= *entry->delete_at ? 8 : 2;
        if (const auto* doll = dolls_.image(c.look, action, 0, now_ms)) {
            info.sprites.push_back({doll, info.x + info_w / 2, info.y + y + 150, 2});
        }
        y += 166;
        const auto row = [&](const std::string& label, const std::string& value) {
            y += 20;
            ui::text_left(io, text_.render(label, 13, ui::dim), 16, y);
            ui::text_right(io, text_.render(value, 13, ui::white), info_w - 16, y);
        };
        // CharSelectCommon.js moveCursorToPaginated: name, job, level, exp,
        // hp, sp, map and the six stats.
        row("職業", job_name(c.job));
        row("等級", "Base " + std::to_string(c.base_level) + " / Job " + std::to_string(c.job_level));
        row("經驗值", with_commas(c.base_exp));
        row("HP / SP", std::to_string(c.hp) + " / " + std::to_string(c.sp));
        row("地圖", map_stem(c.map));
        row("Zeny", with_commas(c.zeny));
        y += 24;
        static constexpr const char* stat_names[]{"STR", "AGI", "VIT", "INT", "DEX", "LUK"};
        for (int i = 0; i < 6; ++i) {
            const int col = i % 3, line = i / 3;
            const int sx = 16 + col * 92, sy = y + line * 20;
            ui::text_left(io, text_.render(stat_names[i], 13, ui::dim), sx, sy);
            ui::text_right(io, text_.render(std::to_string(c.stats[std::size_t(i)]), 13, ui::white), sx + 80, sy);
        }
        y += 40;
        // CHARACTER_INFO chr_slot_changeCnt / chr_name_changeCnt (char_manage.hpp):
        // MSI_CHARSLOT_CHANGE_DUPLICATE / MSI_CHARNAME_CHANGE_DUPLICATE.
        {
            const auto moves = format_numbers(messages_.get(char_manage::msg_moves_left, "角色欄位可變更(%d)"),
                                              {entry->addons.slot_moves});
            const auto renames = format_numbers(messages_.get(char_manage::msg_renames_left, "角色名稱可變更(%d)"),
                                                {entry->addons.renames});
            ui::text_left(io, text_.render(moves + "　" + renames, 12, ui::dim), 16, y);
            y += 18;
        }
        if (entry->delete_at) {
            // CharSelectCommon.js formatDatetime (msg 2097) and formatDuration (msg 3349).
            const auto left = std::chrono::duration_cast<std::chrono::seconds>(*entry->delete_at - now).count();
            const auto when = std::chrono::system_clock::to_time_t(
                std::chrono::system_clock::now() +
                std::chrono::duration_cast<std::chrono::system_clock::duration>(*entry->delete_at - now));
            std::tm local{};
#ifdef _WIN32
            localtime_s(&local, &when);
#else
            localtime_r(&when, &local);
#endif
            const auto date = format_numbers(messages_.get(2097), {local.tm_mon + 1, local.tm_mday, local.tm_hour,
                                                                   local.tm_min, local.tm_sec});
            y += 4;
            ui::text_left(io, text_.render("可刪除時間：" + date, 13, login_ui::warn_text), 16, y);
            y += 20;
            const auto remain = left > 0 ? format_numbers(messages_.get(3349), {left / 3600, left / 60 % 60, left % 60})
                                         : std::string("已可刪除");
            ui::text_left(io, text_.render("剩餘：" + remain, 13, login_ui::warn_text), 16, y);
        }
    } else {
        y += 40;
        ui::text_left(io, text_.render(selected_slot_ < usable ? "這個欄位還沒有角色。" : "這個欄位無法使用。", 14, ui::dim),
                      16, y);
    }
    // Buttons at the bottom (CharSelectV4: ok / make / delete / canceldelete / finaldelete / cancel).
    const int bw = (info_w - 16 * 2 - 8) / 2, bh = 32;
    const int by0 = grid_h - 3 * bh - 28, by1 = grid_h - 2 * bh - 20, by2 = grid_h - bh - 12;
    const auto put = [&](const std::string& id, const std::string& label, int col, int by, bool enabled,
                         ro::Rgba face = ui::button) {
        const ui::Rect r{16 + col * (bw + 8), by, bw, bh};
        login_ui::button(io, text_, info.control(id, r, enabled && idle), label,
                         enabled && idle && info.hovered(id, mouse_), enabled && idle, face);
    };
    if (entry) {
        // char-manage: rename (chr_name_changeCnt > 0) and slot move (chr_slot_changeCnt > 0).
        put("rename", messages_.get(char_manage::msg_rename_button, "變更名稱"), 0, by0,
            entry->addons.renames > 0 && !entry->delete_at && !move_from_);
        put("move", messages_.get(char_manage::msg_move_button, "移動"), 1, by0,
            entry->addons.slot_moves > 0 && !move_from_);
        put("start", "開始遊戲", 0, by1, !entry->delete_at, login_ui::ok_face);
        if (!entry->delete_at) {
            put("reserve", "預約刪除", 1, by1, true, login_ui::danger_face);
        } else {
            put("cancel-delete", "取消刪除", 1, by1, true);
        }
        put("delete", "刪除", 0, by2, entry->delete_at && now >= *entry->delete_at, login_ui::danger_face);
    } else {
        put("create", "建立角色", 0, by1, selected_slot_ < usable, login_ui::ok_face);
    }
    put("back", "返回登入", 1, by2, true);
    panels_.push_back(std::move(info));
}

Panel LoginFlow::create_panel(const Frame& f, double now_ms) {
    constexpr int w = 560, h = 470;
    Panel p(text_, (f.width - w) / 2, (f.height - h) / 2, w, h, "建立角色", "欄位 " + std::to_string(create_slot_ + 1));
    auto& out = p.image.image;
    const bool idle = !modal_;
    const bool caret = int(now_ms_ / 500) % 2 == 0;
    // The preview (CharCreatev4 #style_model: stand, facing the camera).
    ui::fill(out, 16, ui::title_h + 16, 220, h - ui::title_h - 32, ui::slot_bg);
    ui::frame(out, 16, ui::title_h + 16, 220, h - ui::title_h - 32, ui::slot_edge);
    ro::protocol::Look look;
    look.job = std::uint16_t(char_manage::job_of(race_));
    look.hair = std::uint16_t(hair_);
    look.hair_palette = std::uint16_t(color_);
    look.sex = sex_;
    if (const auto* doll = dolls_.image(look, 0, 0, now_ms)) p.sprites.push_back({doll, p.x + 126, p.y + 320, 2});

    const int lx = 256, fx = 330;
    int y = ui::title_h + 24;
    ui::text_left(out, text_.render("名稱", 14, ui::dim), lx, y + 21);
    login_ui::field(out, text_, p.control("name", {fx, y, 210, 30}, idle), name_, idle && focus_ == &name_, caret);
    y += 50;
    // CharCreatev4: the race radio buttons (msg 3017/3019 titles, 3021/3022
    // descriptions; DB.getMessage(N - 1)).
    ui::text_left(out, text_.render("種族", 14, ui::dim), lx, y + 21);
    login_ui::button(out, text_, p.control("human", {fx, y, 100, 30}, idle),
                     messages_.get(char_manage::msg_human, "人類"), p.hovered("human", mouse_), idle,
                     race_ == Race::human ? ui::tab_on : ui::tab_off);
    login_ui::button(out, text_, p.control("doram", {fx + 110, y, 100, 30}, idle),
                     messages_.get(char_manage::msg_doram, "喵族"), p.hovered("doram", mouse_), idle,
                     race_ == Race::doram ? ui::tab_on : ui::tab_off);
    y += 36;
    for (const auto& line : login_ui::wrap(
             text_, messages_.get(race_ == Race::doram ? char_manage::msg_doram_info : char_manage::msg_human_info), 12,
             w - lx - 16)) {
        ui::text_left(out, text_.render(line, 12, ui::dim), lx, y + 14);
        y += 18;
    }
    y += 12;
    const auto stepper = [&](const std::string& label, const std::string& id, int value) {
        ui::text_left(out, text_.render(label, 14, ui::dim), lx, y + 21);
        login_ui::button(out, text_, p.control(id + "-", {fx, y, 34, 30}, idle), "<", p.hovered(id + "-", mouse_), idle);
        login_ui::centred(out, text_, std::to_string(value), 15, ui::white, {fx + 34, y, 142, 30});
        login_ui::button(out, text_, p.control(id + "+", {fx + 176, y, 34, 30}, idle), ">", p.hovered(id + "+", mouse_),
                         idle);
        y += 46;
    };
    // CharCreateCommon.js: msg 3346 hair style, 3347 hair colour.
    stepper(messages_.get(3346, "髮型"), "hair", hair_);
    stepper(messages_.get(3347, "髮色"), "color", color_);
    ui::text_left(out, text_.render("性別", 14, ui::dim), lx, y + 21);
    login_ui::button(out, text_, p.control("male", {fx, y, 100, 30}, idle), "男", p.hovered("male", mouse_), idle,
                     sex_ == 1 ? ui::tab_on : ui::tab_off);
    login_ui::button(out, text_, p.control("female", {fx + 110, y, 100, 30}, idle), "女", p.hovered("female", mouse_),
                     idle, sex_ == 0 ? ui::tab_on : ui::tab_off);
    y += 50;
    for (const auto& line : login_ui::wrap(text_, "名稱最多 23 個位元組；伺服器的 char_name_option 可能只接受英數字。", 12,
                                           w - lx - 16)) {
        ui::text_left(out, text_.render(line, 12, ui::dim), lx, y + 14);
        y += 18;
    }
    const int by = h - 52;
    login_ui::button(out, text_, p.control("make", {lx, by, 136, 34}, idle), "建立", idle && p.hovered("make", mouse_),
                     idle, login_ui::ok_face);
    login_ui::button(out, text_, p.control("cancel", {lx + 148, by, 136, 34}, idle), "取消",
                     idle && p.hovered("cancel", mouse_), idle);
    return p;
}

Panel LoginFlow::modal_panel(const Frame& f) {
    constexpr int w = 420;
    const auto lines = login_ui::wrap(text_, modal_->text, 14, w - 40);
    const int text_h = int(lines.size()) * 22;
    const int input_h = modal_->input ? 70 : 0;
    const int h = ui::title_h + 20 + text_h + input_h + 60;
    Panel p(text_, (f.width - w) / 2, (f.height - h) / 2, w, h, "訊息", "");
    auto& out = p.image.image;
    int y = ui::title_h + 14;
    for (const auto& line : lines) {
        y += 22;
        ui::text_left(out, text_.render(line, 14, ui::white), 20, y);
    }
    if (modal_->input) {
        y += 22;
        ui::text_left(out, text_.render(modal_->input_label, 12, ui::dim), 20, y);
        y += 8;
        login_ui::field(out, text_, p.control("field", {20, y, w - 40, 30}), modal_->field, focus_ == &modal_->field,
                        int(now_ms_ / 500) % 2 == 0);
    }
    const int by = h - 46;
    if (modal_->confirm) {
        login_ui::button(out, text_, p.control("ok", {w / 2 - 136, by, 130, 32}), "確定", p.hovered("ok", mouse_), true,
                         login_ui::ok_face);
        login_ui::button(out, text_, p.control("cancel", {w / 2 + 6, by, 130, 32}), "取消", p.hovered("cancel", mouse_));
    } else {
        login_ui::button(out, text_, p.control("ok", {w / 2 - 65, by, 130, 32}), "確定", p.hovered("ok", mouse_), true,
                         login_ui::ok_face);
    }
    return p;
}

void LoginFlow::build(const Frame& f, double now_ms) {
    panels_.clear();
    switch (stage_) {
    case Stage::login:
    case Stage::logging_in: panels_.push_back(login_panel(f)); break;
    case Stage::servers: panels_.push_back(server_panel(f)); break;
    case Stage::entering:
        panels_.push_back(status_panel(f, "連線角色伺服器：" + accepted_.servers[server_index_].name));
        break;
    case Stage::chars:
    case Stage::selecting:
        char_panels(f, now_ms);
        if (stage_ == Stage::selecting) {
            Panel note(text_, (f.width - 300) / 2, 16, 300, ui::title_h + 34, "進入遊戲中…", "");
            ui::text_left(note.image.image, text_.render("等待地圖伺服器資訊", 13, ui::dim), 12, ui::title_h + 22);
            panels_.push_back(std::move(note));
        }
        break;
    case Stage::create: panels_.push_back(create_panel(f, now_ms)); break;
    }
    if (modal_) panels_.push_back(modal_panel(f));
}

// --- control socket --------------------------------------------------------

// MCP on the login, server, character and creation screens (G of
// docs/9-archive/93-logs/935-client-fixes-2026-12-12.md). The screens have no
// game state, so `state` gives what a test needs to pick its next step and
// `input` takes the same steps as --login-script ("login" actions), queued
// behind any script steps left.
client::control::Json LoginFlow::control_state() const {
    using client::control::Json;
    Json out;
    out.set("scene", "login").set("stage", stage_name(stage_)).set("busy", busy()).set("frame_seq", double(frame_seq_));
    out.set("status", status_).set("steps_left", double(steps_.size() - std::min(step_, steps_.size())));
    if (modal_) {
        out.set("message", Json(Json::Object{{"text", modal_->text}, {"confirm", modal_->confirm}, {"input", modal_->input},
                                             {"input_label", modal_->input_label}, {"field", modal_->field.value}}));
    } else {
        out.set("message", Json());
    }
    out.set("pin_pad", pad_.visible());
    out.set("user", user_.value);
    out.set("focus", focus_ == &user_ ? "user" : focus_ == &password_ ? "password" : focus_ == &name_ ? "name" : "none");
    Json servers = Json(Json::Array{});
    for (std::size_t i = 0; i < accepted_.servers.size(); ++i) {
        const auto& server = accepted_.servers[i];
        servers.push(Json(Json::Object{{"index", double(i)}, {"name", server.name}, {"users", double(server.users)}}));
    }
    out.set("servers", servers);
    Json chars = Json(Json::Array{});
    if (session_) {
        for (const auto& entry : session_->characters()) {
            const auto& c = entry.info;
            Json j;
            j.set("slot", int(c.slot)).set("char_id", double(c.char_id)).set("name", c.name).set("job", int(c.job))
                .set("base_level", int(c.base_level)).set("map", c.map).set("delete_reserved", entry.delete_at.has_value());
            chars.push(j);
        }
    }
    out.set("chars", chars).set("selected_slot", selected_slot_).set("page", page_);
    out.set("create", Json(Json::Object{{"slot", create_slot_}, {"name", name_.value}, {"hair", hair_}, {"color", color_},
                                        {"sex", int(sex_)}, {"race", race_ == Race::human ? "human" : "doram"}}));
    // The clickable controls of the panels on screen, top panel last
    // (ids as --login-script click:ID; rect in logical pixels).
    Json controls = Json(Json::Array{});
    for (const auto& panel : panels_) {
        for (const auto& c : panel.controls) {
            controls.push(Json(Json::Object{{"id", c.id}, {"enabled", c.enabled},
                                            {"rect", Json(Json::Array{c.rect.x, c.rect.y, c.rect.w, c.rect.h})}}));
        }
    }
    out.set("controls", controls);
    return out;
}

void LoginFlow::serve_control(const Frame& f) {
    (void)f;
    if (!options_.control) return;
    using client::control::Json;
    while (auto pending = options_.control->take()) {
        const auto& request = pending->request;
        const auto cmd = request["cmd"].as_string();
        if (cmd == "state") {
            pending->answer(control_state());
        } else if (cmd == "screenshot") {
            control_shots_.push_back(std::move(pending)); // read before the swap
        } else if (cmd == "input") {
            // Only "login" actions here: {"kind": "login", "step": "click:start"}
            // (the --login-script verbs, run_script below).
            const auto& actions = request["actions"];
            std::vector<std::string> steps;
            std::string error;
            for (const auto& a : actions.as_array()) {
                if (a["kind"].as_string() != "login" || a["step"].as_string().empty()) {
                    error = "the login screens take {\"kind\": \"login\", \"step\": ...} actions (--login-script verbs)";
                    break;
                }
                steps.push_back(a["step"].as_string());
            }
            if (!error.empty() || steps.empty()) {
                pending->fail("bad_request", error.empty() ? "no actions" : error);
                continue;
            }
            // Steps already run are dropped so steps_left stays readable.
            steps_.erase(steps_.begin(), steps_.begin() + std::ptrdiff_t(std::min(step_, steps_.size())));
            step_ = 0;
            for (auto& step : steps) {
                if (options_.trace) std::cerr << "login control: " << step << '\n';
                steps_.push_back(std::move(step));
            }
            pending->answer(Json(Json::Object{{"accepted", true}, {"steps_left", double(steps_.size())}}));
        } else if (cmd == "settings") {
            pending->fail("not_in_game", "settings works once in the game");
        } else {
            pending->fail("unknown", "unknown command " + cmd);
        }
    }
}

// --- script ----------------------------------------------------------------

void LoginFlow::parse_script(const std::string& script) {
    std::stringstream stream(script);
    for (std::string step; std::getline(stream, step, ';');) {
        if (!step.empty()) steps_.push_back(step);
    }
}

// Steps (separated by ';'):
//   wait:N          N frames
//   until:STAGE     until the stage is login, servers, chars, create or
//                   message (a message box is open); gives up after 1200 frames
//   shot:FILE       saves this frame
//   click:ID        clicks a control (login: user password login quit;
//                   servers: serverN connect back; chars: slotN start create
//                   reserve cancel-delete delete back page- page+ rename move
//                   move-cancel (after move, slotN picks the target); create:
//                   name human doram hair- hair+ color- color+ male female make cancel;
//                   message: ok cancel field)
//   pick:NAME       selects the character called NAME
//   rawmove:F,T     sends the slot move F -> T without the screen's checks
//   pin:DIGITS      presses DIGITS on the PIN keypad, then OK (twice for a new PIN)
//   type:TEXT       types into the focused field; clear empties it
//   key:NAME        return tab escape backspace left right up down
//   quit            closes the screen
bool LoginFlow::run_script(bool& quit) {
    if (step_ >= steps_.size()) return false;
    if (wait_frames_ > 0) {
        --wait_frames_;
        return true;
    }
    const auto& step = steps_[step_];
    if (!step.starts_with("wait") && !step.starts_with("until") && !step.starts_with("shot")) player_acted(); // agent
    const auto colon = step.find(':');
    const auto verb = step.substr(0, colon);
    const auto arg = colon == std::string::npos ? std::string{} : step.substr(colon + 1);
    if (verb == "until") {
        const bool reached = arg == "message" ? modal_.has_value() : !modal_ && !busy() && stage_name(stage_) == arg;
        if (!reached && ++until_frames_ < 1200) return true;
        if (!reached) std::cerr << "login-script: gave up waiting for " << arg << '\n';
        until_frames_ = 0;
    } else if (verb == "wait") {
        wait_frames_ = std::max(0, std::stoi(arg) - 1);
    } else if (verb == "shot") {
        pending_shot_ = arg; // saved once this frame is drawn
    } else if (verb == "move") { // cursor: the mouse to X,Y without a click
        const auto comma = arg.find(',');
        if (comma != std::string::npos) mouse_ = ui::Rect{std::stoi(arg.substr(0, comma)), std::stoi(arg.substr(comma + 1)), 1, 1};
    } else if (verb == "hover") { // cursor: the mouse onto a control without a click
        for (auto it = panels_.rbegin(); it != panels_.rend(); ++it) {
            if (const auto* c = it->find(arg)) {
                mouse_ = ui::Rect{c->rect.x + c->rect.w / 2, c->rect.y + c->rect.h / 2, 1, 1};
                break;
            }
        }
    } else if (verb == "click") {
        bool found = false;
        for (auto it = panels_.rbegin(); it != panels_.rend() && !found; ++it) {
            if (const auto* c = it->find(arg)) {
                found = true;
                mouse_ = ui::Rect{c->rect.x + c->rect.w / 2, c->rect.y + c->rect.h / 2, 1, 1};
                if (c->enabled) click(arg);
                else std::cerr << "login-script: " << arg << " is disabled\n";
            }
            if (modal_ && !found) break; // only the message box takes clicks
        }
        if (!found) std::cerr << "login-script: no control " << arg << '\n';
    } else if (verb == "pin") {
        // Presses the digits on the open keypad, then OK (twice for a new PIN),
        // through the same click path as the mouse.
        if (!pad_.visible() || !pin_) {
            std::cerr << "login-script: no keypad open\n";
        } else {
            const int rounds = pad_.mode() == PincodePad::Mode::create ? 2 : 1;
            auto result = PincodePad::Result::none;
            for (int r = 0; r < rounds && result == PincodePad::Result::none; ++r) {
                for (const char c : arg) {
                    if (c < '0' || c > '9') continue;
                    const auto rect = pad_.digit_rect(c - '0');
                    pad_.click(rect.x + rect.w / 2, rect.y + rect.h / 2);
                }
                const auto ok = PincodePad::ok_rect();
                result = pad_.click(ok.x + ok.w / 2, ok.y + ok.h / 2);
            }
            std::cerr << "login-script: pin " << arg << " -> "
                      << (result == PincodePad::Result::ok ? "OK" : "not accepted") << '\n';
            if (result != PincodePad::Result::none) {
                pin_->answer.set_value(result == PincodePad::Result::ok ? pad_.pin() : std::string{});
                pin_.reset();
                pad_.close();
            }
        }
    } else if (verb == "rawmove") {
        // Sends CH_REQ_CHANGE_CHARACTER_SLOT as-is, skipping the checks the
        // slot screen makes, so the server's refusal (reason 1) can be tested.
        const auto comma = arg.find(',');
        if (!session_ || comma == std::string::npos) {
            std::cerr << "login-script: rawmove needs FROM,TO on the character list\n";
        } else {
            const auto from = std::uint16_t(std::stoi(arg.substr(0, comma)));
            const auto to = std::uint16_t(std::stoi(arg.substr(comma + 1)));
            std::cerr << "login screen: move slot " << from << " -> " << to << " (rawmove)\n";
            session_->move_slot(from, to, 0);
        }
    } else if (verb == "pick") {
        bool found = false;
        if (session_) {
            for (const auto& entry : session_->characters()) {
                if (entry.info.name == arg) {
                    selected_slot_ = entry.info.slot;
                    page_ = selected_slot_ / slots_per_page;
                    found = true;
                }
            }
        }
        if (!found) std::cerr << "login-script: no character " << arg << '\n';
    } else if (verb == "type") {
        if (focus_ && (!modal_ || focus_ == &modal_->field)) focus_->type(arg);
    } else if (verb == "clear") {
        if (focus_ && (!modal_ || focus_ == &modal_->field)) focus_->value.clear();
    } else if (verb == "key") {
        static const std::map<std::string, SDL_Keycode> keys{
            {"return", SDLK_RETURN}, {"tab", SDLK_TAB},   {"escape", SDLK_ESCAPE}, {"backspace", SDLK_BACKSPACE},
            {"left", SDLK_LEFT},     {"right", SDLK_RIGHT}, {"up", SDLK_UP},       {"down", SDLK_DOWN}};
        if (const auto found = keys.find(arg); found != keys.end()) key(found->second);
    } else if (verb == "quit") {
        quit = true;
    } else {
        std::cerr << "login-script: unknown step " << step << '\n';
    }
    std::cerr << "login-script: " << step << " (stage " << stage_name(stage_) << ")\n";
    ++step_;
    return true;
}

// --- agent: the steps of a plugin ---------------------------------------------

LoginFlow::LoginView LoginFlow::login_view() const {
    LoginView view;
    view.error = error_;
    // A message whose OK leads back to the login form stands for that form.
    const bool over = modal_ && !modal_->confirm && !session_ && !enter_task_.valid() && !login_task_.valid() &&
                      stage_ != Stage::servers;
    if (asking() || (modal_ && modal_->confirm)) view.stage = LoginView::Stage::busy;
    else if (over) view.stage = LoginView::Stage::login;
    else switch (stage_) {
        case Stage::login: view.stage = LoginView::Stage::login; break;
        case Stage::logging_in: view.stage = LoginView::Stage::busy; break;
        case Stage::servers: view.stage = LoginView::Stage::servers; break;
        case Stage::entering:
            view.stage = pin_ ? LoginView::Stage::pin_pad : LoginView::Stage::entering;
            if (pin_) view.pin_action = client::game_api::pin_action(int(pin_->state));
            // A state the table does not name still opens the pad (pad_mode()).
            if (pin_ && view.pin_action == LoginView::PinAction::none) {
                view.pin_action = pad_.mode() == PincodePad::Mode::create ? LoginView::PinAction::create : LoginView::PinAction::enter;
            }
            break;
        case Stage::chars: view.stage = LoginView::Stage::chars; break;
        case Stage::create: view.stage = making_ ? LoginView::Stage::busy : LoginView::Stage::create; break;
        case Stage::selecting: view.stage = LoginView::Stage::entering; break;
        }
    if (stage_ != Stage::login && stage_ != Stage::logging_in) {
        for (std::size_t i = 0; i < accepted_.servers.size(); ++i) {
            view.servers.push_back({int(i), accepted_.servers[i].name, int(accepted_.servers[i].users)});
        }
    }
    if (session_) {
        view.max_slots = session_->usable_slots();
        for (const auto& entry : session_->characters()) {
            const auto& c = entry.info;
            view.slots.push_back({int(c.slot), c.name, int(c.job), int(c.base_level), int(c.job_level), c.map});
        }
    }
    return view;
}

client::control::Json LoginFlow::login_call(const std::string& method, const client::control::Json& params,
                                            std::string& error) {
    const auto view = login_view();
    login_steps::Facts facts{view};
    if (session_) {
        for (const auto& entry : session_->characters()) {
            if (entry.delete_at) facts.being_deleted.insert(int(entry.info.slot));
        }
    }
    facts.account_known = !account_.user.empty();
    facts.player_took_over = player_took_over_;
    facts.password_refused = password_refused_;
    facts.pin_refused = pin_refused_;
    auto step = login_steps::parse(method, params, facts, error);
    if (!step) return {};
    if (modal_) click("ok"); // what the last step ended with
    take_step(*step);
    login_steps::wipe(step->password);
    login_steps::wipe(step->pin);
    return client::control::Json(client::control::Json::Object{});
}

// The same ways in as the player's clicks, so there is one set of checks and packets.
void LoginFlow::take_step(const login_steps::Step& step) {
    using Kind = login_steps::Step::Kind;
    switch (step.kind) {
    case Kind::login:
        options_.plugins->plugin_account = step.user.has_value();
        user_.value = step.user ? *step.user : account_.user;
        password_.value = step.user ? step.password : account_.password;
        start_login(true);
        break;
    case Kind::server: enter_server(std::size_t(step.index)); break;
    case Kind::pin:
        plugin_pin_ = true;
        answer_pin(step.pin);
        break;
    case Kind::select:
        move_from_.reset();
        selected_slot_ = step.slot;
        page_ = selected_slot_ / slots_per_page;
        start_game();
        break;
    case Kind::create:
        move_from_.reset();
        set_stage(Stage::chars);
        selected_slot_ = step.slot;
        page_ = selected_slot_ / slots_per_page;
        open_create();
        name_.value = step.name;
        race_ = step.doram ? Race::doram : Race::human;
        sex_ = std::uint8_t(step.sex);
        hair_ = step.hair_style;
        color_ = step.hair_color;
        make_char();
        break;
    }
}

// The worker scrambles it with the seed of this request (ro/pincode.hpp), as it does what the pad gives.
void LoginFlow::answer_pin(std::string pin) {
    if (!pin_) return;
    error_.clear();
    pin_->answer.set_value(std::move(pin));
    pin_.reset();
    pad_.close();
}

// --- the loop ----------------------------------------------------------------

std::optional<ro::net::Ticket> LoginFlow::run() {
    const auto started = Clock::now();
    bool closed = false;
    cursor_.enabled = options_.game_cursor; // cursor
    cursor_.apply(options_.files);
    while (!closed && !ticket_) {
        now_ms_ = std::chrono::duration<double, std::milli>(Clock::now() - started).count();
        const Frame f = begin_frame(window_);
        const auto place = pad_place(f);
        if (options_.plugins) options_.plugins->login_frame(login_view(), *this, double(SDL_GetTicks())); // agent

        SDL_Event event;
        while (SDL_PollEvent(&event)) {
            ui_scale::to_logical(event, window_); // dpi-scale: mouse in logical pixels
            cursor_.event(event, now_ms_);        // cursor: enter / leave, buttons
            // agent: the emergency stop, whatever is on screen. As while typing: no plugin's own key works here.
            if (options_.plugins && event.type == SDL_EVENT_KEY_DOWN &&
                client::plugins::handle_key(&options_.plugins->host(), options_.bindings, event.key.key, event.key.mod, true, false)) {
                player_acted();
                continue;
            }
            // agent: the question about a plugin takes the player's keys and clicks. Only from here, never
            // from a script or the control socket.
            if (asking()) {
                auto& consent = *options_.plugins->consent();
                if (event.type == SDL_EVENT_KEY_DOWN) {
                    consent_box_.key(consent, event.key.key, event.key.repeat);
                } else if (event.type == SDL_EVENT_MOUSE_BUTTON_DOWN && event.button.button == SDL_BUTTON_LEFT) {
                    consent_box_.mouse_down(consent, int(event.button.x), int(event.button.y));
                }
                if (event.type != SDL_EVENT_QUIT && event.type != SDL_EVENT_MOUSE_MOTION) continue;
            }
            switch (event.type) {
            case SDL_EVENT_QUIT: closed = true; break;
            case SDL_EVENT_MOUSE_MOTION: mouse_ = ui::Rect{int(event.motion.x), int(event.motion.y), 1, 1}; break;
            case SDL_EVENT_MOUSE_BUTTON_DOWN: {
                if (event.button.button != SDL_BUTTON_LEFT) break;
                const int mx = int(event.button.x), my = int(event.button.y);
                if (pad_.visible()) {
                    player_acted();
                    const auto result = pad_.click(mx - place.x, my - place.y);
                    if (pin_ && result != PincodePad::Result::none) {
                        pin_->answer.set_value(result == PincodePad::Result::ok ? pad_.pin() : std::string{});
                        pin_.reset();
                        pad_.close();
                    }
                    break;
                }
                // The top panel first; a message box takes every click.
                for (auto it = panels_.rbegin(); it != panels_.rend(); ++it) {
                    if (const auto* c = it->at(mx, my)) {
                        if (c->enabled) player_acted(), click(c->id);
                        break;
                    }
                    if (modal_) break;
                }
                break;
            }
            case SDL_EVENT_TEXT_INPUT:
                player_acted();
                if (focus_ && !pad_.visible() && (!modal_ || focus_ == &modal_->field)) focus_->type(event.text.text);
                break;
            case SDL_EVENT_KEY_DOWN:
                player_acted();
                if (pad_.visible()) {
                    if (event.key.key == SDLK_RETURN || event.key.key == SDLK_KP_ENTER) {
                        if (pad_.confirm() == PincodePad::Result::ok && pin_) {
                            pin_->answer.set_value(pad_.pin());
                            pin_.reset();
                            pad_.close();
                        }
                    } else if (event.key.key == SDLK_ESCAPE && pin_) {
                        pin_->answer.set_value({});
                        pin_.reset();
                        pad_.close();
                    }
                    break;
                }
                if (hotkeys::clipboard_key(event.key.key, event.key.mod) == hotkeys::ClipboardKey::paste) {
                    if (char* held = event.key.repeat ? nullptr : SDL_GetClipboardText()) {
                        if (focus_ && (!modal_ || focus_ == &modal_->field)) {
                            for (const auto& one : hotkeys::pasted_characters(held)) focus_->type(one);
                        }
                        SDL_free(held);
                    }
                    break;
                }
                key(event.key.key);
                break;
            default: break;
            }
        }
        serve_control(f);
        bool script_quit = false;
        if (!asking()) run_script(script_quit);
        if (auto_login_pending_ && !asking()) auto_login();
        if (script_quit) closed = true;

        // Workers.
        if (login_task_.valid() && login_task_.wait_for(std::chrono::seconds(0)) == std::future_status::ready) {
            try {
                logged_in(login_task_.get());
            } catch (const ro::net::RefusedError& error) {
                std::cerr << "login screen: " << error.what() << '\n';
                status_.clear();
                set_stage(Stage::login);
                error_ = login_steps::refused(error.refusal);
                if (plugin_password_ && error.refusal.source == ro::net::Refusal::Source::login_refused) password_refused_ = true;
                show(refusal_text(error.refusal, messages_));
            } catch (const std::exception& error) {
                std::cerr << "login screen: " << error.what() << '\n';
                status_.clear();
                set_stage(Stage::login);
                error_ = login_error(LoginError::disconnected);
                show(messages_.get(1) + "\n" + error.what());
            }
        }
        if (enter_task_.valid() && enter_task_.wait_for(std::chrono::seconds(0)) == std::future_status::ready) {
            pad_.close();
            pin_.reset();
            try {
                entered(enter_task_.get());
            } catch (const ro::net::RefusedError& error) {
                std::cerr << "login screen: " << error.what() << '\n';
                error_ = login_steps::refused(error.refusal);
                if (plugin_pin_ && error.refusal.source == ro::net::Refusal::Source::pincode) pin_refused_ = true;
                show(refusal_text(error.refusal, messages_), [this] { back_to_login(); });
            } catch (const std::exception& error) {
                std::cerr << "login screen: " << error.what() << '\n';
                error_ = login_error(LoginError::disconnected);
                show(messages_.get(2) + "\n" + error.what(), [this] { back_to_login(); });
            }
        }
        // A PIN the worker waits for.
        if (stage_ == Stage::entering && !pin_) {
            std::lock_guard lock(channel_->mutex);
            if (channel_->request && !channel_->request->shown) {
                pin_ = channel_->request;
                pin_->shown = true;
                channel_->request.reset();
                pad_.open(pad_mode(pin_->state), pin_->seed, pad_prompt(pin_->state, pin_->what));
                using ro::protocol::PincodeStep;
                if (const auto why = PincodeStep(pin_->state); why == PincodeStep::wrong || why == PincodeStep::illegal) {
                    error_ = login_error(LoginError::pin_rejected);
                    pin_refused_ = pin_refused_ || plugin_pin_;
                }
                if (options_.trace) std::cerr << "login screen: keypad for state " << pin_->state << '\n';
            }
        }
        // The char server.
        if (session_) {
            for (const auto& e : session_->poll()) apply(e);
        }
        if (!asking() && auto_select_pending_ && session_ && stage_ == Stage::chars && !modal_) {
            auto_select_pending_ = false;
            const auto& characters = session_->characters();
            const auto chosen = std::ranges::find_if(characters, [&](const ro::net::CharEntry& c) {
                return account_.character.empty() || c.info.name == account_.character;
            });
            if (chosen != characters.end()) {
                selected_slot_ = chosen->info.slot;
                start_game();
            } else if (!account_.character.empty()) {
                show("沒有名為「" + account_.character + "」的角色");
            }
        }

        // Draw.
        if (overlay_.has_background()) overlay_.draw_background(f.width, f.height);
        build(f, now_ms_);
        const double neon_seconds = double(SDL_GetTicks()) / 1000.0; // window-chrome
        for (const auto& panel : panels_) {
            overlay_.neon(float(panel.x), float(panel.y), float(panel.image.image.width), float(panel.image.image.height),
                          f.width, f.height, neon_seconds);
            overlay_.draw(panel.image.image, panel.x, panel.y, f.width, f.height);
            for (const auto& s : panel.sprites) {
                const auto& img = *s.image;
                overlay_.draw(img.image, s.feet_x - img.origin_x * s.scale, s.feet_y - img.origin_y * s.scale, f.width,
                              f.height, int(img.image.width) * s.scale, int(img.image.height) * s.scale);
            }
        }
        if (pad_.visible()) {
            std::optional<ui::Rect> hover;
            if (mouse_) hover = ui::Rect{mouse_->x - place.x, mouse_->y - place.y, 1, 1};
            const auto image = pad_.image(text_, hover);
            overlay_.neon(float(place.x), float(place.y), float(image.image.width), float(image.image.height), f.width,
                          f.height, neon_seconds);
            overlay_.draw(image.image, place.x, place.y, f.width, f.height);
        }
        // agent: over everything but the cursor, and not one of panels_, whose controls a script can click.
        const Panel* question = nullptr;
        if (asking()) {
            question = &consent_box_.panel(text_, *options_.plugins->consent(), f.width, f.height, mouse_);
            const auto& image = question->image.image;
            overlay_.neon(float(question->x), float(question->y), float(image.width), float(image.height), f.width, f.height,
                          neon_seconds);
            overlay_.draw(image, question->x, question->y, f.width, f.height);
        }
        // cursor: DEFAULT, CLICK over an enabled control of the top panel
        // (CursorManager.js bindMouseEvents), drawn over everything.
        if (mouse_ && (!cursor_moved_ || cursor_moved_->x != mouse_->x || cursor_moved_->y != mouse_->y)) {
            cursor_.inside = true; // also --login-script moves
            cursor_moved_ = mouse_;
        }
        {
            game_cursor::Scene scene;
            // ui-finish: the PIN keypad's keys and buttons take CLICK too.
            if (question) {
                const auto* c = mouse_ ? question->at(mouse_->x, mouse_->y) : nullptr;
                scene.ui_clickable = c && c->enabled;
            } else if (mouse_ && pad_.visible()) {
                const auto pad_at = pad_place(f);
                scene.ui_clickable = pad_.on_button(mouse_->x - pad_at.x, mouse_->y - pad_at.y);
            }
            if (!question && mouse_ && !pad_.visible()) {
                for (auto it = panels_.rbegin(); it != panels_.rend(); ++it) {
                    if (const auto* c = it->at(mouse_->x, mouse_->y)) {
                        scene.ui_clickable = c->enabled;
                        break;
                    }
                    if (modal_) break;
                }
            }
            cursor_.frame(scene, now_ms_);
            if (const auto* image = cursor_.image(now_ms_); image && mouse_) {
                overlay_.draw(image->image, mouse_->x - image->origin_x, mouse_->y - image->origin_y, f.width, f.height);
            }
        }
        if (!pending_shot_.empty()) {
            if (!options_.save_screenshot || !options_.save_screenshot(pending_shot_, f.pixel_w, f.pixel_h)) {
                std::cerr << "login-script: screenshot failed: " << SDL_GetError() << '\n';
            }
            pending_shot_.clear();
        }
        client::control::answer_screenshots(control_shots_, f.width, f.height, f.pixel_w, f.pixel_h, frame_seq_++, 0);
        SDL_GL_SwapWindow(window_);
        if (bgm_) bgm_->update();
        audio_.update();
        // frame_pace.hpp: no more than 60 a second while another window has the keyboard.
        if (window_view_.look(window_) != frame_pace::View::played) {
            if (const auto wait = pass_beat_.wait(SDL_GetTicksNS(), frame_pace::hidden_passes)) SDL_DelayNS(wait);
            (void)pass_beat_.due(SDL_GetTicksNS(), frame_pace::hidden_passes);
        }
    }
    if (ticket_) {
        // review client#22: back from the game (resume) the form was never
        // used; start_login() already copied it when this flow logged in.
        if (!options_.resume) {
            account_.user = user_.value;
            account_.password = password_.value;
        }
        if (bgm_) bgm_->stop();
        return ticket_;
    }
    // Closed: give up a pending PIN, then let the workers finish.
    if (pin_) {
        pin_->answer.set_value({});
        pin_.reset();
    }
    channel_->cancel(); // review client#19: also refuses requests the worker makes from now on
    cancel_->store(true); // and stops their connects and network waits
    if (login_task_.valid()) {
        try {
            (void)login_task_.get();
        } catch (const std::exception&) {
        }
    }
    if (enter_task_.valid()) {
        try {
            (void)enter_task_.get();
        } catch (const std::exception&) {
        }
    }
    std::cerr << "login screen: window closed\n";
    return std::nullopt;
}

} // namespace

std::optional<ro::net::Ticket> login_on_screen(SDL_Window* window, ro::net::Account& account,
                                               const ro::protocol::PacketLengths& lengths, ro::net::Log trace,
                                               const LoginScreenOptions& options) {
    std::optional<LoginFlow> flow;
    try {
        flow.emplace(window, account, lengths, std::move(trace), options);
    } catch (const std::exception& error) {
        // No font: the console prompt (account.ask_pincode) stays.
        std::cerr << "login screen: " << error.what() << "; logging in without it\n";
        return ro::net::select_character(account, lengths, [](const std::string& line) { std::cerr << line << '\n'; },
                                         {});
    }
    return flow->run();
}

int pincode_ui_test(SDL_Window* window, const std::string& spec, const LoginScreenOptions& options) {
    // SEED[:STATE[:DIGITS]]
    std::uint32_t seed = 0;
    std::uint16_t state = 1;
    std::string digits;
    {
        const auto first = spec.find(':');
        seed = std::uint32_t(std::stoul(spec.substr(0, first), nullptr, 0));
        if (first != std::string::npos) {
            const auto second = spec.find(':', first + 1);
            state = std::uint16_t(std::stoi(spec.substr(first + 1, second - first - 1)));
            if (second != std::string::npos) digits = spec.substr(second + 1);
        }
    }
    // review client#36: DIGITS is empty or a whole PIN; anything else would
    // click keys that do not exist or never reach OK.
    if (!digits.empty() && (digits.size() != std::size_t(PincodePad::pin_length) ||
                            !std::ranges::all_of(digits, [](char c) { return c >= '0' && c <= '9'; }))) {
        std::cerr << "pincode-ui-test: DIGITS must be " << PincodePad::pin_length << " digits 0-9, not \"" << digits
                  << "\"\n";
        return 2;
    }
    const TextRenderer text(font_of(options));
    ScreenOverlay overlay;
    PincodePad pad;
    pad.open(pad_mode(state), seed, pad_prompt(state, ro::protocol::pincode_step_text(state)));
    const auto print_layout = [&] {
        std::cerr << "pincode-ui-test: visual seed " << pad.visual_seed() << ", keys by slot (0, then 1-9):";
        for (const auto d : pad.layout()) std::cerr << ' ' << int(d);
        std::cerr << '\n';
    };
    std::cerr << "pincode-ui-test: seed " << seed << " state " << state << " ("
              << ro::protocol::pincode_step_text(state) << "), "
              << (pad.mode() == PincodePad::Mode::enter ? "one field" : "new PIN and confirmation") << '\n';
    print_layout();

    // The clicks to make: each digit, OK after each round (create: twice).
    std::vector<int> script; // 0-9 digits, -1 OK
    if (!digits.empty()) {
        const int rounds = pad.mode() == PincodePad::Mode::create ? 2 : 1;
        for (int r = 0; r < rounds; ++r) {
            for (const char c : digits) script.push_back(c - '0');
            script.push_back(-1);
        }
    }
    const std::deque<std::string> lines{"char: " + ro::protocol::pincode_step_text(state) + " (--pincode-ui-test)"};
    const int shot_frame = options.screenshot_frame > 0 ? options.screenshot_frame : 60;
    std::size_t step = 0;
    int result = 0;
    bool done = false, shot = options.screenshot.empty();
    std::optional<ui::Rect> hover;
    for (int frame = 1; !(done && shot); ++frame) {
        const Frame f = begin_frame(window);
        SDL_Event event;
        bool quit = false;
        while (SDL_PollEvent(&event)) {
            ui_scale::to_logical(event, window); // dpi-scale: mouse in logical pixels
            if (event.type == SDL_EVENT_QUIT) quit = true;
        }
        if (quit) break;
        // One scripted click every 10 frames, the mouse resting on that key.
        if (!done && step < script.size() && frame % 10 == 0) {
            const int key = script[step++];
            const auto r = key < 0 ? PincodePad::ok_rect() : pad.digit_rect(key);
            hover = ui::Rect{r.x + r.w / 2, r.y + r.h / 2, 1, 1};
            if (key >= 0) {
                int slot = 0;
                while (slot < 9 && pad.layout()[std::size_t(slot)] != key) ++slot; // review client#36
                std::cerr << "pincode-ui-test: click " << key << " (slot " << slot << " at " << r.x << ", " << r.y
                          << ")\n";
            }
            const auto clicked = pad.click(hover->x, hover->y);
            if (key < 0) {
                std::cerr << "pincode-ui-test: OK -> " << (clicked == PincodePad::Result::ok ? "accepted" : "next field")
                          << '\n';
                if (clicked != PincodePad::Result::ok) print_layout();
            }
            if (clicked == PincodePad::Result::ok) {
                const auto pin = pad.pin();
                const auto wire = ro::protocol::encrypt_pincode(pin, seed);
                const auto back = wire ? ro::protocol::decrypt_pincode(*wire, seed) : std::nullopt;
                const auto packet = pad.mode() == PincodePad::Mode::enter ? "CH_SECOND_PASSWD_ACK 0x08b8"
                                                                          : "CH_MAKE_SECOND_PASSWD 0x08ba";
                std::cerr << "pincode-ui-test: PIN " << pin << " -> wire " << wire.value_or("?") << " (" << packet
                          << "), rathena char_pincode_decrypt -> " << back.value_or("?") << '\n';
                result = back && *back == pin && pin == digits ? 0 : 1;
                done = true;
            }
        }
        if (script.empty() && frame >= shot_frame) done = true;
        if (!done && !script.empty() && step >= script.size()) { // review client#36: every click made, no OK
            std::cerr << "pincode-ui-test: OK was not accepted\n";
            result = 1;
            done = true;
        }
        draw_screen(overlay, text, f, "登入中：--pincode-ui-test", lines, pad, hover);
        if (!shot && (frame >= shot_frame || done)) {
            if (!options.save_screenshot || !options.save_screenshot(options.screenshot, f.pixel_w, f.pixel_h)) {
                std::cerr << "screenshot failed: " << SDL_GetError() << '\n';
                result = 1;
            }
            shot = true;
        }
        SDL_GL_SwapWindow(window);
    }
    return result;
}
