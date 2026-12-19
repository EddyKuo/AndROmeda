# 501 研究過的 Repo 與版本紀錄

> 用途：記錄每次 review 時各 repo 的確切版本。之後上游更新時，用這裡的 commit 當基準，比對有哪些變更，再決定哪些 `docs/` 需要更新。
>
> 規則：每次 `git pull` 並更新完 docs 之後，在 §3 新增一列，並更新 §1 的「目前基準」。

## 1. 目前基準（最近新增 2026-12-06，2026-12-08 搬移時核對）

| 資料夾 | 上游 | 分支 | 基準 commit（完整 hash） | commit 日期 | tag／版本 | 對應的 docs |
|---|---|---|---|---|---|---|
| `upstream/rathena/` | https://github.com/rathena/rathena | `master` | `1c3305835acb7387463b9e1395c2b58082bc8a1b` | 2026-12-02 | — | [servers/rathena](55-upstream/556-rathena/README.md) |
| `upstream/Hercules/` | https://github.com/HerculesWS/Hercules | `stable` | `6af607094184ca6711a5506d5a51bb37af7f5966` | 2026-11-12 | `v2026.10+2` | [servers/hercules](55-upstream/557-hercules/README.md) |
| `upstream/openkore/` | https://github.com/OpenKore/openkore | `master` | `da7c87dfb0b5dfb3863c37e7ca436df43540224a` | 2026-12-03 | — | [bots/openkore](55-upstream/558-openkore/README.md) |
| `upstream/roBrowserLegacy/` | https://github.com/MrAntares/roBrowserLegacy | `master` | `2f9a9d6cf5b04a8ac7a44077080772046e15bcb7` | 2026-11-13 | package.json `2.0.0` | [clients/roBrowserLegacy](55-upstream/551-roBrowserLegacy/README.md) |
| `upstream/WARP/` | https://github.com/Neo-Mind/WARP | `rock_win32` | `9b1173e9e4e135c68e150704f01186ab5e763acd` | 2026-05-07 | — | [clients/WARP](55-upstream/552-WARP/README.md) |
| `upstream/ragnarokresearchlab.github.io/` | https://github.com/RagnarokResearchLab/ragnarokresearchlab.github.io | `main` | `00ae60fbf53713081c36f77b35962dcf022c92e6` | 2025-08-01 | — | [research/ragnarokresearchlab](55-upstream/559-ragnarokresearchlab/README.md) |
| `upstream/open-midgard/` | https://github.com/Sziadan/open-midgard | `main` | `b750963e117bf7014198000d68e132fbc16559e2` | 2026-12-04 | `v0.0.9-4` | [clients/open-midgard](55-upstream/553-open-midgard/README.md) |
| `upstream/rustnarok-client/` | https://github.com/kindraywind/rustnarok-client | `main` | `a44ffce34282335221497750dbbd5e8cb7bb5e4f` | 2026-12-06 | `v0.6.1-2` | [clients/rustnarok-client](55-upstream/554-rustnarok-client/README.md) |
| `upstream/korangar/` | https://github.com/vE5li/korangar | `main` | `639eaabfeb6901b68697739ea84f7375e4c26783` | 2026-10-22 | `v0.1.1-20260220` 之後 | [clients/korangar](55-upstream/555-korangar/README.md) |

### 每個 repo 更新時要特別注意的檔案

更新後，下列檔案只要有變動，就代表 [106-version-matrix.md](../1-guide/106-version-matrix.md) 或 client／server 研究可能需要跟著改：

