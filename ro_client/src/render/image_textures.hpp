#pragma once

// The textures of the pictures that are drawn one by one: windows, labels,
// units and their glows. One that is drawn again unchanged is not sent to the
// graphics card again. Header only like sprite_filter_gl.hpp: body_glow.cpp is
// linked into many tests without the renderer.

#include "render/gl.hpp"
#include "render/image_key.hpp"
#include "render/recent_cache.hpp"
#include "render/sprite_filter_gl.hpp"

#include "ro/texture.hpp"

#include <cstddef>

class ImageTextures {
public:
    // All together; what was not drawn for longest goes first.
    static constexpr std::size_t budget = 96u << 20;

    // Each binds the picture's texture to GL_TEXTURE_2D of the active unit; it
    // is there until the next call. A unit's or a glow's:
    void bind(const ro::TextureImage& image, const sprite_filter::Choice& choice) {
        const int variant = 2 + int(choice.linear) + choice.mip_levels * 2 + choice.bleed_rings * 16;
        if (!known(image.pixels.data(), image.width, image.height, variant)) sprite_filter::upload(image, choice);
    }

    // The interface's: its colours as they are, no mipmaps.
    void bind(const ro::Rgba* pixels, unsigned width, unsigned height, bool smooth) {
        if (known(pixels, width, height, smooth ? 1 : 0)) return;
        glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, GLsizei(width), GLsizei(height), 0, GL_RGBA, GL_UNSIGNED_BYTE, pixels);
        sprite_filter::apply({smooth, 0, 0});
    }

    // While the OpenGL context is still there. It fills again when it is used again.
    void clear() { textures_.clear(remove); }

    [[nodiscard]] std::size_t bytes() const { return textures_.weight(); }
    [[nodiscard]] std::size_t size() const { return textures_.size(); }

private:
    static void remove(GLuint& id) { glDeleteTextures(1, &id); }

    // False: a new texture, bound but still empty.
    bool known(const ro::Rgba* pixels, unsigned width, unsigned height, int variant) {
        const std::size_t bytes = std::size_t(width) * height * sizeof(ro::Rgba);
        const ImageKey key{image_sum(pixels, bytes), width, height, variant};
        if (const auto* id = textures_.find(key)) {
            glBindTexture(GL_TEXTURE_2D, *id);
            return true;
        }
        const std::size_t weight = bytes + bytes / 3; // with mipmaps
        textures_.trim(budget > weight ? budget - weight : 0, remove);
        GLuint id = 0;
        glGenTextures(1, &id);
        glBindTexture(GL_TEXTURE_2D, id);
        textures_.add(key, id, weight);
        return false;
    }

    RecentCache<ImageKey, GLuint> textures_;
};

// One for the program's OpenGL context; MapRenderer clears it when it goes.
inline ImageTextures& image_textures() {
    static ImageTextures instance;
    return instance;
}
