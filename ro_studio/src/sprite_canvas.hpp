#pragma once

#include "ro/sprite_raster.hpp"

#include <QBrush>
#include <QImage>
#include <QPoint>
#include <QWidget>

#include <vector>

// Shows one rasterized image at an integer zoom with nearest-neighbour
// scaling. The image origin (character feet) is kept at the widget centre
// plus the pan offset; crosshairs are drawn at positions relative to it.
class SpriteCanvas : public QWidget {
    Q_OBJECT
public:
    struct Marker {
        QPoint position; // relative to the origin, in image pixels
        QColor color;
    };

    explicit SpriteCanvas(QWidget* parent = nullptr);

    void set_image(const ro::RasterImage& image);
    void set_texture(const ro::TextureImage& image); // centred, no origin
    void set_markers(std::vector<Marker> markers);
    void set_markers_visible(bool visible);
    [[nodiscard]] const QImage& image() const { return image_; }

protected:
    void paintEvent(QPaintEvent* event) override;
    void wheelEvent(QWheelEvent* event) override;
    void mousePressEvent(QMouseEvent* event) override;
    void mouseMoveEvent(QMouseEvent* event) override;

private:
    QImage image_;
    QPoint origin_; // origin inside image_
    std::vector<Marker> markers_;
    bool markers_visible_ = true;
    int zoom_ = 3;
    QPoint pan_, drag_start_, pan_start_;
    QBrush checker_; // two-cell tile, built once
};

[[nodiscard]] QImage to_qimage(const ro::TextureImage& image);
