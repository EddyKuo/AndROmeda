#pragma once

// Job names for every job rathena can send (mechanics,
// docs/4-status/42-coverage/422-mechanics-coverage.md §4.4). job_name()
// (status_window.cpp) keeps its own wording first, then:
//  1. chinese(): the twRO msgstringtable job names (IDs 1629..1687 and 3019,
//     data/msgstringtable.txt in data.grf); trans / mounted variants of a job
//     take the same name (inference: the table has one line per job);
//  2. title(): the name in datainfo/pcjobname.lub (PCJobNameTable, English in
//     twRO), carried as "title" in appearance_db.json's job table
//     (tools/datagen/build_appearance.py read_job_titles) and set at start-up;
//     roBrowserLegacy shows English names too (src/DB/Monsters/MonsterTable.js,
//     UI/Components/BasicInfo/BasicInfoCommon.js 'job').

#include <cstdint>
#include <map>
#include <string>

namespace job_titles {

[[nodiscard]] const char* chinese(std::uint16_t job);
void set_titles(std::map<std::uint16_t, std::string> titles);
[[nodiscard]] const std::string* title(std::uint16_t job);

// roBrowserLegacy src/DB/Jobs/BabyTable.js: baby jobs, drawn at 4/5 size
// (src/Renderer/Entity/EntityView.js: xSize = ySize = DB.isBaby(job) ? 4 : 5).
[[nodiscard]] bool is_baby(std::uint16_t job);
inline constexpr float baby_size = 4.0f / 5.0f;

} // namespace job_titles
