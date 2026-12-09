#include "sprite_canvas.hpp"

#include <QMouseEvent>
#include <QPainter>
#include <QPixmap>
#include <QWheelEvent>

#include <algorithm>

QImage to_qimage(const ro::TextureImage& image) {
    if (!image.width || !image.height) return {};
    QImage result(int(image.width), int(image.height), QImage::Format_RGBA8888);
    for (unsigned y = 0; y < image.height; ++y) {
        auto* row = result.scanLine(int(y));
        for (unsigned x = 0; x < image.width; ++x) {
            const auto& pixel = image.pixels[std::size_t(y) * image.width + x];
            std::copy(pixel.begin(), pixel.end(), row + x * 4);
        }
    }
    return result;
}

SpriteCanvas::SpriteCanvas(QWidget* parent) : QWidget(parent) {
    setMinimumSize(320, 320);
    setMouseTracking(false);
    // Checkerboard of 12 px cells as one 24 x 24 tile: a single fillRect per
    // paint instead of one per cell (about 5,500 at full screen).
    constexpr int cell = 12;
    QPixmap tile(2 * cell, 2 * cell);
    tile.fill(QColor(235, 235, 235));
    {
        QPainter painter(&tile);
        painter.fillRect(cell, 0, cell, cell, QColor(200, 200, 200));
        painter.fillRect(0, cell, cell, cell, QColor(200, 200, 200));
    }
    checker_ = QBrush(tile);
}

void SpriteCanvas::set_image(const ro::RasterImage& image) {
    image_ = to_qimage(image.image);
    origin_ = {image.origin_x, image.origin_y};
    update();
}

void SpriteCanvas::set_texture(const ro::TextureImage& image) {
    image_ = to_qimage(image);
    origin_ = {int(image.width / 2), int(image.height / 2)};
    markers_.clear();
    update();
}

void SpriteCanvas::set_markers(std::vector<Marker> markers) {
    markers_ = std::move(markers);
    update();
}

void SpriteCanvas::set_markers_visible(bool visible) {
    markers_visible_ = visible;
    update();
}

void SpriteCanvas::paintEvent(QPaintEvent*) {
    QPainter painter(this);
    // Checkerboard shows transparent pixels.
    painter.fillRect(rect(), checker_);
    const QPoint centre = rect().center() + pan_;
    if (!image_.isNull()) {
        const QRect target(centre - origin_ * zoom_, image_.size() * zoom_);
        painter.setRenderHint(QPainter::SmoothPixmapTransform, false);
        painter.drawImage(target, image_);
    }
    if (!markers_visible_) return;
    const auto cross = [&](QPoint at, QColor color) {
        painter.setPen(QPen(color, 1));
        const QPoint p = centre + at * zoom_;
        painter.drawLine(p.x() - 8, p.y(), p.x() + 8, p.y());
        painter.drawLine(p.x(), p.y() - 8, p.x(), p.y() + 8);
    };
    cross({0, 0}, Qt::blue);
    for (const auto& marker : markers_) cross(marker.position, marker.color);
}

void SpriteCanvas::wheelEvent(QWheelEvent* event) {
    // Horizontal scrolling (y == 0) is not a zoom.
    const int step = event->angleDelta().y();
    if (step == 0) {
        event->ignore();
        return;
    }
    zoom_ = std::clamp(zoom_ + (step > 0 ? 1 : -1), 1, 16);
    update();
}

void SpriteCanvas::mousePressEvent(QMouseEvent* event) {
    // Only the left button pans (mouseMoveEvent); others keep the drag.
    if (event->button() != Qt::LeftButton) return;
    drag_start_ = event->position().toPoint();
    pan_start_ = pan_;
}

void SpriteCanvas::mouseMoveEvent(QMouseEvent* event) {
    if (!(event->buttons() & Qt::LeftButton)) return;
    pan_ = pan_start_ + event->position().toPoint() - drag_start_;
    update();
}
