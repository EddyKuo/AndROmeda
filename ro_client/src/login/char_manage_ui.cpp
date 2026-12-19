#include "login/char_manage_ui.hpp"

namespace char_manage {

int rename_failed_message(std::uint32_t code) {
    switch (code) {
    case 1: return 1218;
    case 2: return 1219;
    case 3: return 1215;
    case 4: return 1220;
    case 5: return 2022;
    case 6: return 2023;
    case 7: return 2027;
    case 8: return 2028;
    case 9: return 2029;
    default: return 2024;
    }
}

} // namespace char_manage
