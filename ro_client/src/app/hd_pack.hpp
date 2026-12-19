#pragma once

// HD texture packs (docs/3-features/31-render/313-hd-texture-pack.md). Upscaled map and
// model textures sit in their own GRFs in assets/hd/ (beside assets/twro/,
// both Git-ignored local data). They are mounted as a layer above every
// other source ("last mount wins", like data.grf over data0.grf) that only
// the map textures read: MapRenderer::texture() and MapWater::texture().
// Interface pictures, sprites and the rest never see the pack, so a WebP in
// it cannot reach a reader that only knows BMP. The layer is switched with
// --hd-pack on|off, Client.hdTextures in the preferences and the settings
// window, and is off unless one of those turns it on. A map takes the layer
// when it is loaded; a switch while it is shown reads its textures again
// from the new source (MapRenderer::switch_hd_layer, user request
// 2026-12-09), without loading the map again.

#include <ro/grf.hpp>
#include <ro/texture.hpp>

#include <cstddef>
#include <filesystem>
#include <functional>
#include <optional>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace hd_pack {

// Where the packs are looked for under each base folder (client_options discover()).
inline constexpr std::string_view folder = "assets/hd";

// assets/twro mount order: data0.grf first, data.grf last, the others
// between by name (the order discover() always used). Pure, for tests.
[[nodiscard]] std::vector<std::filesystem::path> order_base_grfs(std::vector<std::filesystem::path> grfs);
// HD packs by file name (case-insensitive), so a later name wins over an
// earlier one: hd_prontera.grf < hd_prontera_fix.grf. Pure, for tests.
[[nodiscard]] std::vector<std::filesystem::path> order_packs(std::vector<std::filesystem::path> packs);
// The *.grf files in `directory`, ordered by order_packs (none when it is missing).
[[nodiscard]] std::vector<std::filesystem::path> find_packs(const std::filesystem::path& directory);

// The process-wide layer. mount() once before the first map; later calls replace it.
// A pack GrfArchive cannot open is skipped with a message, not thrown.
void mount(const std::vector<std::filesystem::path>& packs);
void set_enabled(bool on);
[[nodiscard]] bool enabled();
// The file names that were mounted.
[[nodiscard]] const std::vector<std::string>& packs();
// The layer to read map textures from first, or null when switched off or
// nothing is mounted.
[[nodiscard]] const ro::Vfs* active();

// `path` from `layer` (active() as a renderer took it), decoded with
// ro::read_map_texture (WebP or the original BMP / TGA) and halved until it
// fits `max_side` (GL_MAX_TEXTURE_SIZE). Nothing when `layer` is null, the
// path is not in it, or it does not decode; the reason for the last is
// printed once per path, and the caller reads the map's own file instead.
[[nodiscard]] std::optional<ro::TextureImage> read_texture(const ro::Vfs* layer, const std::string& path,
                                                           unsigned max_side);

// The alpha the map shader's alpha to coverage centres on (map_renderer.cpp
// fragment_body: (a - 0.5) / fwidth(a) + 0.5).
inline constexpr float coverage_centre = 0.5f;
// The alpha at which a model texel stops being drawn, so the cutoff whose
// coverage the HD mipmaps keep (ro::build_mipmaps). With MSAA (`samples`
// > 1, GL_SAMPLES of the window, fixed at startup in client_run.cpp) alpha
// to coverage centres the edge on coverage_centre. Without it the
// coverage step does nothing and blending is off for models
// (MapRenderer::draw), so every texel the shader keeps (alpha >=
// `alpha_cut`, its u_alpha_cut) is drawn solid: the cutoff is alpha_cut.
[[nodiscard]] float coverage_cutoff(int samples, float alpha_cut);
// GL_SAMPLES of the framebuffer the scene was last drawn to (the window, or
// the post-process buffer), set every frame by ClientApp::render_map; -1
// before the first frame.
void set_scene_samples(int samples);
[[nodiscard]] int scene_samples();

