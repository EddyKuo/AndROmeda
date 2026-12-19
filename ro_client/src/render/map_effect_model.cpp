// RSM effect models (rsm_effects.cpp), drawn like roBrowserLegacy
// src/Renderer/Effects/RsmEffect.js / RsmEffect.fs: the light there is an
// ambient of PI times opacity 1 with no diffuse, clamped to 1, so the texture
// shows unlit; texels with alpha 0 are dropped; the map fog applies.
#include "render/map_renderer.hpp"

#include "render/gl.hpp"

namespace {

using namespace gl;

// Same vertex layout as map_renderer.cpp (MapRenderer::vertex_floats):
// position 3, uv 2, colour 4, normal 3, lightmap uv 2, tile colour uv 2.
// clientfix B (2026-12-12): this was still 14 after 6154e0a added the tile
// colour uv, so from the second vertex on each read was shifted and trap
// models (ef_trap_01..03) drew as screen-wide striped planes.
constexpr int stride = MapRenderer::vertex_floats;

} // namespace

void MapRenderer::draw_effect_model(const Mat4& projection, const Mat4& view, const std::string& texture_path,
                                    const std::vector<std::array<float, 5>>& corners, float alpha) {
    // RsmEffect.render skips objects whose texture did not load.
    const auto texture_id = texture(texture_path);
    if (texture_id == white_ || corners.empty()) return;
    std::vector<float> vertices;
    vertices.reserve(corners.size() * stride);
    for (const auto& c : corners) {
        const float values[stride]{c[0], c[1], c[2], c[3], c[4], 1, 1, 1, alpha, 0, 1, 0, 0, 0, 0, 0};
        vertices.insert(vertices.end(), std::begin(values), std::end(values));
    }
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);
    glUseProgram(program_);
    const auto id = identity();
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    set_model(id);
    glUniform1i(u_texture_, 0);
    glUniform1i(u_lit_, 0);
    glUniform1i(u_use_lightmap_, 0);
    glUniform1i(u_effect_, 0);
    glUniform4f(u_tint_, 1, 1, 1, 1);
    apply_fog(true);
    // EffectManager leaves SRC_ALPHA / ONE_MINUS_SRC_ALPHA (RsmEffect.afterRender
    // sets it back); the depth state is the renderer's default (推論: writes on).
    glEnable(GL_DEPTH_TEST);
    glDepthMask(GL_TRUE);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    gl::glActiveTexture(GL_TEXTURE0);
    glBindTexture(GL_TEXTURE_2D, texture_id);
    glDrawArrays(GL_TRIANGLES, 0, GLsizei(corners.size()));
    ++stats_.draw_calls;
    apply_fog(false);
}
