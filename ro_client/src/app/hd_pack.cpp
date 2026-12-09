#include "app/hd_pack.hpp"

#include <ro/texture.hpp>
#include <ro/texture_hd.hpp>

#include <algorithm>
#include <atomic>
#include <cctype>
#include <condition_variable>
#include <deque>
#include <exception>
#include <iostream>
#include <memory>
#include <mutex>
#include <set>
#include <thread>
#include <utility>

namespace hd_pack {
namespace {

std::string lower_name(const std::filesystem::path& path) {
    const auto text = path.filename().u8string();
    std::string out(text.begin(), text.end());
    std::ranges::transform(out, out.begin(), [](unsigned char c) { return char(std::tolower(c)); });
    return out;
}

struct Layer {
    std::unique_ptr<ro::Vfs> files;
    std::vector<std::string> names;
    bool on = false; // off until --hd-pack on or Client.hdTextures=true (user request 2026-12-09)
};

Layer& layer() {
    static Layer instance;
    return instance;
}

// Why an HD file was not used, printed once per path (also from worker threads).
void tell_once(const std::string& path, const char* why) {
    static std::mutex lock;
    static std::set<std::string> told;
    const std::scoped_lock guard(lock);
    if (told.insert(path).second) std::cerr << "HD pack: " << path << ": " << why << " (original used)\n";
}

} // namespace

std::vector<std::filesystem::path> order_base_grfs(std::vector<std::filesystem::path> grfs) {
    // Last mount wins: data0.grf first, data.grf last, others between.
    const auto rank = [](const std::filesystem::path& path) {
        const auto name = lower_name(path);
        return std::pair{name == "data0.grf" ? 0 : name == "data.grf" ? 2 : 1, name};
    };
    std::ranges::sort(grfs, {}, rank);
    return grfs;
}

std::vector<std::filesystem::path> order_packs(std::vector<std::filesystem::path> packs) {
    std::ranges::stable_sort(packs, {}, lower_name);
    return packs;
}

std::vector<std::filesystem::path> find_packs(const std::filesystem::path& directory) {
    std::vector<std::filesystem::path> packs;
    std::error_code error;
    for (const auto& entry : std::filesystem::directory_iterator(directory, error)) {
        if (entry.is_regular_file(error) && lower_name(entry.path()).ends_with(".grf")) packs.push_back(entry.path());
    }
    return order_packs(std::move(packs));
}

void mount(const std::vector<std::filesystem::path>& packs) {
    auto& l = layer();
    l.files.reset();
    l.names.clear();
    if (packs.empty()) return;
    auto files = std::make_unique<ro::Vfs>();
    for (const auto& pack : packs) {
        const auto text = pack.filename().u8string();
        std::string name(text.begin(), text.end());
        try {
            files->mount(ro::GrfArchive(pack));
        } catch (const std::exception& error) {
            // An optional layer: a damaged or half-copied pack in assets/hd
            // must not stop the client from starting (the switch is off by
            // default), so it is left out and the others are mounted.
            std::cerr << "HD pack " << name << " skipped: " << error.what() << '\n';
            continue;
        }
        l.names.push_back(std::move(name));
    }
    if (!l.names.empty()) l.files = std::move(files);
}

void set_enabled(bool on) { layer().on = on; }
bool enabled() { return layer().on; }
const std::vector<std::string>& packs() { return layer().names; }

const ro::Vfs* active() {
    const auto& l = layer();
    return l.on && l.files ? l.files.get() : nullptr;
}

std::optional<ro::TextureImage> read_texture(const ro::Vfs* layer, const std::string& path, unsigned max_side) {
    if (!layer) return std::nullopt;
    try {
        // Inside the try: GrfArchive::read throws on a damaged entry (bad
        // zlib stream, unknown flags), and prepare_textures calls this on
        // worker threads, where an escaping exception ends the process.
        const auto bytes = layer->read(path);
        if (!bytes) return std::nullopt;
        return ro::fit_texture(ro::read_map_texture(path, *bytes), max_side);
    } catch (const std::exception& error) {
        tell_once(path, error.what());
        return std::nullopt;
    }
}

std::size_t rgba_bytes(unsigned width, unsigned height, bool mipmapped) {
    std::size_t total = std::size_t(width) * height * 4;
    while (mipmapped && (width > 1 || height > 1)) {
        width = std::max(1u, width / 2);
        height = std::max(1u, height / 2);
        total += std::size_t(width) * height * 4;
    }
    return total;
}

std::size_t rgba_bytes(const Prepared& prepared) {
    if (prepared.levels.empty()) return 0;
    if (prepared.levels.size() == 1) return rgba_bytes(prepared.levels[0].width, prepared.levels[0].height, true);
    std::size_t total = 0;
    for (const auto& level : prepared.levels) total += rgba_bytes(level.width, level.height, false);
    return total;
}

float coverage_cutoff(int samples, float alpha_cut) { return samples > 1 ? coverage_centre : alpha_cut; }

namespace {
std::atomic<int> last_scene_samples{-1};
}
void set_scene_samples(int samples) { last_scene_samples = samples; }
int scene_samples() { return last_scene_samples; }

std::optional<Prepared> prepare_texture(const ro::Vfs* layer, const std::string& path, unsigned max_side,
                                        float cutoff) {
    auto image = read_texture(layer, path, max_side);
    if (!image) return std::nullopt;
    Prepared out;
    if (ro::has_transparency(*image)) out.levels = ro::build_mipmaps(std::move(*image), cutoff);
    else out.levels.push_back(std::move(*image));
    return out;
}

unsigned worker_threads() { return std::clamp(std::thread::hardware_concurrency(), 1u, 8u); }

namespace {
// run_parallel's guard: nothing leaves `work`.
std::optional<Prepared> guarded(const std::function<std::optional<Prepared>(const std::string&)>& work,
                                const std::string& path) {
    try {
        return work(path);
    } catch (const std::exception& error) {
        tell_once(path, error.what());
    } catch (...) {
        tell_once(path, "unknown error");
    }
    return std::nullopt;
}
} // namespace

void prepare_textures(const ro::Vfs* layer, const std::vector<std::string>& paths, unsigned max_side, float cutoff,
                      unsigned threads,
                      const std::function<void(const std::string&, std::optional<Prepared>)>& ready) {
    run_parallel(
        paths, threads, [&](const std::string& path) { return prepare_texture(layer, path, max_side, cutoff); },
        ready);
}

std::optional<Prepared> read_original(const ro::Vfs& files, const std::string& path) {
    try {
        const auto bytes = files.read(path);
        if (!bytes) return std::nullopt;
        Prepared out;
        out.levels.push_back(ro::read_map_texture(path, *bytes));
        return out;
    } catch (const std::exception& error) {
        static std::mutex lock;
        const std::scoped_lock guard(lock);
        std::cerr << "texture " << path << ": " << error.what() << " (HD copy kept)\n";
        return std::nullopt;
    }
}

std::vector<std::string> switch_paths(const std::unordered_map<std::string, Loaded>& loaded, bool to_pack) {
    std::vector<std::string> out;
    for (const auto& [path, source] : loaded)
        if (source.from_pack != to_pack) out.push_back(path);
    std::ranges::sort(out);
    return out;
}

void run_parallel(const std::vector<std::string>& paths, unsigned threads,
                  const std::function<std::optional<Prepared>(const std::string&)>& work,
                  const std::function<void(const std::string&, std::optional<Prepared>)>& ready) {
    if (threads <= 1 || paths.size() <= 1) {
        for (const auto& path : paths) ready(path, guarded(work, path));
        return;
    }
    threads = unsigned(std::min<std::size_t>(threads, paths.size()));
    const std::size_t max_waiting = std::size_t(threads) * 2;
    std::mutex lock;
    std::condition_variable changed;
    std::deque<std::pair<std::size_t, std::optional<Prepared>>> finished;
    std::size_t next = 0;
    bool stop = false;
    // Workers stop early if `ready` throws: `stopper` is destroyed first,
    // then the jthreads join.
    struct Stop {
        std::mutex& lock;
        std::condition_variable& changed;
        bool& stop;
        ~Stop() {
            {
                const std::scoped_lock guard(lock);
                stop = true;
            }
            changed.notify_all();
        }
    };
    std::vector<std::jthread> workers;
    const Stop stopper{lock, changed, stop};
    {
        for (unsigned t = 0; t < threads; ++t) {
            workers.emplace_back([&] {
                while (true) {
                    std::size_t index = 0;
                    {
                        std::unique_lock guard(lock);
                        changed.wait(guard, [&] { return stop || finished.size() < max_waiting; });
                        if (stop || next >= paths.size()) return;
                        index = next++;
                    }
                    // Nothing may leave a worker (std::terminate): a failure
                    // here (e.g. bad_alloc building the mipmaps) counts as
                    // nothing for the path, as an undecodable file does
                    // (guarded).
                    std::optional<Prepared> result = guarded(work, paths[index]);
                    {
                        const std::scoped_lock guard(lock);
                        finished.emplace_back(index, std::move(result));
                    }
                    changed.notify_all();
                }
            });
        }
        for (std::size_t received = 0; received < paths.size(); ++received) {
            std::pair<std::size_t, std::optional<Prepared>> item;
            {
                std::unique_lock guard(lock);
                changed.wait(guard, [&] { return !finished.empty(); });
                item = std::move(finished.front());
                finished.pop_front();
            }
            changed.notify_all();
            ready(paths[item.first], std::move(item.second));
        }
    }
}

} // namespace hd_pack
