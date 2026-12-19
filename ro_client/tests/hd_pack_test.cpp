// HD texture packs (app/hd_pack.hpp): mount order, pack discovery, the layer
// switch and the fallback when an HD file cannot be read.
#include "app/hd_pack.hpp"

#include <ro/grf_writer.hpp>
#include <ro/texture_hd.hpp>

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <stdexcept>
#include <string>
#include <unordered_map>
#include <vector>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

using Paths = std::vector<std::filesystem::path>;

std::vector<std::string> names(const Paths& paths) {
    std::vector<std::string> out;
    for (const auto& p : paths) out.push_back(p.filename().string());
    return out;
}

void order() {
    // assets/twro: data0 first, data last, the rest between by name (any case).
    const auto base = hd_pack::order_base_grfs({"x/data.grf", "x/rdata.grf", "x/Data0.GRF", "x/event.grf"});
    require(names(base) == std::vector<std::string>{"Data0.GRF", "event.grf", "rdata.grf", "data.grf"},
            "base GRF order");
    // HD packs by name, case-insensitive; a later name wins.
    const auto packs = hd_pack::order_packs({"hd/hd_z.grf", "hd/HD_prontera.grf", "hd/hd_prontera_fix.grf", "hd/a.grf"});
    require(names(packs) == std::vector<std::string>{"a.grf", "HD_prontera.grf", "hd_prontera_fix.grf", "hd_z.grf"},
            "HD pack order");
}

std::vector<std::byte> text(const std::string& value) {
    std::vector<std::byte> out;
    for (char c : value) out.push_back(std::byte(c));
    return out;
}

// A 1 x 1 24-bit BMP of the given colour.
std::vector<std::byte> bmp(std::uint8_t r, std::uint8_t g, std::uint8_t b) {
    std::vector<std::byte> out(58);
    const auto put = [&](std::size_t at, unsigned value, int size) {
        for (int i = 0; i < size; ++i) out[at + i] = std::byte((value >> (8 * i)) & 255);
    };
    out[0] = std::byte{'B'}; out[1] = std::byte{'M'};
    put(2, 58, 4); put(10, 54, 4); put(14, 40, 4); put(18, 1, 4); put(22, 1, 4); put(26, 1, 2); put(28, 24, 2);
    out[54] = std::byte(b); out[55] = std::byte(g); out[56] = std::byte(r);
    return out;
}

// A 4 x 4 24-bit BMP, magenta (keyed transparent by read_bmp) where `cut` is set.
std::vector<std::byte> bmp4(unsigned cut_mask) {
    std::vector<std::byte> out(54 + 4 * 4 * 3);
    const auto put = [&](std::size_t at, unsigned value, int size) {
        for (int i = 0; i < size; ++i) out[at + i] = std::byte((value >> (8 * i)) & 255);
    };
    out[0] = std::byte{'B'}; out[1] = std::byte{'M'};
    put(2, unsigned(out.size()), 4); put(10, 54, 4); put(14, 40, 4); put(18, 4, 4); put(22, 4, 4); put(26, 1, 2);
    put(28, 24, 2);
    for (unsigned i = 0; i < 16; ++i) {
        const bool cut = (cut_mask >> i) & 1;
        out[54 + i * 3] = std::byte(cut ? 255 : 20);
        out[55 + i * 3] = std::byte(cut ? 0 : 90);
        out[56 + i * 3] = std::byte(cut ? 255 : 40);
    }
    return out;
}

