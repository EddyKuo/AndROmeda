#include "ui/minimap_column.hpp"

namespace minimap_column {

void button(ui::Panel& panel, const TextRenderer& text, int x, int y, const std::string& label, int action, bool lit) {
    // Lit: a green fill and a gold outline (this project's own colours).
    constexpr ro::Rgba lit_fill{56, 140, 86, 255};
    ro::TextureImage image;
    ui::canvas(image, button_w, button_h, ro::Rgba{0, 0, 0, 0});
    ui::fill(image, 0, 0, button_w, button_h, lit ? lit_fill : ui::button);
    ui::frame(image, 0, 0, button_w, button_h, lit ? ui::gold : ui::slot_edge); // round-corners: the whole image
    const auto rendered = text.render(label, 12, ui::white);
    ui::text_at(image, rendered, button_w / 2, (button_h + int(rendered.image.height)) / 2 - 1);
    ui::blit(panel.canvas(), image, x, y);
    panel.area(x, y, button_w, button_h, action);
}

std::vector<Drawn>& drawn() {
    static std::vector<Drawn> list;
    return list;
}

void note(const std::string& name, float x, float y, bool lit) {
    drawn().push_back({name, x, y, float(button_w), float(button_h), lit});
}

} // namespace minimap_column
