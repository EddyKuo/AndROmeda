# Third-party notices

This project is licensed under the GNU General Public License, version 3 or (at
your option) any later version (see [LICENSE](LICENSE)). Parts of it are
derived from, or ported from, the projects below. Their licences and notices
are kept here.

No Ragnarok Online game data is included. Ragnarok Online is a trademark of
Gravity Co., Ltd.; this is an unofficial fan project, not affiliated with or
endorsed by Gravity or the twRO operator. Users supply their own game files.

## Derived from GPL-3.0 projects

### roBrowserLegacy

<https://github.com/MrAntares/roBrowserLegacy> (based on roBrowser by Vincent
Thibault, <http://www.robrowser.com/>), GNU GPL v3. Reference commit
`2f9a9d6`.

Ported (translated from JavaScript/GLSL to C++/GLSL, then modified):

- `ro_core/src/str.cpp` (`str_pose`) — `src/Renderer/Effects/StrEffect.js`
- `ro_client/src/effects/prim_effects.cpp` — `src/Renderer/Effects/EffectPrimSim.js` and related effect classes
- `ro_client/src/effects/func_effects.cpp` — `src/Renderer/Effects/CasterMarks.js` and other effect handlers named in its comments
- `ro_client/src/effects/level99_bubble.cpp` — `src/Renderer/Effects/Level99Bubble.js`
- `ro_client/src/render/map_water.cpp` (water shader) — `src/Renderer/Map/Water.vs`, `Water.fs`
- `ro_client/src/effects/entity_fx.*`, `ro_client/src/windows/coverage_extras.*` — packet handlers modelled on the JavaScript ones

Generated from its data tables:

- `ro_client/src/skills/skill_action_table.inc` — `src/DB/Skills/SkillAction.js` (`tools/datagen/gen_skill_action.py`)
- `ro_client/src/world/weapon_action_table.inc` — `src/DB/Jobs/WeaponAction.js` (`tools/datagen/gen_weapon_action.py`)
- `ro_client/src/render/entity_shadow.cpp` — `src/DB/Monsters/ShadowTable.js`
- `ro_client/src/world/emotions.hpp` — `src/DB/Emotions.js`
- `ro_client/src/weather/` map tables — `src/Renderer/Effects/WeatherEffect.js`

Many other source comments cite roBrowserLegacy files for behaviour (what a
packet or window does); those parts are this project's own code.

### rAthena

<https://github.com/rathena/rathena>, GNU GPL v3. Reference commit `1c33058`.

- `tools/twro_text/tables/*.tsv` — the English column is the text of
  rAthena's NPC scripts (`npc/**`) and `conf/msg_conf/map_msg.conf`; the
  Chinese column is this project's translation.
- `protocol/packet_lengths_20260219.txt` — packet sizes measured from rAthena's
  packet headers (`tools/datagen/gen_packet_lengths.py`).
- `ro_server/` — a C# port of rAthena's login, char and map servers (Renewal).
  Most of `ro_server/src` (game rules, packet handlers, script engine, GM
  commands, constants) is translated from `src/**` and then modified; the files
  cite the rAthena source they follow. All of `ro_server/`, including files
  without a licence line of their own, is distributed under this project's GPL.
- `ro_server/tests/**` and `ro_server/tools/gate/**` — expected values, script
  digests, NPC names and menu texts taken from rAthena's sources and NPC
  scripts; `rathena-disasm-fileline.patch` is a patch against
  `src/map/script.cpp`.
- `protocol/packets.yaml`, `protocol/vectors/` — packet layouts follow rAthena's
  packet headers.
- In the C++ client, rAthena is a behaviour reference (paths, skills, packets)
  cited in comments; that code is this project's own.

### Other GPL projects used as references only

Hercules (GPL-3.0), OpenKore (GPL-2.0), WARP (GPL-3.0) and open-midgard
(GPL-3.0) were read for behaviour and protocol facts. No code was copied from
them.

## Ported from MIT / Apache-2.0 projects

### rustnarok-client

<https://github.com/kindraywind/rustnarok-client>, MIT OR Apache-2.0 (used
under MIT). Reference commit `a44ffce`.

- `ro_core/src/gr2.cpp`, `gr2_bink.cpp`, `gr2_coder.hpp`, `gr2_oodle0.cpp`, `ro_core/include/ro/gr2.hpp`
- `ro_core/src/rsm_mesh.cpp` (parts)
- `ro_client/src/effects/fx_prims/`, `fx_procedural.*`, `fx_proc_types.hpp`
- `ro_client/src/audio/ambient_sound.*`
- `ro_client/src/world/mount_body.hpp`, `all_riding_bodies.inc`
- `ro_client/src/windows/family_data.*` (`shout_text`)
- `tools/datagen/gen_packet_lengths.py` (method)

```text
MIT License

Copyright (c) 2026 The rustnarok-client contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### korangar

<https://github.com/vE5li/korangar>, MIT, Copyright (c) 2023 Lucas Pütz. Used
for file-format references; no code copied.

## Libraries

Fetched or found at build time; not stored in this repository.

| Library | Licence | Notes |
| --- | --- | --- |
| SDL3 | zlib | <https://libsdl.org> |
| zlib | zlib | <https://zlib.net> |
| nlohmann/json | MIT | <https://github.com/nlohmann/json> |
| stb (stb_image, stb_image_write, stb_truetype) | MIT or Public Domain | <https://github.com/nothings/stb> |
| cgltf (ro_city) | MIT | <https://github.com/jkuhlmann/cgltf> |
| Dear ImGui (ro_city_viewer) | MIT | <https://github.com/ocornut/imgui> |
| dr_libs (dr_mp3) | Unlicense or MIT-0 | <https://github.com/mackron/dr_libs> |
| libwebp (optional) | BSD-3-Clause, with a patent grant | <https://chromium.googlesource.com/webm/libwebp> |
| Lua 5.1.5 (tools only) | MIT | `lundump.c` is patched at build time (`tools/CMakeLists.txt`) |
| Qt 6 (ro_studio) | LGPL-3.0 | dynamically linked; the Qt DLLs can be replaced |
| YamlDotNet (ro_server) | MIT | <https://github.com/aaubry/YamlDotNet> |
| Npgsql (ro_server) | PostgreSQL Licence | <https://github.com/npgsql/npgsql> |
| Dapper (ro_server) | Apache-2.0 | <https://github.com/DapperLib/Dapper> |
| DbUp (ro_server) | MIT | <https://github.com/DbUp/DbUp> |
| ModelContextProtocol C# SDK (ro_server) | Apache-2.0 | <https://github.com/modelcontextprotocol/csharp-sdk> |
| Textual, Rich, Typer, Pydantic, ruamel.yaml (ro_agent) | MIT | installed from PyPI; the packaged ro-agent carries their licence texts in `licenses/` |
| Python (packaged ro_agent) | PSF-2.0 | `ro_agent/packaging/licenses/Python-libraries.txt` |
| xunit, Testcontainers, coverlet, Microsoft.NET.Test.Sdk (ro_server tests only) | Apache-2.0 (xunit), MIT | not shipped with the server |

Binary releases should ship the licence texts of these libraries next to the
executables.
