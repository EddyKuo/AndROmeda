# 427 V2 腳本反組譯比對（M0-9）

2026-12-11 做的 PRD §9.4 V2：讓 rAthena 和我們移植的解析器各自編譯 Renewal 全部 NPC 腳本，逐條比對反組譯。結果是 9358 個 `script`／`function` 定義全部相同，差異 0，解析器不用改。PRD 見 227 號 §9.4（未公開）。

## 結果

| 項目 | 數字 |
| --- | --- |
| rAthena 印出的 NPC 區塊（檔名在 `npc/` 底下） | 9358 |
| 我們的 `script`＋`function` 定義（`duplicate` 不會重新編譯，不算） | 9358 |
| 對上的定義（同一個「檔名:行號」） | 9358，只在一邊出現的 0 |
| 正規化後反組譯不同的定義 | 0 |
| 不做名稱大小寫正規化時不同的定義 | 9，全部是 `.@hp` 和 `.@HP` 的拼法差異，見下方 |

rAthena 版本是 `upstream/rathena` 的 `1c33058`，載入的是原版 `npc/re/scripts_main.conf` 和 `conf/map_athena.conf` 的 `npc:` 行，沒有掛本機測試 NPC。rAthena 的「Done loading」是 24169 個 NPC，跟 `ScriptCheckTests.EveryRenewalFileParses` 扣掉測試 NPC 後的數字相同。我們這側用 `ScriptCheck.Load(rathenaRoot, null)`，載入順序相同。

## 做法

### rAthena 側

- 映像：`ro_server/docker/rathena-disasm.Dockerfile`。build context 直接用 `upstream/rathena`（PRD F10，不複製檔案），只編 `map-server`，加 `-DCMAKE_CXX_FLAGS=-DDEBUG_DISASM`。映像名 `ro-disasm-rathena:1c33058`。
- patch：`ro_server/tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-fileline.patch`，在映像建置時套用，`upstream/` 工作樹不動。內容只有兩處：
  1. 每段反組譯前多印一行 `@@DISASM <file>:<line>`。這裡的 file 和 line 是傳給 `parse_script` 的參數，NPC 的來源在 `upstream/rathena/src/map/npc.cpp:4423`（script）和 `:5176`（function）。
  2. `upstream/rathena/src/map/script.cpp:2645` 的 `strlen(script_buf + i)` 補上 `(const char*)` 轉型。原版開了 `DEBUG_DISASM` 會編譯失敗（`invalid conversion from 'unsigned char*' to 'const char*'`），印出的內容不受影響。
- 執行：`ro_server/docker/compose.disasm.yml`（compose 專案名 `ro-disasm`）會起一個用完即丟的 MariaDB（資料放 tmpfs，只灌 `main.sql`、`logs.sql`）和 map-server。不開任何連接埠，也不碰 `server/` 底下的 rathena 容器。map-server 要先連上資料庫才會載入腳本（`upstream/rathena/src/map/map.cpp:5405` 的 `map_sql_init` 連不上就結束）。char-server 不需要，連不上只會一直重試。
- 輸出：map-server 的 stdout 先寫到容器裡的 `/tmp/map-server.log`，跑完再 `docker cp` 出來。不用 `docker logs`，因為 json log driver 會把腳本字串裡非 UTF-8 的位元組換掉。也不直接寫到 Windows 的掛載目錄，逐行寫太慢。

### 對應到定義

用 patch 印的「檔名:行號」對應。我們這側的鍵是 `NpcDefinition.File`＋`Line`，script 和 function 都是定義開頭那一行。rAthena 的 script 用的是 `{` 所在行，但 `npc_parse_script` 要求 `,{` 跟定義寫在同一行，所以兩者相同。

PRD 原本要先試「照載入順序對齊」。實際輸出顯示這個方法也行得通：rAthena 一共印 40186 段，前 29624 段是物品、組合、隨機選項、寵物、狀態、成就的 YAML 腳本，第 29625～38982 段是 NPC，順序跟我們的 9358 段完全一樣，最後是 `questinfoparsing`。不過沒有 patch 的話，只能靠數區塊來找 NPC 段的起點，所以還是保留 patch。

### 正規化

