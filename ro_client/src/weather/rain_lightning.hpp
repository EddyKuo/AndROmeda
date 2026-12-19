#pragma once

#include <SDL3/SDL_opengl.h>

#include <array>
#include <cstdint>
#include <random>
#include <vector>

// The lightning bolt of roBrowserLegacy: RainWeather.js
// ensureLightningTexture draws a branched bolt on a 1024x512 canvas at each
// strike, and the post-process pass Shaders/RainLightning.js
// (GLSL/RainLightning.fs) adds it over the whole screen:
// scene + bolt.rgb * bolt.a * flash alpha. The canvas strokes (white,
// shadowColor #80bfff, shadowBlur 18) are rasterized on the CPU here.
class RainLightning {
public:
    RainLightning() = default;
    ~RainLightning();
    RainLightning(const RainLightning&) = delete;
    RainLightning& operator=(const RainLightning&) = delete;

    // A new bolt shape (ensureLightningTexture(gl, true)). Returns the
    // number of stroked segments.
    std::size_t strike(std::mt19937& random);
    // RainLightning.render: the bolt added over the screen at alpha.
    void draw(int width, int height, float alpha);

    // The canvas as premultiplied RGBA rows, top row first (for tests).
    struct Image {
        int width = 0, height = 0;
        std::vector<std::array<std::uint8_t, 4>> pixels;
    };
    static Image rasterize(std::mt19937& random, std::size_t* segments = nullptr);

private:
    void ensure_program();
    GLuint program_ = 0, vao_ = 0, vbo_ = 0, texture_ = 0;
    GLint u_texture_ = -1, u_alpha_ = -1;
};
