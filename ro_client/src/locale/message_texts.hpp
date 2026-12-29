#pragma once

// twRO's msgstringtable.csv has some 400 rows that were never translated
// ("Navigation", "TITLE", the replay window) and some Chinese rows with an
// English word in them ("Target Monster"). read_message_table (chat_box.cpp)
// passes every row through here, so each window and each message of the server
// has them in Chinese. The list is message_texts.inc, kept by the row's text.
// docs/3-features/34-text/344-client-text.md §4.

#include <span>
#include <string>
#include <string_view>

namespace message_texts {

struct Row {
    std::string_view was, text;
};
[[nodiscard]] std::span<const Row> rows();

// The row as it is shown: itself when there is nothing to put in its place.
[[nodiscard]] std::string in_chinese(std::string row);

} // namespace message_texts