// prepare_textures: the same results on worker threads as on the caller's,
// every path reported once, mipmaps built only for cut-out textures.
void prepare(const std::filesystem::path& dir) {
    std::filesystem::create_directories(dir);
    std::vector<std::string> paths;
    {
        ro::GrfWriter writer(dir / "hd_prepare.grf");
        for (unsigned i = 0; i < 24; ++i) {
            const auto name = "data\\texture\\t" + std::to_string(i) + ".bmp";
            writer.add(name, i % 3 ? bmp4(i % 3 == 1 ? 0x0F0Fu : 0u) : text("broken"));
            paths.push_back("data/texture/t" + std::to_string(i) + ".bmp");
        }
        writer.finish();
    }
    paths.push_back("data/texture/missing.bmp");
    hd_pack::mount({dir / "hd_prepare.grf"});
    hd_pack::set_enabled(true);
    const auto* on = hd_pack::active();
    using Result = std::vector<std::pair<std::string, std::optional<hd_pack::Prepared>>>;
    const auto run = [&](unsigned threads) {
        Result out;
        hd_pack::prepare_textures(on, paths, 0, hd_pack::coverage_centre, threads, [&](const std::string& path, auto prepared) {
            out.emplace_back(path, std::move(prepared));
        });
        std::ranges::sort(out, {}, [](const auto& item) { return item.first; });
        return out;
    };
    const auto serial = run(1), parallel = run(8);
    require(serial.size() == paths.size() && parallel.size() == paths.size(), "every path reported once");
    for (std::size_t i = 0; i < serial.size(); ++i) {
        const auto& [path, a] = serial[i];
        const auto& b = parallel[i].second;
        require(path == parallel[i].first && a.has_value() == b.has_value(), "same paths, same found");
        if (!a) continue;
        require(a->levels.size() == b->levels.size(), "same levels");
        for (std::size_t level = 0; level < a->levels.size(); ++level)
            require(a->levels[level].pixels == b->levels[level].pixels, "same pixels");
    }
    std::size_t found = 0, chains = 0;
    for (const auto& [path, prepared] : parallel) {
        if (!prepared) continue;
        ++found;
        if (prepared->levels.size() > 1) {
            ++chains;
            require(prepared->levels.size() == 3 && prepared->levels[2].width == 1, "4 x 4 chain: 4, 2, 1");
            require(std::ranges::count(prepared->levels[0].pixels, ro::Rgba{0, 0, 0, 0}) == 8, "keyed texels");
        }
    }
    require(found == 16 && chains == 8, "16 decoded (8 broken, 1 missing), 8 with cut-outs get a chain");
    // `ready` throwing: the workers stop and the exception reaches the caller.
    bool thrown = false;
    try {
        hd_pack::prepare_textures(on, paths, 0, hd_pack::coverage_centre, 4, [](const std::string&, auto) { throw std::runtime_error("stop"); });
    } catch (const std::runtime_error&) {
        thrown = true;
    }
    require(thrown, "an exception from ready propagates");
    hd_pack::mount({});
}

void layer(const std::filesystem::path& dir) {
    std::filesystem::create_directories(dir);
    {
        ro::GrfWriter writer(dir / "hd_a.grf");
        writer.add("data\\texture\\a.bmp", bmp(10, 20, 30));
        writer.add("data\\texture\\broken.bmp", text("not an image"));
        writer.finish();
    }
    {
        ro::GrfWriter writer(dir / "hd_b.grf");
        writer.add("data\\texture\\a.bmp", bmp(40, 50, 60)); // wins over hd_a.grf
        writer.finish();
    }
    std::filesystem::create_directories(dir / "sub.grf"); // a folder, not a pack
    const auto found = hd_pack::find_packs(dir);
    require(names(found) == std::vector<std::string>{"hd_a.grf", "hd_b.grf"}, "find_packs: only *.grf files, by name");
    require(hd_pack::find_packs(dir / "missing").empty(), "find_packs: missing folder");

    require(hd_pack::active() == nullptr, "nothing mounted: no layer");
    hd_pack::mount(found);
    require(hd_pack::packs() == std::vector<std::string>{"hd_a.grf", "hd_b.grf"}, "mounted names");
    hd_pack::set_enabled(true);
    const auto* on = hd_pack::active();
    require(on != nullptr, "mounted and on: a layer");
    const auto a = hd_pack::read_texture(on, "data/texture/a.bmp", 0);
    require(a && a->pixels[0] == ro::Rgba{40, 50, 60, 255}, "the later pack wins");
    require(!hd_pack::read_texture(on, "data/texture/other.bmp", 0), "not in the pack: the caller reads its own");
    require(!hd_pack::read_texture(on, "data/texture/broken.bmp", 0), "undecodable: the caller reads its own");
    require(!hd_pack::read_texture(nullptr, "data/texture/a.bmp", 0), "no layer");
    hd_pack::set_enabled(false);
    require(hd_pack::active() == nullptr && !hd_pack::enabled(), "switched off");
    hd_pack::set_enabled(true);
    hd_pack::mount({});
    require(hd_pack::active() == nullptr && hd_pack::packs().empty(), "mount({}) clears the layer");
}

