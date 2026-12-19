#include "login/login_messages.hpp"

#include "ui/chat_box.hpp" // read_message_table

#include "ro/grf.hpp"

#include <iostream>
#include <map>

namespace {

// This project's wording for the rows the screens use, shown when the table
// lacks them (or holds only the MSI_ name).
const std::map<int, const char*>& fallbacks() {
    static const std::map<int, const char*> texts{
        {1, "無法連線到伺服器"},
        {2, "與伺服器的連線中斷"},
        {3, "與伺服器的連線中斷"},
        {4, "伺服器已關閉"},
        {5, "這個帳號已經有人登入"},
        {6, "帳號不存在"},
        {8, "帳號已過期"},
        {9, "伺服器拒絕連線"},
        {10, "這個角色名稱已經有人使用"},
        {11, "無法建立角色"},
        {19, "確定要刪除這個角色嗎？"},
        {208, "伺服器無法辨識這個帳號"},
        {241, "與伺服器的時間差太大，連線中斷"},
        {264, "伺服器人數已滿，請稍後再試"},
        {266, "目前無法登入，請稍後再試"},
        {267, "帳號或密碼錯誤"},
        {298, "年齡限制，無法建立角色"},
        {301, "電子郵件地址不符，無法刪除角色"},
        {305, "年齡限制，無法連線"},
        {310, "遊戲版本不是最新的"},
        {368, "帳號已被刪除"},
        {439, "伺服器繁忙，請稍後再試"},
        {440, "伺服器仍記得上次的登入，請稍候約 30 秒再試"},
        {449, "%s 以前禁止登入"},
        {579, "已被管理員強制斷線"},
        {703, "帳號已被管理員停權"},
        {704, "電子郵件尚未驗證"},
        {705, "帳號已被 GM 停權"},
        {706, "資料庫維護中，暫時停止登入"},
        {707, "帳號已自行鎖定"},
        {708, "這個群組不允許登入"},
        {709, "這個群組不允許登入"},
        {1272, "角色名稱不能有符號"},
        {1350, "這個欄位無法使用"},
        {1355, "這個欄位不能建立角色"},
        {1811, "沒有可以進入的地圖伺服器"},
        {1817, "資料庫發生錯誤"},
        {1818, "要刪除角色，必須先退出公會"},
        {1819, "要刪除角色，必須先退出隊伍"},
        {1820, "伺服器設定不允許刪除"},
        {1821, "還不到可以刪除的時間"},
        {1822, "出生年月日不符"},
        {2097, "%d月 %d日 %d時 %d分 %d秒"},
        {3349, "%d時 %d分 %d秒"},
    };
    return texts;
}

std::string strip_colours(std::string text) {
    for (std::size_t at = text.find('^'); at != std::string::npos; at = text.find('^', at)) {
        if (at + 7 <= text.size()) text.erase(at, 7);
        else break;
    }
    return text;
}

} // namespace

void LoginMessages::load(const ro::Vfs& files) {
    try {
        if (const auto csv = files.read("data/msgstringtable.csv")) {
            rows_ = read_message_table(std::string_view(reinterpret_cast<const char*>(csv->data()), csv->size()));
        }
    } catch (const std::exception& error) {
        std::cerr << "login screen: msgstringtable: " << error.what() << '\n';
    }
}

std::string LoginMessages::get(int id, std::string_view fallback) const {
    if (id >= 0 && std::size_t(id) < rows_.size()) {
        auto row = rows_[std::size_t(id)];
        while (!row.empty() && (row.back() == '\r' || row.back() == '\n')) row.pop_back();
        if (!row.empty() && !row.starts_with("MSI_")) return strip_colours(row);
    }
    if (!fallback.empty()) return std::string(fallback);
    const auto found = fallbacks().find(id);
    if (found != fallbacks().end()) return found->second;
    return "（訊息 " + std::to_string(id) + "）";
}

