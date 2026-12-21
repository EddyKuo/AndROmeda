// Units drawn as Granny models (318-gr2.md, world/unit_model.hpp). Lit like the
// map's RSM models (the map shader's u_lit path: Ground.fs diffuse * N.L +
// ambient, times the light environment), as rustnarok-client src/props.rs lit
// does with the map's light; depth tested and written like the map models.
#include "render/map_renderer.hpp"

#include "render/gl.hpp"
#include "world/unit_model.hpp"

#include <cmath>
#include <numbers>

namespace {

using namespace gl;

// The map shader's vertex layout (map_renderer.cpp): position 3, uv 2,
// colour 4, normal 3, lightmap uv 2, tile colour uv 2.
constexpr int stride = 16;

} // namespace

void MapRenderer::draw_unit_model(const Mat4& projection, const Mat4& view, const unit_model::Prepared& model,
                                  const std::vector<unit_model::Part>& parts, Vec3 feet, float rot_degrees,
                                  std::array<float, 4> tint) {
    if (parts.empty() || tint[3] <= 0) return;
    for (std::size_t i = 0; i < model.textures.size(); ++i) {
        const auto key = "gr2:" + model.path + "#" + std::to_string(i);
        if (!has_texture(key)) add_texture(key, model.textures[i]);
    }
    std::vector<float> vertices;
    std::vector<std::pair<GLuint, GLsizei>> batches;
    for (const auto& part : parts) {
        const GLuint id = part.texture < 0 ? white_ : texture("gr2:" + model.path + "#" + std::to_string(part.texture));
        batches.emplace_back(id, GLsizei(part.corners.size()));
        for (const auto& c : part.corners) {
            const float values[stride]{c.position[0], c.position[1], c.position[2], c.uv[0], c.uv[1], 1, 1, 1, 1,
                                       c.normal[0], c.normal[1], c.normal[2], 0, 0, 0, 0};
            vertices.insert(vertices.end(), std::begin(values), std::end(values));
        }
    }
    // unit_model::turn as a matrix: x' = x cos - z sin, z' = x sin + z cos (column-major).
    const float r = rot_degrees * std::numbers::pi_v<float> / 180.0f, s = std::sin(r), c = std::cos(r);
    const Mat4 placed{c, 0, s, 0, 0, 1, 0, 0, -s, 0, c, 0, feet[0], feet[1], feet[2], 1};
    glBindVertexArray(quad_.vao);
    glBindBuffer(GL_ARRAY_BUFFER, quad_.vbo);
    glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(), GL_DYNAMIC_DRAW);
    glUseProgram(program_);
    glUniformMatrix4fv(u_projection_, 1, GL_FALSE, projection.data());
    glUniformMatrix4fv(u_view_, 1, GL_FALSE, view.data());
    glUniformMatrix4fv(u_model_, 1, GL_FALSE, placed.data());
    glUniform1i(u_texture_, 0);
    glUniform1i(u_lit_, 1);
    glUniform1i(u_use_lightmap_, 0);
    glUniform1i(u_use_tile_color_, 0);
    glUniform1i(u_effect_, 0);
    glUniform3f(u_light_dir_, light_dir_[0], light_dir_[1], light_dir_[2]);
    glUniform3f(u_diffuse_, diffuse_[0], diffuse_[1], diffuse_[2]);
    glUniform3f(u_ambient_, ambient_[0], ambient_[1], ambient_[2]);
    glUniform3f(u_env_, env_[0], env_[1], env_[2]);
    glUniform4f(u_tint_, tint[0] * unit_light_[0], tint[1] * unit_light_[1], tint[2] * unit_light_[2], tint[3]);
    apply_fog(true);
    glEnable(GL_DEPTH_TEST);
    glDepthMask(GL_TRUE);
    glDisable(GL_CULL_FACE);
    if (tint[3] < 1) {
        glEnable(GL_BLEND);
        glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    } else {
        glDisable(GL_BLEND);
    }
    gl::glActiveTexture(GL_TEXTURE0);
    GLint first = 0;
    for (const auto& [id, count] : batches) {
        glBindTexture(GL_TEXTURE_2D, id);
        glDrawArrays(GL_TRIANGLES, first, count);
        first += count;
        ++stats_.draw_calls;
    }
    glUniformMatrix4fv(u_model_, 1, GL_FALSE, identity().data());
    glUniform4f(u_tint_, 1, 1, 1, 1);
    glEnable(GL_BLEND);
    glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA);
    apply_fog(false);
}