// Damaged packs: a file that is no GRF is skipped by mount() (the others
// still mount), and an entry whose zlib stream is broken (GrfArchive::read
// throws) is "not usable" for read_texture and prepare_textures, on the
// caller's thread and on workers, instead of an exception (std::terminate
// on a worker).
void damaged(const std::filesystem::path& dir) {
    std::filesystem::create_directories(dir);
    {
        std::ofstream junk(dir / "hd_0junk.grf", std::ios::binary);
        junk << "not a GRF archive at all, just text that is long enough";
    }
    std::vector<std::string> paths;
    {
        ro::GrfWriter writer(dir / "hd_1damaged.grf");
        for (unsigned i = 0; i < 8; ++i) {
            writer.add("data\\texture\\d" + std::to_string(i) + ".bmp", bmp4(0x0F0Fu));
            paths.push_back("data/texture/d" + std::to_string(i) + ".bmp");
        }
        writer.finish();
    }
    {
        // The first entry's data starts right after the 46-byte header: break its zlib header.
        std::fstream file(dir / "hd_1damaged.grf", std::ios::binary | std::ios::in | std::ios::out);
        file.seekp(46);
        file.put(char(0xff));
        file.put(char(0xff));
        require(bool(file), "damage the first entry");
    }
    hd_pack::mount({dir / "hd_0junk.grf", dir / "hd_1damaged.grf", dir / "missing.grf"});
    require(hd_pack::packs() == std::vector<std::string>{"hd_1damaged.grf"}, "broken and missing packs skipped");
    hd_pack::set_enabled(true);
    const auto* on = hd_pack::active();
    require(on != nullptr, "the good pack is mounted");
    bool threw = false;
    try {
        (void)on->read(paths[0]);
    } catch (const std::exception&) {
        threw = true;
    }
    require(threw, "the damaged entry makes GrfArchive::read throw");
    require(!hd_pack::read_texture(on, paths[0], 0), "damaged entry: the caller reads its own");
    require(hd_pack::read_texture(on, paths[1], 0).has_value(), "the next entry still reads");
    for (const unsigned threads : {1u, 4u}) {
        std::size_t found = 0, reported = 0;
        hd_pack::prepare_textures(on, paths, 0, hd_pack::coverage_centre, threads,
                                  [&](const std::string&, std::optional<hd_pack::Prepared> prepared) {
                                      ++reported;
                                      found += prepared.has_value();
                                  });
        require(reported == paths.size() && found == paths.size() - 1, "damaged entry skipped, the rest prepared");
    }
    hd_pack::mount({dir / "hd_0junk.grf"});
    require(hd_pack::packs().empty() && hd_pack::active() == nullptr, "only broken packs: no layer");
    hd_pack::mount({});
}