// An HD texture ready to upload. One level: the GL thread makes the
// mipmaps (glGenerateMipmap). More: the whole chain, built on the CPU with
// the alpha coverage kept (textures with transparency).
struct Prepared {
    std::vector<ro::TextureImage> levels;
};
// Bytes an RGBA8 texture of w x h takes in video memory, with its mipmap
// chain (every level halved, rounded down, at least 1) when `mipmapped`.
// For the load log: the GL driver commits about as much private memory as
// this for its own copy (314-hd-texture-pack-report.md "修正紀錄" item 4), so it
// explains most of the process memory a map with the pack adds.
[[nodiscard]] std::size_t rgba_bytes(unsigned width, unsigned height, bool mipmapped);
// The same for a Prepared texture: its levels, or one level plus the chain
// glGenerateMipmap makes.
[[nodiscard]] std::size_t rgba_bytes(const Prepared& prepared);
// read_texture, then the mipmaps for a texture with transparency.
// `cutoff`: coverage_cutoff() for the window.
[[nodiscard]] std::optional<Prepared> prepare_texture(const ro::Vfs* layer, const std::string& path, unsigned max_side,
                                                      float cutoff);

// prepare_texture for every path on `threads` worker threads (1 or less:
// all on the calling thread). `ready` runs on the calling thread once per
// path, in the order they finish, with nothing for a path read_texture
// gives nothing for; uploads stay there (OpenGL). At most 2 x threads
// results wait at a time, so memory stays bounded while the caller uploads.
// `layer` must be fully mounted (ro::Vfs reads are thread-safe then).
void prepare_textures(const ro::Vfs* layer, const std::vector<std::string>& paths, unsigned max_side, float cutoff,
                      unsigned threads,
                      const std::function<void(const std::string&, std::optional<Prepared>)>& ready);
// `work` for every path on `threads` worker threads (1 or less: all on the
// calling thread), `ready` on the calling thread as prepare_textures
// describes. An exception from `work` is caught (also on the calling
// thread) and counts as nothing for that path: nothing may leave a worker
// thread (std::terminate; 313-hd-texture-pack.md review fixes).
void run_parallel(const std::vector<std::string>& paths, unsigned threads,
                  const std::function<std::optional<Prepared>(const std::string&)>& work,
                  const std::function<void(const std::string&, std::optional<Prepared>)>& ready);
// `path` from the map's own files as MapRenderer::texture() reads it
// without the pack (ro::read_map_texture, not fitted, one level: the GL
// thread makes the mipmaps). Nothing when it is missing or does not
// decode; the reason for the latter is printed.
[[nodiscard]] std::optional<Prepared> read_original(const ro::Vfs& files, const std::string& path);

// Where a texture a map read from a file came from (MapRenderer keeps one
// per path; textures made in memory have none).
struct Loaded {
    bool from_pack = false;
    std::size_t bytes = 0; // rgba_bytes of what was uploaded
};
// The paths to read again when a shown map switches to the pack
// (`to_pack`: every texture read from the map's own files, the pack may
// have it) or back to the originals (every texture taken from the pack),
// sorted so the order does not depend on the hash map. Pure, for tests.
[[nodiscard]] std::vector<std::string> switch_paths(const std::unordered_map<std::string, Loaded>& loaded,
                                                    bool to_pack);
// Points every batch's `texture` at its replacement in `swapped` (old id ->
// new id). One pass over the batches: an old id that was deleted during the
// switch can come back from glGenTextures as another path's new id, so a
// replaced id must not be looked up again. Pure, for tests.
template<class Batches, class Id>
void remap_textures(Batches& batches, const std::unordered_map<Id, Id>& swapped) {
    for (auto& batch : batches) {
        if (const auto found = swapped.find(batch.texture); found != swapped.end()) batch.texture = found->second;
    }
}

// Worker count for prepare_textures: the hardware threads, at most 8.
// Prontera's load (218 HD textures, 24-thread CPU) took 8.2 / 5.2 / 4.1 /
// 3.7 / 3.6 / 3.6 s with 1 / 2 / 4 / 8 / 16 / 24 workers
// (313-hd-texture-pack.md "step 3 fixes").
[[nodiscard]] unsigned worker_threads();

} // namespace hd_pack
