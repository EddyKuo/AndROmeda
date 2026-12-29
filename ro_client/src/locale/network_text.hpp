#pragma once

// Why the connection broke, for the player. ro_core and online.cpp write it in
// English for the log ("map: server closed the connection"), and code compares
// it (Reconnect::final_refusal), so it stays English inside and is translated
// here, where it is shown: the reconnect banner and the log-in screen.

#include <string>
#include <string_view>

namespace network_text {

// Chinese for one of those texts. One that is Chinese already comes back as it
// is; an unknown one gives a sentence that says so little that it is still
// true (the log has the English).
[[nodiscard]] std::string in_chinese(std::string_view why);

} // namespace network_text
