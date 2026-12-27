// ro_city_viewer: shows a city made in Blender as ro_client will draw it
// (docs/2-dev/25-programs/255-ro-city-design.md).
#include "ro_city/lamp_light.hpp"
#include "ro_city/renderer.hpp"
#include "ro_city/sky.hpp"
#include "ro_city/walk_grid.hpp"
#include "viewer_math.hpp"

#include "ro/grf.hpp"

#include <SDL3/SDL.h>
#include <SDL3/SDL_main.h>
#include <SDL3/SDL_opengl.h>

#include <backends/imgui_impl_opengl3.h>
#include <backends/imgui_impl_sdl3.h>
#include <imgui.h>

#define STB_IMAGE_WRITE_IMPLEMENTATION
#include <stb_image_write.h>

#include <algorithm>
#include <array>
#include <cctype>
#include <chrono>
#include <cmath>
#include <filesystem>
#include <iostream>
#include <memory>
#include <optional>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

namespace fs = std::filesystem;
using namespace viewer;

fs::path utf8(const std::string& text) { return fs::path(std::u8string(text.begin(), text.end())); }
std::string utf8(const fs::path& path) {
    const auto text = path.u8string();
    return {text.begin(), text.end()};
}

enum class View { game, top, free };

struct Options {
    fs::path city, original, walk, shot;
    int width = 1920, height = 1200, bench = 0, check = 0;
    std::optional<Vec3> cell; // x, y and height are in cells
    float yaw = 0, pitch = 50, distance = 400;
    View view = View::game;
    int fine = 2; // pixels drawn for one shown, each way
    float at = 0; // seconds on the waves' clock, for a picture
    ro_city::SkyClock sky;
    bool ui = true, show_original = false, grid = false, person = true, shadows = true, lamp_shadows = true, fade = true;
};