// rgba_bytes: 4 B a texel, each mip level halved (rounded down, at least 1).
void bytes() {
    require(hd_pack::rgba_bytes(4, 4, false) == 64, "4x4 without mipmaps");
    require(hd_pack::rgba_bytes(4, 4, true) == (16 + 4 + 1) * 4, "4x4 chain");
    require(hd_pack::rgba_bytes(8, 2, true) == (16 + 4 + 2 + 1) * 4, "8x2 chain: 8x2 4x1 2x1 1x1");
    require(hd_pack::rgba_bytes(1024, 1024, true) == 5592404, "1024 square chain (about 4/3 of 4 MiB)");
    hd_pack::Prepared one;
    one.levels.push_back({4, 4, std::vector<ro::Rgba>(16)});
    require(hd_pack::rgba_bytes(one) == (16 + 4 + 1) * 4, "one level: glGenerateMipmap chain counted");
    hd_pack::Prepared chain;
    chain.levels.push_back({4, 4, std::vector<ro::Rgba>(16)});
    chain.levels.push_back({2, 2, std::vector<ro::Rgba>(4)});
    require(hd_pack::rgba_bytes(chain) == (16 + 4) * 4, "a built chain: its own levels only");
    require(hd_pack::rgba_bytes(hd_pack::Prepared{}) == 0, "nothing");
}

// coverage_cutoff: 0.5 (the alpha to coverage centre) with MSAA, else the
// shader's alpha cut; a chain built for one cutoff keeps that cutoff's
// coverage, and the MSAA chain drawn without MSAA is too thick.
void cutoff() {
    require(hd_pack::coverage_cutoff(4, 0.1f) == 0.5f, "4x MSAA: the coverage centre");
    require(hd_pack::coverage_cutoff(2, 0.1f) == 0.5f, "2x MSAA: the coverage centre");
    require(hd_pack::coverage_cutoff(1, 0.1f) == 0.1f, "1 sample: the alpha cut");
    require(hd_pack::coverage_cutoff(0, 0.1f) == 0.1f, "no MSAA: the alpha cut");
    // Leaves and fence wires: 128 x 128 texels, a pseudo-random fifth solid
    // (255), a tenth at 96, a seventh at 40, the rest clear.
    ro::TextureImage fence{128, 128, std::vector<ro::Rgba>(128 * 128, ro::Rgba{0, 0, 0, 0})};
    std::uint32_t seed = 12345;
    for (auto& p : fence.pixels) {
        seed = seed * 1664525u + 1013904223u;
        const unsigned r = (seed >> 8) % 70; // 14 solid, 7 at 96, 10 at 40 of 70
        p = {90, 60, 30, std::uint8_t(r < 14 ? 255 : r < 21 ? 96 : r < 31 ? 40 : 0)};
    }
    const auto at = [](const std::vector<ro::TextureImage>& chain, std::size_t level, float cut) {
        return ro::alpha_coverage(chain[level], cut);
    };
    for (const float cut : {0.5f, 0.1f}) {
        const auto chain = ro::build_mipmaps(fence, cut);
        const float top = at(chain, 0, cut);
        for (std::size_t level = 1; level <= 4; ++level) // down to 8 x 8
            require(at(chain, level, cut) >= top - 0.03f, "each level keeps its own cutoff's coverage");
    }
    const auto msaa = ro::build_mipmaps(fence, 0.5f), plain = ro::build_mipmaps(fence, 0.1f);
    require(at(plain, 0, 0.1f) > at(msaa, 0, 0.5f), "level 0: more texels pass at 0.1 than at 0.5");
    // The 0.5 chain scales alpha up where the posts' coverage at 0.5 drops;
    // without MSAA (cut 0.1) that fattens them past what level 0 shows.
    bool fatter = false;
    for (std::size_t level = 1; level <= 4; ++level) {
        require(at(plain, level, 0.1f) <= at(msaa, level, 0.1f), "the 0.1 chain is never thicker at 0.1");
        fatter = fatter || at(msaa, level, 0.1f) > at(plain, level, 0.1f);
    }
    require(fatter, "the 0.5 chain is thicker at 0.1 on some level");
}

} // namespace

