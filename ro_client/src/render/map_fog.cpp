#include "render/map_fog.hpp"

#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <string>
#include <vector>

namespace {

std::string trim(std::string_view text) {
    const auto first = text.find_first_not_of(" \t\r\n");
    if (first == text.npos) return {};
    const auto last = text.find_last_not_of(" \t\r\n");
    return std::string(text.substr(first, last - first + 1));
}

} // namespace

std::optional<MapFog> load_map_fog(const ro::Vfs& files, std::string_view map_name) {
    const auto bytes = files.read("data/fogparametertable.txt");
    if (!bytes) return std::nullopt;
    return parse_map_fog(std::string_view(reinterpret_cast<const char*>(bytes->data()), bytes->size()), map_name);
}

namespace {

// review client#34: parseFloat's leading number; nothing where parseFloat
// gives NaN (no number; strtof would give 0) and for inf / nan.
std::optional<float> read_float(const std::string& text) {
    char* end = nullptr;
    const float value = std::strtof(text.c_str(), &end);
    if (end == text.c_str() || !std::isfinite(value)) return std::nullopt;
    return value;
}

} // namespace

std::optional<MapFog> parse_map_fog(std::string_view data, std::string_view map_name) {
    // roBrowserLegacy src/DB/Loaders/TableLoader.js loadTable: drop "//"
    // comments that start a line, split on '#', trim, five fields a row
    // (map#near#far#color#factor#).
    std::string content;
    content.reserve(data.size() + 1);
    const std::string text = "\n" + std::string(data);
    for (std::size_t i = 0; i < text.size();) {
        if (text[i] == '\n' && i + 3 < text.size() && text[i + 1] == '/' && text[i + 2] == '/' && text[i + 3] != '\n') {
            i = text.find('\n', i + 3);
            if (i == text.npos) break;
            continue;
        }
        content += text[i++];
    }
    std::vector<std::string> elements;
    for (std::size_t start = 0;;) {
        const auto end = content.find('#', start);
        elements.push_back(trim(std::string_view(content).substr(start, end == content.npos ? content.npos : end - start)));
        if (end == content.npos) break;
        start = end + 1;
    }

    const std::string key = std::string(map_name) + ".rsw";
    std::optional<MapFog> found;
    for (std::size_t i = 0; i + 4 < elements.size(); i += 5) {
        if (elements[i] != key) continue;
        // MapDatabase.js parseFogEntry: parseFloat near / far / factor,
        // parseInt(color, 16) and its low 24 bits as RGB. A later row for the
        // same map replaces an earlier one (ensureMap keeps the last).
        // review client#34: rows whose near / far are not numbers, or do not
        // have near < far (smoothstep is undefined then), are skipped.
        const auto start = read_float(elements[i + 1]), end = read_float(elements[i + 2]);
        if (!start || !end || !(*start < *end)) continue;
        MapFog fog;
        fog.start = *start;
        fog.end = *end;
        const auto color = std::uint32_t(std::strtoull(elements[i + 3].c_str(), nullptr, 16));
        fog.color = {float((color >> 16) & 255) / 255.0f, float((color >> 8) & 255) / 255.0f,
                     float(color & 255) / 255.0f};
        fog.factor = std::strtof(elements[i + 4].c_str(), nullptr);
        found = fog;
    }
    return found;
}

bool has_color(const MapFog& fog) {
    const auto [low, high] = std::minmax({fog.color[0], fog.color[1], fog.color[2]});
    return high - low > 0.15f;
}

Vec3 by_daylight(const Vec3& color, const Vec3& horizon) {
    constexpr float noon = 0.75f; // ro_city sky.cpp: the horizon of a clear noon, as grey
    const float grey = 0.3f * horizon[0] + 0.59f * horizon[1] + 0.11f * horizon[2], k = std::clamp(grey / noon, 0.3f, 1.0f);
    return {color[0] * k, color[1] * k, color[2] * k};
}

// Ground.fs: depth = gl_FragCoord.z / gl_FragCoord.w with Renderer.js's
// perspective(fov, aspect, 1, 1000) in roBrowserLegacy units (one unit is a
// GAT cell, 5 world units here). Rebuilt from the eye depth so the result does
// not depend on this client's own near and far planes.
const char* const fog_glsl = R"(
uniform bool u_fog_use;
uniform float u_fog_near, u_fog_far;
uniform vec3 u_fog_color;
float fog_amount(float eye_depth) {
    const float n = 1.0, f = 1000.0;
    float d = max(eye_depth / 5.0, 0.0001);
    float ndc = (f + n) / (f - n) - 2.0 * f * n / ((f - n) * d);
    float depth = (ndc * 0.5 + 0.5) * d;
    if (u_fog_far <= u_fog_near) return 0.0; // review client#34: smoothstep undefined
    return smoothstep(u_fog_near, u_fog_far, depth);
}
)";