// CITY may be a .glb inside a packed archive: city.grf/payon.glb.
ro_city::City load_any(const fs::path& path) {
    const auto archive = path.parent_path();
    std::error_code error;
    auto extension = utf8(archive.extension());
    std::ranges::transform(extension, extension.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    if (extension != ".grf" || !fs::is_regular_file(archive, error)) return ro_city::load_city(path);
    const auto bytes = ro::GrfArchive(archive).read(utf8(path.filename()));
    if (!bytes) throw std::runtime_error(utf8(path.filename()) + " is not in " + utf8(archive));
    return ro_city::load_city(std::string(reinterpret_cast<const char*>(bytes->data()), bytes->size()), path);
}

const char* usage = R"(Usage: ro_city_viewer CITY.glb [options]
       ro_city_viewer ARCHIVE.grf/MAP.glb [options]   a map out of a packed city.grf
  --original FILE   the original map, to compare with (Tab switches)
  --walk FILE       the map's walk cells (ro_city_export)
  --view game|top|free
  --cell X,Y        look at this cell
  --yaw D --pitch D --distance N
  --size WxH        window or picture size
  --shot FILE.png   draw one picture and leave
  --show-original   start with the original map
  --grid  --no-person  --no-shadows  --no-lamp-shadows  --no-fade  --no-ui
  --time auto|H:MM  the time of day (auto: a day lasts half an hour; default in a window)
  --weather auto|clear|cloudy|rain|snow|fog
  --aa 1|2          draw twice as fine and average (2, the default)
  --at S            a picture S seconds later: waves, clouds, rain
  --bench N         draw N frames, print the mean time and leave
  --check-numbers N draw N moments, count the pixels that are no number (black
                    squares in the client's bloom) and leave; 1 if there are any
)";

Options parse(int argc, char** argv) {
    Options o;
    bool timed = false, weathered = false;
    for (int i = 1; i < argc; ++i) {
        const std::string arg = argv[i];
        const auto value = [&]() -> std::string {
            if (i + 1 >= argc) throw std::runtime_error(arg + " needs a value");
            return argv[++i];
        };
        const auto pair = [&](char mark) {
            const auto text = value();
            const auto at = text.find(mark);
            if (at == text.npos) throw std::runtime_error(arg + " needs two numbers");
            return std::pair{std::stof(text.substr(0, at)), std::stof(text.substr(at + 1))};
        };
        if (arg == "--original") o.original = utf8(value());
        else if (arg == "--walk") o.walk = utf8(value());
        else if (arg == "--shot") o.shot = utf8(value());
        else if (arg == "--yaw") o.yaw = std::stof(value());
        else if (arg == "--pitch") o.pitch = std::stof(value());
        else if (arg == "--distance") o.distance = std::stof(value());
        else if (arg == "--bench") o.bench = std::stoi(value());
        else if (arg == "--check-numbers") o.check = std::stoi(value());
        else if (arg == "--aa") o.fine = std::clamp(std::stoi(value()), 1, 2);
        else if (arg == "--at") o.at = std::stof(value());
        else if (arg == "--time") {
            const auto text = value();
            timed = true;
            o.sky.fixed_hour = text == "auto" ? std::nullopt : ro_city::read_hour(text);
            if (text != "auto" && !o.sky.fixed_hour) throw std::runtime_error("--time: auto or 0:00 to 23:59");
        } else if (arg == "--weather") {
            const auto text = value();
            weathered = true;
            o.sky.fixed_kind = text == "auto" ? std::nullopt : ro_city::weather_named(text);
            if (text != "auto" && !o.sky.fixed_kind) throw std::runtime_error("Unknown weather " + text);
        } else if (arg == "--cell") {
            const auto [x, y] = pair(',');
            o.cell = Vec3{x, 0, y};
        } else if (arg == "--size") {
            const auto [w, h] = pair('x');
            o.width = std::clamp(int(w), 64, 8192), o.height = std::clamp(int(h), 64, 8192);
        } else if (arg == "--view") {
            const auto name = value();
            if (name == "game") o.view = View::game;
            else if (name == "top") o.view = View::top;
            else if (name == "free") o.view = View::free;
            else throw std::runtime_error("Unknown view " + name);
        } else if (arg == "--show-original") o.show_original = true;
        else if (arg == "--grid") o.grid = true;
        else if (arg == "--no-person") o.person = false;
        else if (arg == "--no-shadows") o.shadows = false;
        else if (arg == "--no-lamp-shadows") o.lamp_shadows = false;
        else if (arg == "--no-fade") o.fade = false;
        else if (arg == "--no-ui") o.ui = false;
        else if (!arg.starts_with("--") && o.city.empty()) o.city = utf8(arg);
        else throw std::runtime_error("Unknown option " + arg);
    }
    if (o.city.empty()) throw std::runtime_error("No city file given");
    if (!o.shot.empty() || o.bench > 0 || o.check > 0) { // a picture or a measurement: the same every time
        if (!timed) o.sky.fixed_hour = ro_city::Sky{}.hour;
        if (!weathered) o.sky.fixed_kind = ro_city::WeatherKind::clear;
    }
    return o;
}

// Plain coloured triangles in world space: the walk cells and the person.
class Overlay {
public:
    Overlay() {
        const auto get = [](const char* name) { return SDL_GL_GetProcAddress(name); };
#define GET(type, name) name = reinterpret_cast<type>(get("gl" #name))
        GET(PFNGLCREATESHADERPROC, CreateShader);
        GET(PFNGLSHADERSOURCEPROC, ShaderSource);
        GET(PFNGLCOMPILESHADERPROC, CompileShader);
        GET(PFNGLCREATEPROGRAMPROC, CreateProgram);
        GET(PFNGLATTACHSHADERPROC, AttachShader);
        GET(PFNGLLINKPROGRAMPROC, LinkProgram);
        GET(PFNGLUSEPROGRAMPROC, UseProgram);
        GET(PFNGLGETUNIFORMLOCATIONPROC, GetUniformLocation);
        GET(PFNGLUNIFORMMATRIX4FVPROC, UniformMatrix4fv);
        GET(PFNGLGENVERTEXARRAYSPROC, GenVertexArrays);
        GET(PFNGLBINDVERTEXARRAYPROC, BindVertexArray);
        GET(PFNGLGENBUFFERSPROC, GenBuffers);
        GET(PFNGLBINDBUFFERPROC, BindBuffer);
        GET(PFNGLBUFFERDATAPROC, BufferData);
        GET(PFNGLVERTEXATTRIBPOINTERPROC, VertexAttribPointer);
        GET(PFNGLENABLEVERTEXATTRIBARRAYPROC, EnableVertexAttribArray);
#undef GET
        const char* vertex = "#version 330 core\nlayout(location=0) in vec3 p; layout(location=1) in vec4 c;"
                             "uniform mat4 m; out vec4 v; void main() { v = c; gl_Position = m * vec4(p, 1.0); }";
        const char* fragment = "#version 330 core\nin vec4 v; out vec4 f; void main() { f = v; }";
        program_ = CreateProgram();
        for (const auto& [kind, source] : {std::pair{GL_VERTEX_SHADER, vertex}, {GL_FRAGMENT_SHADER, fragment}}) {
            const auto shader = CreateShader(GLenum(kind));
            ShaderSource(shader, 1, &source, nullptr);
            CompileShader(shader);
            AttachShader(program_, shader);
        }
        LinkProgram(program_);
        matrix_ = GetUniformLocation(program_, "m");
        GenVertexArrays(1, &vao_);
        BindVertexArray(vao_);
        GenBuffers(1, &vbo_);
        BindBuffer(GL_ARRAY_BUFFER, vbo_);
        EnableVertexAttribArray(0);
        VertexAttribPointer(0, 3, GL_FLOAT, GL_FALSE, sizeof(Point), nullptr);
        EnableVertexAttribArray(1);
        VertexAttribPointer(1, 4, GL_FLOAT, GL_FALSE, sizeof(Point), reinterpret_cast<void*>(12));
        BindVertexArray(0);
    }
    struct Point {
        Vec3 at;
        std::array<float, 4> color;
    };
    std::vector<Point> points;

    void quad(Vec3 a, Vec3 b, Vec3 c, Vec3 d, std::array<float, 4> color) {
        for (const auto& corner : {a, b, c, a, c, d}) points.push_back({corner, color});
    }
    void flush(const Mat4& clip, bool depth_write) {
        if (points.empty()) return;
        glEnable(GL_DEPTH_TEST);
        glDepthMask(depth_write);
        glDisable(GL_CULL_FACE);
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
        UseProgram(program_);
        UniformMatrix4fv(matrix_, 1, GL_FALSE, clip.data());
        BindVertexArray(vao_);
        BindBuffer(GL_ARRAY_BUFFER, vbo_);
        BufferData(GL_ARRAY_BUFFER, GLsizeiptr(points.size() * sizeof(Point)), points.data(), GL_STREAM_DRAW);
        glDrawArrays(GL_TRIANGLES, 0, GLsizei(points.size()));
        BindVertexArray(0);
        UseProgram(0);
        glDepthMask(GL_TRUE);
        glDisable(GL_BLEND);
        points.clear();
    }

private:
    PFNGLCREATESHADERPROC CreateShader;
    PFNGLSHADERSOURCEPROC ShaderSource;
    PFNGLCOMPILESHADERPROC CompileShader;
    PFNGLCREATEPROGRAMPROC CreateProgram;
    PFNGLATTACHSHADERPROC AttachShader;
    PFNGLLINKPROGRAMPROC LinkProgram;
    PFNGLUSEPROGRAMPROC UseProgram;
    PFNGLGETUNIFORMLOCATIONPROC GetUniformLocation;
    PFNGLUNIFORMMATRIX4FVPROC UniformMatrix4fv;
    PFNGLGENVERTEXARRAYSPROC GenVertexArrays;
    PFNGLBINDVERTEXARRAYPROC BindVertexArray;
    PFNGLGENBUFFERSPROC GenBuffers;
    PFNGLBINDBUFFERPROC BindBuffer;
    PFNGLBUFFERDATAPROC BufferData;
    PFNGLVERTEXATTRIBPOINTERPROC VertexAttribPointer;
    PFNGLENABLEVERTEXATTRIBARRAYPROC EnableVertexAttribArray;
    GLuint program_ = 0, vao_ = 0, vbo_ = 0;
    GLint matrix_ = -1;
};

// The picture is drawn here first (8 samples), then copied to the window or
// saved: a hidden window has no pixels of its own to read back.
class Canvas {
public:
    // `floats`: numbers over 1 and those that are none are kept, as in the client's HD-2D picture.
    void size(int width, int height, int fine, bool floats = false) {
        if (width == width_ && height == height_ && fine == fine_) return;
        width_ = width, height_ = height, fine_ = fine;
        const auto get = [](const char* name) { return SDL_GL_GetProcAddress(name); };
        GenFramebuffers = reinterpret_cast<PFNGLGENFRAMEBUFFERSPROC>(get("glGenFramebuffers"));
        BindFramebuffer = reinterpret_cast<PFNGLBINDFRAMEBUFFERPROC>(get("glBindFramebuffer"));
        GenRenderbuffers = reinterpret_cast<PFNGLGENRENDERBUFFERSPROC>(get("glGenRenderbuffers"));
        BindRenderbuffer = reinterpret_cast<PFNGLBINDRENDERBUFFERPROC>(get("glBindRenderbuffer"));
        Storage = reinterpret_cast<PFNGLRENDERBUFFERSTORAGEMULTISAMPLEPROC>(get("glRenderbufferStorageMultisample"));
        Attach = reinterpret_cast<PFNGLFRAMEBUFFERRENDERBUFFERPROC>(get("glFramebufferRenderbuffer"));
        Blit = reinterpret_cast<PFNGLBLITFRAMEBUFFERPROC>(get("glBlitFramebuffer"));
        if (!target_[0]) {
            GenFramebuffers(3, target_);
            GenRenderbuffers(4, buffer_);
        }
        const auto store = [&](int buffer, int samples, GLenum format, int target, GLenum place, int scale) {
            BindRenderbuffer(GL_RENDERBUFFER, buffer_[buffer]);
            Storage(GL_RENDERBUFFER, samples, format, width * scale, height * scale);
            BindFramebuffer(GL_FRAMEBUFFER, target_[target]);
            Attach(GL_FRAMEBUFFER, place, GL_RENDERBUFFER, buffer_[buffer]);
        };
        const int samples = fine > 1 ? 4 : 8;
        const GLenum color = floats ? GL_RGBA16F : GL_RGBA8;
        store(0, samples, color, 0, GL_COLOR_ATTACHMENT0, fine);
        store(1, samples, GL_DEPTH_COMPONENT24, 0, GL_DEPTH_ATTACHMENT, fine);
        store(3, 0, color, 2, GL_COLOR_ATTACHMENT0, fine);
        store(2, 0, color, 1, GL_COLOR_ATTACHMENT0, 1);
    }
    void begin() {
        BindFramebuffer(GL_FRAMEBUFFER, target_[0]);
        glViewport(0, 0, width_ * fine_, height_ * fine_);
    }
    void resolve() {
        // The samples of each pixel first, then the pixels: exactly two to one, a linear fetch is their mean.
        const int w = width_ * fine_, h = height_ * fine_;
        BindFramebuffer(GL_READ_FRAMEBUFFER, target_[0]);
        BindFramebuffer(GL_DRAW_FRAMEBUFFER, target_[2]);
        Blit(0, 0, w, h, 0, 0, w, h, GL_COLOR_BUFFER_BIT, GL_NEAREST);
        BindFramebuffer(GL_READ_FRAMEBUFFER, target_[2]);
        BindFramebuffer(GL_DRAW_FRAMEBUFFER, target_[1]);
        Blit(0, 0, w, h, 0, 0, width_, height_, GL_COLOR_BUFFER_BIT, GL_LINEAR);
    }
    void show() {
        BindFramebuffer(GL_READ_FRAMEBUFFER, target_[1]);
        BindFramebuffer(GL_DRAW_FRAMEBUFFER, 0);
        Blit(0, 0, width_, height_, 0, 0, width_, height_, GL_COLOR_BUFFER_BIT, GL_NEAREST);
        BindFramebuffer(GL_FRAMEBUFFER, 0);
    }
    // Pixels of the resolved picture that are no number or have no end: x, y from the top left.
    std::vector<std::array<int, 2>> broken() {
        BindFramebuffer(GL_FRAMEBUFFER, target_[1]);
        std::vector<float> pixels(std::size_t(width_) * std::size_t(height_) * 4);
        glReadPixels(0, 0, width_, height_, GL_RGBA, GL_FLOAT, pixels.data());
        BindFramebuffer(GL_FRAMEBUFFER, 0);
        std::vector<std::array<int, 2>> found;
        for (std::size_t i = 0; i < pixels.size(); i += 4)
            if (!(std::isfinite(pixels[i]) && std::isfinite(pixels[i + 1]) && std::isfinite(pixels[i + 2])))
                found.push_back({int(i / 4) % width_, height_ - 1 - int(i / 4) / width_});
        return found;
    }
    bool save(const fs::path& path) {
        BindFramebuffer(GL_FRAMEBUFFER, target_[1]);
        std::vector<unsigned char> pixels(std::size_t(width_) * std::size_t(height_) * 3);
        glPixelStorei(GL_PACK_ALIGNMENT, 1);
        glReadPixels(0, 0, width_, height_, GL_RGB, GL_UNSIGNED_BYTE, pixels.data());
        BindFramebuffer(GL_FRAMEBUFFER, 0);
        if (path.has_parent_path()) fs::create_directories(path.parent_path());
        stbi_flip_vertically_on_write(1);
        return stbi_write_png(utf8(path).c_str(), width_, height_, 3, pixels.data(), width_ * 3) != 0;
    }

private:
    PFNGLGENFRAMEBUFFERSPROC GenFramebuffers = nullptr;
    PFNGLBINDFRAMEBUFFERPROC BindFramebuffer = nullptr;
    PFNGLGENRENDERBUFFERSPROC GenRenderbuffers = nullptr;
    PFNGLBINDRENDERBUFFERPROC BindRenderbuffer = nullptr;
    PFNGLRENDERBUFFERSTORAGEMULTISAMPLEPROC Storage = nullptr;
    PFNGLFRAMEBUFFERRENDERBUFFERPROC Attach = nullptr;
    PFNGLBLITFRAMEBUFFERPROC Blit = nullptr;
    GLuint target_[3]{}, buffer_[4]{};
    int width_ = 0, height_ = 0, fine_ = 1;
};

// A city file that is read again when Blender writes it anew.
struct Shown {
    fs::path path;
    fs::file_time_type written{};
    ro_city::City city;
    std::unique_ptr<ro_city::Renderer> renderer;
    std::string error;

    void load() {
        std::error_code ignored;
        written = fs::last_write_time(path, ignored);
        auto read = load_any(path);
        renderer = std::make_unique<ro_city::Renderer>(
            read, [](const char* name) { return reinterpret_cast<void*>(SDL_GL_GetProcAddress(name)); });
        city = std::move(read);
        error.clear();
    }
    // Waits until the file has stopped changing; a half-written one keeps the old city.
    void reload_if_changed() {
        std::error_code failed;
        const auto now = fs::last_write_time(path, failed);
        if (failed || now == written || fs::file_time_type::clock::now() - now < std::chrono::seconds(1)) return;
        try {
            load();
        } catch (const std::exception& problem) {
            written = now;
            error = problem.what();
        }
    }
};

class Viewer {
public:
    explicit Viewer(Options options) : o_(std::move(options)) {
        if (!SDL_Init(SDL_INIT_VIDEO)) throw std::runtime_error(SDL_GetError());
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_PROFILE_MASK, SDL_GL_CONTEXT_PROFILE_CORE);
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_MAJOR_VERSION, 3);
        SDL_GL_SetAttribute(SDL_GL_CONTEXT_MINOR_VERSION, 3);
        const bool hidden = !o_.shot.empty() || o_.bench > 0 || o_.check > 0;
        window_ = SDL_CreateWindow("ro_city_viewer", o_.width, o_.height,
                                   SDL_WINDOW_OPENGL | SDL_WINDOW_RESIZABLE | (hidden ? SDL_WINDOW_HIDDEN : 0));
        if (!window_) throw std::runtime_error(SDL_GetError());
        context_ = SDL_GL_CreateContext(window_);
        if (!context_) throw std::runtime_error(SDL_GetError());
        SDL_GL_SetSwapInterval(hidden ? 0 : 1);
        overlay_ = std::make_unique<Overlay>();

        made_.path = o_.city;
        made_.load();
        if (!o_.original.empty()) {
            original_.path = o_.original;
            original_.load();
        }
        if (!o_.walk.empty()) grid_ = ro_city::load_walk_grid(o_.walk);

        if (o_.cell) {
            person_ = *o_.cell;
        } else if (grid_) {
            person_ = {float(grid_->width) / 2, 0, float(grid_->height) / 2};
        } else {
            for (std::size_t k = 0; k < 3; ++k)
                person_[k] = (made_.city.low[k] + made_.city.high[k]) / 2 / ro_city::units_per_cell;
        }
        settle();
        frame_.shadows = o_.shadows;
        frame_.lamp_shadows = o_.lamp_shadows;
        frame_.fade = o_.fade;
        look_up(0);
    }
    ~Viewer() {
        if (gui_) {
            ImGui_ImplOpenGL3_Shutdown();
            ImGui_ImplSDL3_Shutdown();
            ImGui::DestroyContext();
        }
        made_.renderer.reset();
        original_.renderer.reset();
        if (context_) SDL_GL_DestroyContext(context_);
        if (window_) SDL_DestroyWindow(window_);
        SDL_Quit();
    }
    Viewer(const Viewer&) = delete;
    Viewer& operator=(const Viewer&) = delete;

    int run() {
        std::cout << made_.city.instances.size() << " objects, " << made_.city.meshes.size() << " meshes, "
                  << made_.city.triangles() << " triangles, " << made_.city.images.size() << " pictures ("
                  << made_.renderer->stats().texture_bytes / (1024 * 1024) << " MB)\n";
        std::array<std::size_t, 8> kinds{};
        for (const auto& lamp : made_.city.lamps) ++kinds[std::size_t(ro_city::kind_of(lamp))];
        using enum ro_city::LampKind;
        const auto of = [&](ro_city::LampKind k) { return kinds[std::size_t(k)]; };
        std::cout << made_.city.lamps.size() << " lights: " << of(glass) << " lamps, " << of(flame) << " open fires, " << of(window) + of(paper_window)
                  << " lit windows, " << of(tinted) << " of the map's own";
        if (of(paper_window) + of(lantern) + of(coals) + of(candle) > 0)
            std::cout << " (" << of(paper_window) << " windows of paper, " << of(lantern) << " lanterns, " << of(coals) << " beds of coals, "
                      << of(candle) << " candles)";
        std::cout << "\n";
        if (!o_.shot.empty()) {
            canvas_.size(o_.width, o_.height, o_.fine);
            draw(o_.width, o_.height, o_.at);
            canvas_.resolve();
            if (!canvas_.save(o_.shot)) throw std::runtime_error("Cannot write " + utf8(o_.shot));
            return 0;
        }
        if (o_.bench > 0) return bench();
        if (o_.check > 0) return check_numbers();
        start_gui();
        auto last = SDL_GetTicksNS();
        double since_check = 0;
        while (running_) {
            const auto now = SDL_GetTicksNS();
            const float seconds = std::min(float(double(now - last) / 1e9), 0.1f);
            last = now;
            events();
            move(seconds);
            look_up(seconds);
            since_check += seconds;
            if (since_check > 0.5) {
                since_check = 0;
                made_.reload_if_changed();
            }
            int width = 0, height = 0;
            SDL_GetWindowSizeInPixels(window_, &width, &height);
            if (width < 1 || height < 1) {
                SDL_Delay(50);
                continue;
            }
            canvas_.size(width, height, o_.fine);
            draw(width, height, float(double(now) / 1e9));
            canvas_.resolve();
            if (shot_requested_) {
                shot_requested_ = false;
                const auto file = fs::path("city_" + std::to_string(now / 1000000) + ".png");
                note_ = canvas_.save(file) ? "已存檔 " + utf8(fs::absolute(file)) : "截圖存檔失敗";
            }
            canvas_.show();
            panel(seconds);
            SDL_GL_SwapWindow(window_);
        }
        return 0;
    }

