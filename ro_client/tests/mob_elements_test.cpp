// Element icons over monsters' heads (world/mob_elements.hpp).
#include "world/mob_elements.hpp"

#include <iostream>
#include <set>
#include <sstream>
#include <vector>

int main(int argc, char** argv) {
    int failed = 0;
    const auto check = [&](bool ok, const char* what) {
        if (!ok) std::cerr << "FAILED: " << what << '\n', ++failed;
    };
    using mob_elements::Element;
    mob_elements::Table table;
    std::istringstream in("# comment\n1002\t1\t1\r\n1038\t7\t4\nbad line\n5\t10\t1\n6\t1\t0\n7\t1\t5\n8\t-1\t1\n");
    check(table.read(in) == 2, "only valid rows are kept");
    check(table.find(1002) == Element{1, 1}, "a row with a CR");
    check(table.find(1038) == Element{7, 4}, "level 4");
    check(!table.find(9999), "a monster that is not listed has no element");
    check(table.load("no/such/file.tsv") == 0 || table.size() == 2, "a missing file is not an error");

    std::set<std::vector<ro::Rgba>> pictures;
    for (int e = 0; e < mob_elements::element_count; ++e) {
        for (int level = 1; level <= 4; ++level) {
            const auto image = mob_elements::icon({e, level});
            check(image.image.width == mob_elements::icon_w && image.image.height == mob_elements::icon_h &&
                      image.image.pixels.size() == mob_elements::icon_w * mob_elements::icon_h,
                  "icon size");
            check(image.image.pixels[0][3] == 0, "the corner is clear");
            check(image.image.detail.pixels.empty(), "no second copy at scale 1");
            pictures.insert(image.image.pixels);
        }
    }
    check(pictures.size() == 40, "every element and level looks different");
    const auto big = mob_elements::icon({3, 2}, 1.5f).image;
    check(big.width == mob_elements::icon_w && big.detail.scale == 1.5f && big.detail.width == 24 &&
              big.detail.pixels.size() == std::size_t(big.detail.width) * big.detail.height,
          "a sharper copy at a higher scale");

    // The built table, when there is one.
    if (argc > 1) {
        mob_elements::Table real;
        if (real.load(argv[1])) {
            check(real.size() > 2000, "the built table is complete");
            check(real.find(1002) == Element{1, 1}, "Poring: Water 1");
        } else {
            std::cout << "no built table, skipped\n";
        }
    }
    if (!failed) std::cout << "ok\n";
    return failed ? 1 : 0;
}
