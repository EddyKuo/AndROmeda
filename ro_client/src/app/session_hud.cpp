#include "app/session_hud.hpp"

#include "ui/ui.hpp"

#include <algorithm>

namespace {

constexpr float hud_px = 12, banner_title_px = 16, banner_px = 13;
constexpr ro::Rgba hud_bg{12, 14, 20, 150}, hud_edge{90, 200, 190, 220}, hud_text{214, 220, 230, 255},
    hud_bright{255, 255, 255, 255};

bool same(const std::vector<SessionHud::Line>& a, const std::vector<SessionHud::Line>& b) {
    return a.size() == b.size() && std::equal(a.begin(), a.end(), b.begin(), [](const auto& x, const auto& y) {
               return x.text == y.text && x.accent == y.accent;
           });
}

} // namespace

const ro::RasterImage& SessionHud::image(const TextRenderer& text, const std::vector<Line>& lines) {
    if (same(lines, drawn_) && image_.image.width && !ui::stale(image_.image)) return image_;
    drawn_ = lines;
    std::vector<ro::RasterImage> rendered;
    int w = 0, h = 4;
    for (const auto& line : lines) {
        rendered.push_back(text.render(line.text, hud_px, line.accent ? hud_bright : hud_text));
        w = std::max(w, int(rendered.back().image.width));
        h += int(rendered.back().image.height);
    }
    image_ = {};
    if (rendered.empty()) return image_;
    ui::canvas(image_.image, w + 12, h, hud_bg); // dpi-scale
    ui::fill(image_.image, 0, 0, 2, h, hud_edge);
    int y = 2;
    for (const auto& line : rendered) {
        y += int(line.image.height);
        ui::text_left(image_.image, line, 7, y);
    }
    return image_;
}

ro::RasterImage session_banner(const TextRenderer& text, const std::string& title,
                               const std::vector<std::string>& lines, bool warn) {
    const ro::Rgba edge = warn ? ro::Rgba{240, 180, 60, 255} : ro::Rgba{230, 80, 70, 255};
    std::vector<ro::RasterImage> rendered;
    rendered.push_back(text.render(title, banner_title_px, edge));
    for (const auto& line : lines) rendered.push_back(text.render(line, banner_px, hud_text));
    int w = 260, h = 14;
    for (const auto& r : rendered) {
        w = std::max(w, int(r.image.width) + 32);
        h += int(r.image.height) + 4;
    }
    ro::RasterImage box;
    ui::canvas(box.image, w, h, ro::Rgba{14, 16, 24, 225}); // dpi-scale
    ui::fill(box.image, 0, 0, w, 3, edge);
    ui::frame(box.image, 0, 0, w, h, ro::Rgba{60, 66, 84, 255});
    int y = 8;
    for (const auto& r : rendered) {
        y += int(r.image.height) + 4;
        ui::text_at(box.image, r, w / 2, y - 4);
    }
    return box;
}
