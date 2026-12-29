#include "locale/network_text.hpp"

#include <algorithm>

namespace network_text {
namespace {

struct Text {
    std::string_view part; // found anywhere in the English text
    const char* chinese;
};
// The first that is found counts, so the closer ones come first.
constexpr Text texts[]{
    // ro::net::ban_text (net.cpp), by what msgstringtable 4, 5, 440 and 579 say
    {"server closed / no map server", "伺服器已關閉"},
    {"someone has already logged in", "這個帳號已經有人登入"},
    {"still logged in", "伺服器還記得上次的登入，請等 10 秒再試"},
    {"disconnected by a GM", "被 GM 強制斷線"},
    // Connection and select_character (net.cpp)
    {"server closed the connection", "伺服器關閉了連線"},
    {"cannot resolve", "找不到伺服器的位址"},
    {"(timed out)", "連不上伺服器（等太久沒有回應）"},
    {"(refused)", "連不上伺服器（對方拒絕連線）"},
    {"cannot connect", "連不上伺服器"},
    {"send timed out", "資料送不出去（等太久）"},
    {"send failed", "資料送不出去"},
    {"receive failed", "收不到伺服器的資料"},
    {"poll failed", "連線已經中斷"},
    {"socket is not open", "連線已經中斷"},
    {"cancelled", "已取消"},
    {"selection refused", "伺服器不讓這個角色進入"},
    {"no map server has that map", "角色所在的地圖沒有伺服器"},
    {"the account has no character", "帳號裡沒有角色"},
    {"no character named", "帳號裡找不到這個角色"},
    {"no char server registered", "沒有可以連線的角色伺服器"},
    // the log-in and the character server (char_select.cpp)
    {"login refused, error 0 ", "帳號不存在"},
    {"login refused, error 1 ", "密碼不正確"},
    {"login refused", "伺服器拒絕登入"},
    {"char: refused, error", "角色伺服器拒絕連線"},
    {"PIN", "PIN 碼驗證沒有完成"},
    {"no answer", "伺服器沒有回應"},
    {"no character list", "伺服器沒有回應"},
    {"no account ID echo", "伺服器沒有回應"},
    {"disconnect-test", "測試用的斷線"},
};

} // namespace

std::string in_chinese(std::string_view why) {
    if (why.empty()) return {};
    if (std::ranges::any_of(why, [](char c) { return static_cast<unsigned char>(c) >= 0x80; })) return std::string(why);
    for (const auto& [part, chinese] : texts) {
        if (why.find(part) != std::string_view::npos) return chinese;
    }
    // ban_text's default: "map: code 12".
    if (const auto at = why.rfind("code "); at != std::string_view::npos && at + 5 < why.size() &&
                                             std::ranges::all_of(why.substr(at + 5), [](char c) { return c >= '0' && c <= '9'; })) {
        return "伺服器中斷了連線（代碼 " + std::string(why.substr(at + 5)) + "）";
    }
    return "連線發生錯誤";
}

} // namespace network_text