int login_refused_message(std::uint32_t code) {
    // LoginEngine.js onConnectionRefused (error = 9 by default).
    static const std::map<std::uint32_t, int> ids{
        {0, 6},       {1, 267},     {2, 8},       {3, 3},       {4, 266},     {5, 310},     {6, 449},
        {7, 439},     {8, 681},     {9, 703},     {10, 704},    {11, 705},    {12, 706},    {13, 707},
        {14, 708},    {15, 709},    {16, 9},      {17, 1380},   {18, 1381},   {19, 1751},   {20, 1752},
        {21, 1786},   {22, 3440},   {23, 3440},   {24, 3440},   {25, 3440},   {26, 3440},   {27, 3440},
        {30, 3440},   {28, 2731},   {29, 2732},   {33, 2682},   {36, 3453},   {99, 368},    {100, 809},
        {101, 810},   {102, 811},   {103, 859},   {104, 860},   {105, 1372},  {106, 1293},  {108, 1393},
        {109, 1394},  {110, 2345},  {112, 2410},  {242, 3439},  {243, 3687},  {244, 4190},  {5011, 1839},
        {5012, 823},  {5013, 1789}, {5054, 1789}, {5014, 1838}, {5016, 1838}, {5019, 1838}, {5021, 1838},
        {5052, 1838}, {5053, 1838}, {5055, 1838}, {5056, 1838}, {5057, 1838}, {5058, 1838}, {5059, 1838},
        {5060, 1838}, {5061, 1838}, {5015, 1840}, {5017, 1841}, {5018, 1786}, {5050, 1830}, {5051, 5},
        {5062, 266},  {5063, 1793}, {5064, 1794}, {5300, 3534}, {5301, 3539},
    };
    const auto found = ids.find(code);
    return found != ids.end() ? found->second : 9;
}

int ban_message(std::uint32_t code) {
    // LoginEngine.js onServerClosed (default and 0: 3).
    static const std::map<std::uint32_t, int> ids{
        {0, 3},     {1, 4},     {2, 5},     {3, 241},   {4, 264},   {5, 305},   {6, 764},   {8, 440},
        {9, 529},   {10, 530},  {11, 575},  {12, 576},  {13, 577},  {14, 578},  {15, 579},  {16, 606},
        {17, 607},  {18, 678},  {100, 1123}, {101, 1178}, {102, 1179}, {103, 1309}, {104, 1310},
        {105, 1311}, {106, 1373}, {107, 1429}, {108, 1582}, {109, 1583}, {110, 1589},
    };
    const auto found = ids.find(code);
    return found != ids.end() ? found->second : 3;
}

int char_refused_message(std::uint32_t code) {
    switch (code) {
    case 1: return 208;
    case 111: return 1865;
    case 118: return 3818;
    case 119: return 2929;
    default: return 2;
    }
}

int select_refused_message(std::uint32_t code) {
    switch (code) {
    case 0: return 1350;
    case 1: return 1351;
    case 2: return 1352;
    case 3: return 1353;
    case 4: return 1354;
    case 5: return 1364;
    default: return 2;
    }
}

int make_refused_message(std::uint32_t code) {
    switch (code) {
    case 0x00: return 10;   // name already used
    case 0x01: return 298;  // underaged
    case 0x02: return 1272; // symbols in the name
    case 0x03: return 1355; // slot not available
    default: return 11;     // 0xff: denied
    }
}

int delete_failed_message(std::int32_t code) {
    switch (code) {
    case 3: return 1817; // database error
    case 4: return 1820;
    case 5: return 1822; // birth date does not match
    case 7: return 301;  // e-mail does not match
    default: return 1821; // 0, 2, 6 and others
    }
}

int reserve_failed_message(std::int32_t code) {
    switch (code) {
    case 4: return 1818; // in a guild
    case 5: return 1819; // in a party
    default: return 0;   // 0 unknown, 3 database error: nothing shown
    }
}

std::string refusal_text(const ro::net::Refusal& refusal, const LoginMessages& messages) {
    using Source = ro::net::Refusal::Source;
    switch (refusal.source) {
    case Source::connect:
    case Source::timeout: return messages.get(1); // LoginEngine.js: DB.getMessage(1) when the connection fails
    case Source::login_refused: {
        auto text = messages.get(login_refused_message(refusal.code));
        if (const auto at = text.find("%s"); at != std::string::npos) text.replace(at, 2, refusal.unblock_time);
        return text;
    }
    case Source::banned: return messages.get(ban_message(refusal.code));
    case Source::char_refused: return messages.get(char_refused_message(refusal.code));
    case Source::no_char_server: return "沒有可以連線的角色伺服器";
    case Source::pincode: return "PIN 碼驗證未完成";
    case Source::other: break;
    }
    return messages.get(2);
}