// A switch while a map is shown (MapRenderer::switch_hd_layer): which
// paths are read again, the one-pass id remap, the worker guard and the
// original reader.
void switching(const std::filesystem::path& dir) {
    std::unordered_map<std::string, hd_pack::Loaded> loaded{
        {"c", {false, 4}}, {"a", {true, 8}}, {"b", {false, 4}}};
    require(hd_pack::switch_paths(loaded, true) == std::vector<std::string>{"b", "c"}, "on: the originals, sorted");
    require(hd_pack::switch_paths(loaded, false) == std::vector<std::string>{"a"}, "off: the pack ones");
    require(hd_pack::switch_paths({}, true).empty(), "nothing loaded, nothing to read");

    // Id 1 was deleted and came back as b's new id: a's batches go to 5,
    // b's (old 2) to 1, and the 1 just written is not looked up again.
    struct Batch {
        unsigned texture;
    };
    std::vector<Batch> batches{{1}, {2}, {3}, {1}};
    hd_pack::remap_textures(batches, std::unordered_map<unsigned, unsigned>{{1u, 5u}, {2u, 1u}});
    require(batches[0].texture == 5 && batches[1].texture == 1 && batches[2].texture == 3 && batches[3].texture == 5,
            "one-pass remap");

    // A throwing work item (std::exception or anything else) counts as
    // nothing for that path; the others arrive, each once.
    std::vector<std::string> paths;
    for (int i = 0; i < 20; ++i) paths.push_back("p" + std::to_string(i));
    for (const unsigned threads : {1u, 4u}) {
        std::vector<std::string> got, empty;
        hd_pack::run_parallel(
            paths, threads,
            [](const std::string& path) -> std::optional<hd_pack::Prepared> {
                if (path == "p3") throw std::runtime_error("bad");
                if (path == "p7") throw 7;
                if (path == "p9") return std::nullopt;
                hd_pack::Prepared out;
                out.levels.push_back({1, 1, {ro::Rgba{1, 2, 3, 255}}});
                return out;
            },
            [&](const std::string& path, std::optional<hd_pack::Prepared> prepared) {
                (prepared ? got : empty).push_back(path);
            });
        std::ranges::sort(empty);
        require(got.size() == 17 && empty == std::vector<std::string>{"p3", "p7", "p9"}, "guarded work");
    }

    // read_original: one level, not fitted; missing or broken: nothing.
    std::filesystem::create_directories(dir);
    {
        ro::GrfWriter writer(dir / "base.grf");
        writer.add("data\\texture\\good.bmp", bmp(10, 20, 30));
        writer.add("data\\texture\\broken.bmp", text("broken"));
        writer.finish();
    }
    ro::Vfs files;
    files.mount(ro::GrfArchive(dir / "base.grf"));
    const auto good = hd_pack::read_original(files, "data/texture/good.bmp");
    require(good && good->levels.size() == 1 && good->levels[0].width == 1 &&
                good->levels[0].pixels[0] == ro::Rgba{10, 20, 30, 255},
            "original read");
    require(!hd_pack::read_original(files, "data/texture/broken.bmp"), "broken original: nothing");
    require(!hd_pack::read_original(files, "data/texture/none.bmp"), "missing original: nothing");
}

int main() {
    // A name of its own per run: GrfWriter refuses an existing output, so a
    // folder left by an earlier run that crashed must not be reused.
    const auto dir = std::filesystem::temp_directory_path() /
                     ("ro_hd_pack_test_" + std::to_string(std::chrono::steady_clock::now().time_since_epoch().count()));
    int code = 0;
    try {
        order();
        bytes();
        cutoff();
        layer(dir);
        prepare(dir / "prepare");
        damaged(dir / "damaged");
        switching(dir / "switching");
        std::cout << "hd_pack checks passed\n";
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        code = 1;
    }
    std::error_code ignored;
    std::filesystem::remove_all(dir, ignored);
    return code;
}