| repo | 關鍵檔案 | 影響的 docs |
|---|---|---|
| rathena | `src/config/packets.hpp`（預設 PACKETVER）、`src/map/packets.hpp`、`packets_struct.hpp`、`clif_packetdb.hpp`、`clif_shuffle.hpp`、`clif_obfuscation.hpp`、`conf/battle/feature.conf` | version-matrix §1、§2.1、§4；client-research/02 |
| Hercules | `src/common/mmo.h`（預設 PACKETVER）、`src/map/packets*.h`、`src/common/packets/`、`src/map/messages_*.h`、`CHANGELOG.md` | version-matrix §1、§4；client-research/01、02 |
| openkore | `src/Network/{Receive,Send}/kRO/`（新增的 client 類別）、`tables/servers.txt`、`README.md`（官方服的狀態表） | version-matrix §1、§4；bots/openkore/client-facing-notes |
| roBrowserLegacy | `src/Network/PacketVersions.js`、`PacketCrypt.js`、`src/Loaders/`、各 `AGENTS.md` | version-matrix §4；client-research/03、05 |
| WARP | `Patches.yml`、`Scripts/Init/*.mjs`、`Scripts/Patches/`、`Inputs/PacketKeyMap.yml`、`CHANGELOG.md` | clients/WARP/patches-catalog、client-facing-notes |
| ragnarokresearchlab | `docs/**` | research/ragnarokresearchlab/、open-questions |
| open-midgard | `PACKET_VERSION_ALIGNMENT.md`、`src/network/`、`README.md` | clients/open-midgard |
| rustnarok-client | `README.md` 的 Packet versions 一節、`docs/`、`AGENTS.md` | clients/rustnarok-client |
| korangar | `ragnarok-packets/`、`ragnarok-formats/`、`wiki/` | clients/korangar |

## 2. 怎麼比對更新

```sh
cd "$(git rev-parse --show-toplevel)"   # repo 根目錄

# 1) 更新遠端追蹤分支並查看各 repo 的 upstream refs
git submodule foreach 'git fetch -q origin && git branch -r'

# 2) 列出某 repo 從基準之後的 commit 和變動檔案（以 rathena 為例，基準 hash 取自 §1）
git -C upstream/rathena log --oneline 1c3305835acb..origin/master
git -C upstream/rathena diff --stat 1c3305835acb origin/master

# 3) 只看關鍵檔案有沒有變
git -C upstream/rathena diff --stat 1c3305835acb origin/master -- src/config/packets.hpp src/map/packets.hpp src/map/clif_packetdb.hpp

# 4) 找新增的 PACKETVER 條件（判斷有沒有支援新 client）
git -C upstream/rathena diff 1c3305835acb origin/master | grep -E '^\+.*PACKETVER.*20[0-9]{6}'

# 5) 確認要更新後再 pull
git -C upstream/rathena merge --ff-only origin/master
```

## 3. 更新紀錄

| 日期 | repo | 從（commit） | 到（commit） | 主要變更 | 已更新的 docs |
|---|---|---|---|---|---|
| 2026-12-03 | 初始六個 repo | — | `git ls-tree 806e405` | 第一次 review | 初版文件 |
| 2026-12-04 | rathena | `e4bde2b65e52` | `1c3305835acb` | 4 個 commit：DNSBL 從 login-server 移到 `src/common/socket.cpp`，設定從 `conf/login_athena.conf` 的 `use_dnsbl` 改為 `conf/packet_athena.conf` 的 `dnsbl_enabled`；移除 sorbs.net、tor.ahbl.org。§1 關鍵檔案與 PACKETVER 都沒變 | servers/rathena/config.md |
| 2026-12-04 | openkore | `c8f81e875960` | `da7c87dfb0b5` | 5 個 commit：聊天室擁有者與角色、gather 距離 0、cart keep、自動購買確認的修正（`src/AI/CoreLogic.pm`、`src/Network/Receive.pm`）。沒有新增 client 類別，`tables/servers.txt` 沒變 | 無需更新 |
| 2026-12-06 | open-midgard、rustnarok-client、korangar | — | 見 §1 | 使用者要求列入參考，以 submodule 加入，當作唯讀參考 | README.md、501-repos.md、502-references.md、clients/ 三個新資料夾 |
| 2026-12-08 | 九個 repo | 見 §1 | 見 §1 | 從根目錄移到 `upstream/`，固定 commit 相同 | － |
