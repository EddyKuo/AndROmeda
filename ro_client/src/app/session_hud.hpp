#pragma once

#include "render/text.hpp"

#include "ro/sprite_raster.hpp"

#include <string>
#include <vector>

// The small read-out in the top-left corner: map, cell, frame rate and the
// session's status, which used to be in the window title. The look is this
// project's own (a translucent strip with a thin accent edge), not the
// official client's.
class SessionHud {
public:
    struct Line {
        std::string text;
        bool accent = false; // drawn brighter (the first line, warnings)
    };
    // Rebuilds the image only when the lines change.
    const ro::RasterImage& image(const TextRenderer& text, const std::vector<Line>& lines);

private:
    std::vector<Line> drawn_;
    ro::RasterImage image_;
};

// A centred banner for the reconnect state: a title and one or two lines.
// warn colours the edge amber (retrying) instead of red (given up).
[[nodiscard]] ro::RasterImage session_banner(const TextRenderer& text, const std::string& title,
                                             const std::vector<std::string>& lines, bool warn);