private:
    int check_numbers() {
        canvas_.size(o_.width, o_.height, 1, true);
        o_.fine = 1;
        std::size_t moments = 0, most = 0;
        for (int i = 0; i < o_.check; ++i) {
            const float at = o_.at + float(i) * 0.137f; // not in step with the waves
            draw(o_.width, o_.height, at);
            canvas_.resolve();
            const auto found = canvas_.broken();
            const auto count = found.size();
            if (count > 0 && moments < 5) {
                std::cout << "at " << at << " s: " << count << " pixels are no number:";
                for (std::size_t k = 0; k < std::min<std::size_t>(count, 12); ++k) std::cout << ' ' << found[k][0] << ',' << found[k][1];
                std::cout << '\n';
            }
            moments += count > 0, most = std::max(most, count);
        }
        std::cout << moments << " of " << o_.check << " moments have pixels that are no number, " << most << " at most\n";
        return moments > 0 ? 1 : 0;
    }
    int bench() {
        canvas_.size(o_.width, o_.height, o_.fine);
        for (int i = 0; i < 10; ++i) draw(o_.width, o_.height, 0);
        glFinish();
        const auto start = SDL_GetTicksNS();
        for (int i = 0; i < o_.bench; ++i) {
            draw(o_.width, o_.height, float(i) / 60);
            canvas_.resolve();
        }
        glFinish();
        const auto& stats = shown().renderer->stats();
        std::cout << double(SDL_GetTicksNS() - start) / 1e6 / o_.bench << " ms a frame, " << stats.triangles
                  << " triangles, " << stats.instances << " objects, " << stats.draw_calls << " draw calls\n";
        return 0;
    }

    // The sky of this moment; with the light set by hand it stays.
    void look_up(float seconds) {
        if (by_hand_) return;
        const double now = std::chrono::duration<double>(std::chrono::system_clock::now().time_since_epoch()).count();
        if (o_.sky.fixed_hour && speed_ > 0) o_.sky.fixed_hour = std::fmod(*o_.sky.fixed_hour + seconds * speed_, 24.f);
        o_.sky.update(now, seconds);
        ro_city::light_by(o_.sky.sky(), frame_);
    }

    Shown& shown() { return o_.show_original && original_.renderer ? original_ : made_; }

    void settle() { // the person on the ground
        if (grid_)
            if (const auto height = grid_->height_at(person_[0], person_[2])) person_[1] = *height;
    }
    Vec3 feet() const {
        constexpr float u = ro_city::units_per_cell;
        return {person_[0] * u, person_[1] * u, person_[2] * u};
    }

    void draw(int width, int height, float time) {
        const float aspect = float(width) / float(height);
        frame_.time = time;
        const auto target = feet();
        if (o_.view == View::game) {
            const auto forward = direction(o_.yaw, o_.pitch);
            const Vec3 aim{target[0], target[1] + 5, target[2]};
            frame_.view = look({aim[0] - forward[0] * o_.distance, aim[1] - forward[1] * o_.distance,
                                aim[2] - forward[2] * o_.distance},
                               forward);
            frame_.projection = perspective(15, aspect, 10, std::max(5000.f, o_.distance * 3));
            frame_.shadow_center = target;
            frame_.shadow_radius = std::clamp(o_.distance * 0.6f, 120.f, 1200.f);
        } else if (o_.view == View::top) {
            const float half = o_.distance / 2;
            frame_.view = look({target[0], 4000, target[2]}, {0, -1, 0});
            frame_.projection = orthographic(half * aspect, half, 10, 5000);
            frame_.shadow_center = target;
            frame_.shadow_radius = half * std::max(aspect, 1.f) * 1.1f;
        } else {
            frame_.view = look(free_eye_, direction(o_.yaw, o_.pitch));
            frame_.projection = perspective(50, aspect, 1, 6000);
            const auto forward = direction(o_.yaw, 0);
            frame_.shadow_center = {free_eye_[0] + forward[0] * 250, target[1], free_eye_[2] + forward[2] * 250};
            frame_.shadow_radius = 400;
        }
        auto used = frame_;
        used.fade_targets[0] = {target[0], target[1] + 6, target[2]};
        used.fade = frame_.fade && o_.view == View::game && o_.person;
        canvas_.begin();
        glClearColor(used.fog_color[0], used.fog_color[1], used.fog_color[2], 1);
        glDepthMask(GL_TRUE);
        glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        auto& city = shown();
        city.renderer->draw(used);
        const auto clip = multiply(used.projection, used.view);
        if (o_.person) {
            add_person(target, used.view);
            overlay_->flush(clip, true);
        }
        city.renderer->draw_water(used);
        city.renderer->draw_weather(used);
        if (o_.grid && grid_) {
            add_grid(o_.view == View::top ? 400 : 45);
            overlay_->flush(clip, false);
        }
    }

    // As tall as a player's sprite: 90 pixels at 1/7 unit (world.hpp sprite_scale).
    void add_person(Vec3 feet, const Mat4& view) {
        const Vec3 right{view[0], view[4], view[8]}, up{view[1], view[5], view[9]};
        const auto at = [&](float x, float y) {
            return Vec3{feet[0] + right[0] * x + up[0] * y, feet[1] + right[1] * x + up[1] * y,
                        feet[2] + right[2] * x + up[2] * y};
        };
        const auto box = [&](float x0, float y0, float x1, float y1, std::array<float, 4> color) {
            overlay_->quad(at(x0, y0), at(x1, y0), at(x1, y1), at(x0, y1), color);
        };
        box(-1.7f, 0, -0.2f, 4.2f, {0.25f, 0.22f, 0.30f, 1});
        box(0.2f, 0, 1.7f, 4.2f, {0.25f, 0.22f, 0.30f, 1});
        box(-2.2f, 4.2f, 2.2f, 8.6f, {0.80f, 0.25f, 0.20f, 1});
        box(-3.1f, 4.6f, -2.2f, 8.4f, {0.95f, 0.80f, 0.68f, 1});
        box(2.2f, 4.6f, 3.1f, 8.4f, {0.95f, 0.80f, 0.68f, 1});
        box(-2.0f, 8.6f, 2.0f, 11.4f, {0.95f, 0.80f, 0.68f, 1});
        box(-2.3f, 10.6f, 2.3f, 12.9f, {0.75f, 0.30f, 0.40f, 1});
    }

    void add_grid(int reach) {
        const int cx = int(person_[0]), cy = int(person_[2]);
        constexpr float u = ro_city::units_per_cell, lift = 0.25f;
        for (int y = cy - reach; y <= cy + reach; ++y)
            for (int x = cx - reach; x <= cx + reach; ++x) {
                const auto* cell = grid_->at(x, y);
                if (!cell || !std::ranges::all_of(cell->heights, [](float h) { return std::isfinite(h); })) continue;
                const auto corner = [&](float dx, float dy, std::size_t k) {
                    return Vec3{(float(x) + dx) * u, cell->heights[k] * u + lift, (float(y) + dy) * u};
                };
                const std::array<float, 4> color =
                    cell->walkable ? std::array{0.1f, 0.9f, 0.3f, 0.28f} : std::array{0.95f, 0.15f, 0.1f, 0.32f};
                overlay_->quad(corner(0.06f, 0.06f, 0), corner(0.94f, 0.06f, 1), corner(0.94f, 0.94f, 3),
                               corner(0.06f, 0.94f, 2), color);
            }
    }

    void switch_view(View view) {
        if (view == View::free && o_.view != View::free) {
            const auto forward = direction(o_.yaw, 30);
            const auto target = feet();
            for (std::size_t k = 0; k < 3; ++k) free_eye_[k] = target[k] - forward[k] * 120;
            o_.pitch = 30;
        }
        if (view == View::top && o_.view != View::top) o_.distance = std::max(o_.distance, 900.f);
        if (view == View::game && o_.view != View::game) o_.distance = 400, o_.pitch = 50;
        o_.view = view;
    }

    void events() {
        SDL_Event event;
        while (SDL_PollEvent(&event)) {
            ImGui_ImplSDL3_ProcessEvent(&event);
            const auto& io = ImGui::GetIO();
            if (event.type == SDL_EVENT_QUIT) running_ = false;
            if (event.type == SDL_EVENT_MOUSE_WHEEL && !io.WantCaptureMouse)
                o_.distance = std::clamp(o_.distance * std::pow(0.88f, event.wheel.y), 60.f, 3600.f);
            if (event.type == SDL_EVENT_MOUSE_MOTION && !io.WantCaptureMouse && (event.motion.state & SDL_BUTTON_RMASK)) {
                o_.yaw = std::remainder(o_.yaw + event.motion.xrel * 0.25f, 360.f);
                const float lowest = o_.view == View::free ? -80.f : 10.f;
                o_.pitch = std::clamp(o_.pitch + event.motion.yrel * 0.2f, lowest, 88.f);
            }
            if (event.type == SDL_EVENT_KEY_DOWN && !event.key.repeat && !io.WantCaptureKeyboard) {
                if (event.key.key == SDLK_ESCAPE) running_ = false;
                if (event.key.key == SDLK_TAB && original_.renderer) o_.show_original = !o_.show_original;
                if (event.key.key == SDLK_1) switch_view(View::game);
                if (event.key.key == SDLK_2) switch_view(View::top);
                if (event.key.key == SDLK_3) switch_view(View::free);
                if (event.key.key == SDLK_G) o_.grid = !o_.grid;
                if (event.key.key == SDLK_F12) shot_requested_ = true;
            }
        }
    }

    void move(float seconds) {
        if (ImGui::GetIO().WantCaptureKeyboard) return;
        const auto* keys = SDL_GetKeyboardState(nullptr);
        float ahead = float(keys[SDL_SCANCODE_W] || keys[SDL_SCANCODE_UP]) -
                      float(keys[SDL_SCANCODE_S] || keys[SDL_SCANCODE_DOWN]);
        float aside = float(keys[SDL_SCANCODE_D] || keys[SDL_SCANCODE_RIGHT]) -
                      float(keys[SDL_SCANCODE_A] || keys[SDL_SCANCODE_LEFT]);
        const float fast = keys[SDL_SCANCODE_LSHIFT] ? 4.f : 1.f;
        if (o_.view == View::free) {
            const auto forward = direction(o_.yaw, o_.pitch), side = direction(o_.yaw + 90, 0);
            const float rise = float(keys[SDL_SCANCODE_E]) - float(keys[SDL_SCANCODE_Q]);
            for (std::size_t k = 0; k < 3; ++k)
                free_eye_[k] += (forward[k] * ahead + side[k] * aside + (k == 1 ? rise : 0)) * seconds * 80 * fast;
            return;
        }
        if (ahead == 0 && aside == 0) return;
        const auto forward = direction(o_.view == View::top ? 0 : o_.yaw, 0);
        const float length = std::sqrt(ahead * ahead + aside * aside);
        // 150 ms a cell is a player's usual speed; the top view moves with the zoom.
        const float step = seconds * fast / length * (o_.view == View::top ? o_.distance / 10 : 6.7f);
        const Vec3 to{person_[0] + (forward[0] * ahead + forward[2] * aside) * step, person_[1],
                      person_[2] + (forward[2] * ahead - forward[0] * aside) * step};
        const bool free_walk = !grid_ || through_walls_ || o_.view == View::top ||
                               !grid_->walkable(int(person_[0]), int(person_[2]));
        if (free_walk || grid_->walkable(int(to[0]), int(to[2]))) person_ = to;
        else if (grid_->walkable(int(to[0]), int(person_[2]))) person_[0] = to[0];
        else if (grid_->walkable(int(person_[0]), int(to[2]))) person_[2] = to[2];
        settle();
    }

    void start_gui() {
        ImGui::CreateContext();
        ImGui::GetIO().IniFilename = nullptr;
        ImGui_ImplSDL3_InitForOpenGL(window_, context_);
        ImGui_ImplOpenGL3_Init("#version 330 core");
        gui_ = true;
        const char* font = "C:/Windows/Fonts/msjh.ttc";
        if (fs::exists(font)) ImGui::GetIO().Fonts->AddFontFromFileTTF(font, 18);
    }

    void panel(float seconds) {
        ImGui_ImplOpenGL3_NewFrame();
        ImGui_ImplSDL3_NewFrame();
        ImGui::NewFrame();
        if (o_.ui) {
            ImGui::SetNextWindowPos({12, 12}, ImGuiCond_FirstUseEver);
            ImGui::Begin("城市檢視器", nullptr, ImGuiWindowFlags_AlwaysAutoResize);
            int view = int(o_.view);
            ImGui::RadioButton("遊戲鏡頭 (1)", &view, 0);
            ImGui::SameLine(), ImGui::RadioButton("俯瞰 (2)", &view, 1);
            ImGui::SameLine(), ImGui::RadioButton("自由 (3)", &view, 2);
            if (view != int(o_.view)) switch_view(View(view));
            if (original_.renderer) ImGui::Checkbox("顯示原版 (Tab)", &o_.show_original);
            if (grid_) {
                ImGui::Checkbox("行走格 (G)", &o_.grid);
                ImGui::SameLine(), ImGui::Checkbox("穿牆", &through_walls_);
            }
            ImGui::Checkbox("角色", &o_.person);
            ImGui::SameLine(), ImGui::Checkbox("擋住時半透明", &frame_.fade);
            ImGui::Text("位置 %.0f, %.0f   高 %.1f", person_[0], person_[2], person_[1]);
            ImGui::SeparatorText("時間和天氣");
            bool follows = !o_.sky.fixed_hour;
            float hour = o_.sky.sky().hour;
            if (ImGui::Checkbox("自動日夜", &follows)) o_.sky.fixed_hour = follows ? std::nullopt : std::optional(hour);
            ImGui::SameLine(), ImGui::Text("%02d:%02d", int(hour), int(hour * 60) % 60);
            if (!follows) {
                if (ImGui::SliderFloat("時刻", &hour, 0, 23.98f, "%.1f 時")) o_.sky.fixed_hour = hour;
                ImGui::SliderFloat("時間流動", &speed_, 0, 4, "每秒 %.1f 小時");
            }
            static const char* kinds[]{"晴", "多雲", "雨", "雪", "霧", "自動"};
            int kind = o_.sky.fixed_kind ? int(*o_.sky.fixed_kind) : 5;
            if (ImGui::Combo("天氣", &kind, kinds, 6))
                o_.sky.fixed_kind = kind == 5 ? std::nullopt : std::optional(ro_city::WeatherKind(kind));
            bool fine = o_.fine == 2;
            if (ImGui::Checkbox("加強反鋸齒（2 倍繪製）", &fine)) o_.fine = fine ? 2 : 1;
            ImGui::SeparatorText("光線");
            ImGui::Checkbox("手動調整", &by_hand_);
            ImGui::Checkbox("陰影", &frame_.shadows);
            ImGui::Checkbox("燈的陰影", &frame_.lamp_shadows);
            ImGui::SameLine(), ImGui::Checkbox("霧", &frame_.fog);
            ImGui::BeginDisabled(!by_hand_);
            bool turned = ImGui::SliderFloat("太陽方位", &sun_yaw_, -180, 180, "%.0f°");
            turned |= ImGui::SliderFloat("太陽高度", &sun_height_, 5, 89, "%.0f°");
            if (turned) {
                const auto d = direction(sun_yaw_, -sun_height_);
                frame_.sun_direction = d;
            }
            ImGui::SliderFloat("曝光", &frame_.exposure, 0.3f, 2.5f);
            ImGui::ColorEdit3("陽光", frame_.sun_color.data(), ImGuiColorEditFlags_Float | ImGuiColorEditFlags_HDR);
            ImGui::ColorEdit3("天空", frame_.sky_color.data(), ImGuiColorEditFlags_Float | ImGuiColorEditFlags_HDR);
            ImGui::EndDisabled();
            if (frame_.fog) ImGui::DragFloatRange2("霧距離", &frame_.fog_near, &frame_.fog_far, 5, 0, 5000);
            ImGui::SeparatorText("圖層");
            static const char* names[]{"地面", "建築", "植物", "水"};
            for (std::size_t i = 0; i < 4; ++i) {
                if (i) ImGui::SameLine();
                ImGui::Checkbox(names[i], &frame_.layers[i]);
            }
            ImGui::Separator();
            const auto& stats = shown().renderer->stats();
            ImGui::Text("%.1f ms   %zu 三角形   %zu 次繪製", seconds * 1000, stats.triangles, stats.draw_calls);
            ImGui::TextDisabled("右鍵轉鏡頭  滾輪縮放  WASD 走  Shift 加速  F12 截圖");
            if (!made_.error.empty()) ImGui::TextWrapped("重新載入失敗：%s", made_.error.c_str());
            if (!note_.empty()) ImGui::TextWrapped("%s", note_.c_str());
            ImGui::End();
        }
        ImGui::Render();
        ImGui_ImplOpenGL3_RenderDrawData(ImGui::GetDrawData());
    }

    Options o_;
    SDL_Window* window_ = nullptr;
    SDL_GLContext context_ = nullptr;
    std::unique_ptr<Overlay> overlay_;
    Canvas canvas_;
    Shown made_, original_;
    std::optional<ro_city::WalkGrid> grid_;
    ro_city::Frame frame_;
    Vec3 person_{}, free_eye_{};
    float sun_yaw_ = 137, sun_height_ = 49;
    float speed_ = 0; // hours a second
    bool by_hand_ = false;
    bool running_ = true, gui_ = false, through_walls_ = false, shot_requested_ = false;
    std::string note_;
};

} // namespace

int main(int argc, char** argv) {
    Options options;
    try {
        options = parse(argc, argv);
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n' << usage;
        return 2;
    }
    try {
        return Viewer(std::move(options)).run();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
