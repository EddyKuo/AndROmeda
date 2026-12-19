// Dumps the constants rAthena's script_hardcoded_constants() registers, in order,
// as name<TAB>value<TAB>is_parameter<TAB>deprecated<TAB>replacement.
// Used to check RoServer.Scripting.Rathena.CppConstantReader (ConstantTests).
//
// Regenerate (inside the reference rAthena container, nothing is written to upstream/):
//   docker cp constdump.cpp ro-research-server-rathena-1:/tmp/constdump.cpp
//   docker exec ro-research-server-rathena-1 sh -c 'cd /tmp && g++ -std=gnu++17 -DPACKETVER=20260219 \
//     -DPCRE_SUPPORT -I/build/src/common -I/rathena/3rdparty/libconfig -I/rathena/3rdparty/yaml-cpp/include \
//     -I/rathena/src -I/usr/include/mysql -I/rathena/3rdparty/rapidyaml/src \
//     -I/rathena/3rdparty/rapidyaml/ext/c4core/src constdump.cpp -Wl,--unresolved-symbols=ignore-all \
//     -o constdump && ./constdump > constants.tsv'
//   docker cp ro-research-server-rathena-1:/tmp/constants.tsv build/script-check/rathena-constants.tsv
#include <cstdio>
#include <map/script.hpp>
#include <map/achievement.hpp>
#include <map/atcommand.hpp>
#include <map/battle.hpp>
#include <map/battleground.hpp>
#include <map/cashshop.hpp>
#include <map/channel.hpp>
#include <map/chat.hpp>
#include <map/chrif.hpp>
#include <map/clan.hpp>
#include <map/clif.hpp>
#include <map/date.hpp>
#include <map/elemental.hpp>
#include <map/guild.hpp>
#include <map/homunculus.hpp>
#include <map/instance.hpp>
#include <map/intif.hpp>
#include <map/itemdb.hpp>
#include <map/log.hpp>
#include <map/mail.hpp>
#include <map/map.hpp>
#include <map/mapreg.hpp>
#include <map/mercenary.hpp>
#include <map/mob.hpp>
#include <map/npc.hpp>
#include <map/party.hpp>
#include <map/path.hpp>
#include <map/pc.hpp>
#include <map/pc_groups.hpp>
#include <map/pet.hpp>
#include <map/quest.hpp>
#include <map/storage.hpp>
#undef script_set_constant
static void dump_const(const char* name, long long value, const char* cname, bool param, bool depr) {
	printf("%s\t%lld\t%d\t%d\t%s\n", name, value, param ? 1 : 0, depr ? 1 : 0, cname ? cname : "");
}
#define script_set_constant(n, v, p, d) dump_const(n, (long long)(v), nullptr, p, d)
#define script_set_constant_(n, v, c, p, d) dump_const(n, (long long)(v), c, p, d)
int main() {
#include <map/script_constants.hpp>
	return 0;
}
