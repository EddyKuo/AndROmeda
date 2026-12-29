// What the client holds: for finding leaks (docs/2-dev/21-client/214-mcp-control.md section 3.3).
// The control command "resources" and --resource-log FILE both give resource_usage().
#include "app/client_app.hpp"
#include "app/process_usage.hpp"
#include "render/gl_census.hpp"
#include "render/image_textures.hpp"
#include "ui/window_stack.hpp"

#include <iostream>
#include <limits>

namespace client {

using control::Json;

namespace {

std::size_t bytes(const ro::TextureImage& image) { return image.pixels.size() * sizeof image.pixels[0]; }
std::size_t bytes(const ro::RasterImage& image) { return bytes(image.image); }

template <typename Pictures>
Json pictures(const Pictures& all) {
    std::size_t sum = 0;
    for (const auto& [key, image] : all) sum += bytes(image);
    return Json(Json::Object{{"count", double(all.size())}, {"bytes", double(sum)}});
}

Json pool(const gl_census::Pool& of) { return Json(Json::Object{{"count", double(of.count)}, {"bytes", double(of.bytes)}}); }

} // namespace

Json ClientApp::resource_usage() {
    const auto process = process_usage();
    const auto gl = gl_census::take([](const char* name) { return reinterpret_cast<void*>(SDL_GL_GetProcAddress(name)); });
    Json out;
    out.set("t_ms", double(SDL_GetTicks())).set("frame", double(frame_count)).set("map", world.name);
    out.set("process", Json(Json::Object{{"private_bytes", double(process.private_bytes)},
                                         {"working_set", double(process.working_set)},
                                         {"gpu_bytes", double(process.gpu_bytes)},
                                         {"handles", double(process.handles)},
                                         {"gdi", double(process.gdi_objects)},
                                         {"user", double(process.user_objects)},
                                         {"threads", double(process.threads)}}));
    out.set("gl", Json(Json::Object{{"textures", pool(gl.textures)},
                                    {"buffers", pool(gl.buffers)},
                                    {"renderbuffers", pool(gl.renderbuffers)},
                                    {"vertex_arrays", double(gl.vertex_arrays)},
                                    {"framebuffers", double(gl.framebuffers)},
                                    {"programs", double(gl.programs)},
                                    {"shaders", double(gl.shaders)},
                                    {"queries", double(gl.queries)},
                                    {"took_ms", gl.took_ms}}));
    std::size_t effect_frames = 0, effect_bytes = 0;
    effect_art.each([&](const EffectArt& art) {
        for (const auto* frames : {&art.frames, &art.plain_frames}) {
            effect_frames += frames->size();
            for (const auto& [key, image] : *frames) effect_bytes += bytes(image);
        }
    });
    out.set("caches", Json(Json::Object{{"item_icons", pictures(icons)},
                                        {"skill_icons", pictures(skill_icons)},
                                        {"names", Json(Json::Object{{"count", double(name_images.size())}, {"bytes", double(name_images.weight())}})},
                                        {"doll_pictures", Json(Json::Object{{"count", double(doll_pictures.size())}, {"bytes", double(doll_pictures.bytes())}})},
                                        {"image_textures", Json(Json::Object{{"count", double(image_textures().size())}, {"bytes", double(image_textures().bytes())}})},
                                        {"emotions", pictures(emotion_frames)},
                                        {"status_icons", pictures(status_pictures)},
                                        {"effect_frames", Json(Json::Object{{"count", double(effect_frames)}, {"bytes", double(effect_bytes)}})},
                                        {"effect_sprites", double(effect_art.size())},
                                        {"str_files", double(str_files.size())},
                                        {"heads", double(head_art.size())},
                                        {"body_sounds", double(body_sounds.size())},
                                        {"actor_sprites", double(actor_sprites.size())},
                                        {"item_sprites", double(item_sprites.size())},
                                        {"sounds", Json(Json::Object{{"count", double(audio.clip_count())}, {"bytes", double(audio.clip_bytes())}})},
                                        {"actors", double(online ? online->actors().size() : 0)},
                                        {"events", double(control_log.last_seq())}}));
    return out;
}

void ClientApp::log_resources() {
    if (options.resource_log.empty()) return;
    const auto now = SDL_GetTicks();
    if (now < resource_log_next) return;
    resource_log_next = now + 10000; // every ten seconds
    if (!resource_log.is_open()) {
        resource_log.open(std::filesystem::path(std::u8string(options.resource_log.begin(), options.resource_log.end())), std::ios::app);
        if (!resource_log) {
            std::cerr << "--resource-log: cannot write " << options.resource_log << '\n';
            resource_log_next = std::numeric_limits<std::uint64_t>::max();
            return;
        }
    }
    resource_log << resource_usage().dump() << std::endl;
}

} // namespace client
