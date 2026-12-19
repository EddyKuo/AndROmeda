#pragma once

#include <string>

namespace ro {
class Vfs;
}

namespace client {

// --mount-check OUT.tsv (mount_check.cpp): 0 when every class has its
// mounted bodies, 1 when any is missing.
int mount_check(const std::string& appearance_path, const ro::Vfs& files, const std::string& out_path);

} // namespace client
