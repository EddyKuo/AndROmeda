#pragma once

namespace client {

class Online;

// The names and texts the windows took from the server, in Chinese (locale/server_words.hpp): hunting targets,
// the instance, the clan, the monster of Sense, letters of the server. After each packet of those windows, and
// once when the table arrives; doing it again changes nothing.
void localize_server_words(Online& online);

} // namespace client
