#pragma once

// smooth58: uploading a unit sprite frame with the filter sprite_filter.hpp
// picks (MapRenderer::billboard, BodyEffects::draw, BodyGlowDraw::draw).
// Header only: body_glow.cpp is linked into many tests without the renderer.

#include "render/gl.hpp"
#include "render/sprite_filter.hpp"

#include "ro/sprite_raster.hpp"
#include "ro/texture.hpp"

namespace sprite_filter {

// The current viewport's height in pixels (the scene buffer's while it is bound).
[[nodiscard]] inline int viewport_height() {
    GLint viewport[4]{};
    glGetIntegerv(GL_VIEWPORT, viewport);
    return viewport[3];
}

// Sets the bound GL_TEXTURE_2D's filter for `choice` (no upload).
inline void apply(const Choice& choice) {
    if (choice.mip_levels > 0) {
        gl::glGenerateMipmap(GL_TEXTURE_2D);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAX_LEVEL, choice.mip_levels);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR_MIPMAP_LINEAR);
    } else {
        // A frame of another size may have left mip levels behind: only level 0 counts.
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAX_LEVEL, 0);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, choice.linear ? GL_LINEAR : GL_NEAREST);
    }
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, choice.linear ? GL_LINEAR : GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
}

// Uploads `image` into the bound GL_TEXTURE_2D (level 0) and applies `choice`.
// With smoothing the transparent texels first take their neighbours' colour
// (ro::bleed_transparent), on a copy: the caller's image is left as it is.
inline void upload(const ro::TextureImage& image, const Choice& choice) {
    const void* data = image.pixels.data();
    if (choice.bleed_rings > 0) {
        static ro::TextureImage scratch; // reused: no allocation per draw once grown
        scratch.width = image.width, scratch.height = image.height;
        scratch.pixels.assign(image.pixels.begin(), image.pixels.end());
        ro::bleed_transparent(scratch, choice.bleed_rings);
        data = scratch.pixels.data();
    }
    glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA8, GLsizei(image.width), GLsizei(image.height), 0, GL_RGBA,
                 GL_UNSIGNED_BYTE, data);
    apply(choice);
}

} // namespace sprite_filter