| 規則 | 原因 |
| --- | --- |
| 拿掉行尾的 `CL_CLL`（`\x1b[K`） | `upstream/rathena/src/map/script.cpp:2650` 每行都會印。這次的 log 裡一個都沒有（推論：輸出不是終端機時，rAthena 的 console 輸出會濾掉控制碼） |
| `C_NAME` 後面的名稱轉小寫 | 名稱查表不分大小寫，`get_str` 印的是第一次見到的拼法，所以跟之前載入過哪些東西有關。rAthena 會先編譯約 3 萬段 YAML 腳本，`.@hp` 第一次出現在 `db/re/item_db_equip.yml` 的物品腳本；我們只載 NPC，第一次見到的是 NPC 裡的 `.@HP`。這 9 個定義只差在拼法 |
| 區塊以第一個 `C_NOP` 行結束 | `parse_script` 一定會在最後補一個 `C_NOP`（`upstream/rathena/src/map/script.cpp:2585`）。字串裡有換行時，換行後那一段也算在區塊內 |

實作在 `ro_server/src/RoServer.Scripting/ScriptDisassemblyDump.cs`，反組譯本身用的是移植的 `ro_server/src/RoServer.Scripting/Rathena/Disassembler.cs`。

## 自動檢查（不需要 docker）

- fixture：`ro_server/tests/RoServer.Scripting.Tests/Fixtures/rathena-disasm-digest.txt`，約 210 KB。每個檔一行，格式是 `檔名<TAB>行號=雜湊 行號=雜湊 …`，雜湊取正規化後區塊 SHA-256 的前 16 個十六進位字元。只存雜湊，不存 rAthena 的反組譯文字。
- 測試：`RoServer.Scripting.Tests.RathenaDisassemblyTests.EveryDefinitionMatchesRathena` 會載入全部 NPC，算出我們的雜湊後跟 fixture 比對：不同的、只在一邊出現的都必須是 0。另外 `RathenaLogBlocksAreSplitAtHeaderAndNop` 檢查 log 怎麼切成區塊。

## 重新產生

`upstream/rathena` 更新或解析器有改動時（閘門 G-S2）：

```powershell
# 1. 建映像並執行（DISASM 輸出放 F:，D: 空間不夠）
cd ro_server/docker
docker compose -f compose.disasm.yml build map
docker compose -f compose.disasm.yml up -d
# 等 log 出現 "Server is 'ready'"（這次約 5 分鐘），之後 map-server 會一直重試連 char-server，不用理會
docker exec ro-disasm-map-1 grep -ac "listening on port" /tmp/map-server.log
docker exec ro-disasm-map-1 grep -ac "@@DISASM npc/" /tmp/map-server.log
docker cp ro-disasm-map-1:/tmp/map-server.log <work>/m0-9/out/map-server.log
docker compose -f compose.disasm.yml down

# 2. 比對並重寫 fixture（ro_server 目錄下）
$env:RO_DISASM_OUT = '<work>/m0-9/cmp'
$env:RO_DISASM_RATHENA_LOG = '<work>/m0-9/out/map-server.log'
$env:RO_DISASM_WRITE_DIGEST = '1'
dotnet test tests/RoServer.Scripting.Tests --filter "FullyQualifiedName~WriteDumpsWhenAsked" --logger "console;verbosity=detailed"
```

也可以改用 `ro_server --script-disasm OUTDIR --rathena-log FILE [--digest FILE]`，有差異時結束碼是 1。兩種方式都會在輸出目錄寫出 `ours.txt`、`ours-exact.txt`（不轉小寫）、`rathena.txt`、`diff.txt`。log 約 94 MB。

## 還沒做

- 物品腳本抽樣（PRD V2「通過條件」裡的 `item_db` `Script` 欄位）：rAthena 的 log 已經有這些區塊（`db/re/item_db_*.yml` 約 2 萬段），但印出的行號是 rapidyaml `getLineNumber` 算的。例如 `db/re/item_db_equip.yml:70178` 這段，實際的 `Script: |` 在第 70169 行，兩者對不上（推論：行號基準跟編輯器不同），要先弄清楚怎麼換算，或改用內容雜湊做多重集合比對。
- 本次 `ro_server --script-disasm` 開關沒辦法實際執行一次確認：當時 `RoServer.Core` 有其他人正在改，編譯不過。同樣的程式碼已經透過測試裡的 `WriteDumpsWhenAsked` 跑過。
