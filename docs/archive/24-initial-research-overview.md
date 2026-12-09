# 24 原 README 的早期研究摘要與上游操作筆記

2026-12-08 歸檔，來源為整理前的根目錄 README。文中的封包支援與工具命令反映當時筆記。現行版本和自研操作見 [版本矩陣](../project/version-matrix.md) 與 [工具手冊](../guides/12-tools-usage.md)。上游操作命令適用於個人複本。

## 2. 各專案之間的關係

```
            官方 client（Ragexe／RagexeRE／Zero）
              │ WARP 修補 exe       ▲ RRL 逆向檔案格式和渲染
              ▼                     │
   ┌─────── client 端 ──────────────┴──────────┐
   │ 官方 exe（修補後）  roBrowserLegacy  openkore │
   └──────────────┬─────────────────────────────┘
                  │ RO 協定（PACKETVER = client 建置日期）
   ┌──────────────▼─────────────────────────────┐
   │ 伺服器端：rathena／Hercules（官方是 Aegis，未公開） │
   └─────────────────────────────────────────────┘
```

- **PACKETVER**（client 的建置日期，`YYYYMMDD`）是整個系統的主軸。封包 ID、長度、欄位、混淆 key 都跟著它變：
  - 伺服器在編譯期固定一個 PACKETVER。
  - roBrowser 在執行期切換。
  - openkore 用 serverType 類別鏈對應。
  - WARP 從 exe 判斷版本。
- 四個實作的封包支援最新的共同版本是 **2021-11-03 RagexeRE**，見 [client-research/01](../research/client-research/01-client-landscape.md)。
- rathena 的預設版本 20211103 不是它支援的上限：原始碼的封包定義到 Main 20250402，社群也在用 rathena 搭配 2025-06 到 2026-01 的 Ragexe。不過新封包有缺漏，而且兩邊都要關掉封包加密。
- **server 和 client 的版本必須對應**。各專案的目前版本、建議組合、設定方式和檢查清單，見 [docs/project/version-matrix.md](../project/version-matrix.md)。

## 4. 重點發現摘要

### Client

- **封包 ID 混淆**：只針對 client 送往 map-server 的 opcode，用三把 key 加 LCG 遞推，四個實作的演算法一致。2018-03 以後的 client，key 為 0 或不加密。WARP 對新版 login／char 封包的推論和伺服器端說法不同，需要實測。
- **ACT 動畫 tick**：RRL 實測是 24 ms，roBrowser 用 25 ms，rathena 的文件也寫實際是 24 ms。
- **還沒有文件的格式**：RSM、STR、LUB、EZV 在 RRL 都沒有文件，只能參考 roBrowser 的 loader。exe 內硬編碼的特效表現，是目前最大的空白。
- **硬編碼的 client 行為**（從 WARP 的 patch 可以看出）：
  - 職業 ID 範圍 0–44 和 4001+
  - 頭飾 ViewID 上限為 1000、2000 或 3000，依年份而定
  - 依地圖名稱決定的天氣
  - 登入位址：2018-11 以後的 client 寫死 `127.0.0.1:6900`，2020-06 以後寫死 `kro-agency.ragnarok.co.kr`
- 完整內容見 [docs/research/client-research](../research/client-research/README.md)。

### Server

- **共同點**：rathena 和 Hercules 同出 eAthena，都是 login、char、map 三個程序，再加一個 HTTP 服務。
- **差異**：
  - 資料庫：rathena 用 YAML，Hercules 用 libconfig。
  - 擴充方式：rathena 在原始碼裡用 custom 插入點，Hercules 有 HPM 外掛和 hook。
  - 預設 client：rathena 是 RE 20211103，Hercules 是 Main 20190530。
- **和官方 Aegis 的差距**：
  - tick：Aegis 推測是 20 ms，模擬器的怪物 AI 每 100 ms 更新一次。
  - 移動：Aegis 是先抵達目標格、再播動畫。
  - 範圍判定：伺服器端是方形，client 端是圓形。
- 完整內容見 [docs/research/server-research](../research/server-research/README.md)。

## 5. 常用指令

以下指令都取自各 repo 的檔案和 CI 設定。執行時會在各 repo 內產生建置產物，所以要在 repo 外操作，或事後清乾淨。

### rathena

```sh
./configure --enable-packetver=20211103 [--enable-prere=yes]   # autotools
make server            # common login char map web import
make tools             # csv2yaml yaml2sql yamlupgrade mapcache map-server-generator
./athena-start start   # 啟動全部伺服器（stop / restart / watch 等）

# CMake，不能在原始碼目錄內建置
mkdir build && cd build && cmake -G"Unix Makefiles" -DINSTALL_TO_SOURCE=ON -DCMAKE_BUILD_TYPE=RelWithDebInfo .. && make install
```

### Hercules

```sh
. ./setup_env.sh                       # 準備 Conan 2 並設定 CMake 到 build/
cmake -B build -S . -DCMAKE_PROJECT_TOP_LEVEL_INCLUDES=cmake_modules/conan_provider.cmake \
      -DPACKETVER=20190530 [-DENABLE_PACKETVER_RE=ON] -DENABLE_TESTING=ON
(cd build && make -j && make plugins && make tests && make install)
./map-server --load-plugin mapcache --rebuild-mapcache
```

### roBrowserLegacy（Node 版本見 `.nvmrc`）

```sh
npm install
npm run dev                 # Vite 開發伺服器，開 demo.html
npm test                    # vitest run
npx vitest run tests/loaders/<file>.test.js   # 只跑單一測試檔
npm run ci                  # lint 加上 format:check
npm run build:all           # 用自製 builder 建出所有 app
node wsproxy.js             # 瀏覽器需要的 TCP 轉 WebSocket proxy
```

### openkore

```sh
make                      # 用 SCons 3.1.2（repo 內附）編譯 XSTools
make test                 # cd src/test && perl unittests.pl
perl src/test/unittests.pl FieldTest   # 只跑單一測試（要在 src/test/ 內執行）
perl openkore.pl
```

### ragnarokresearchlab.github.io

```sh
npm ci && npm start       # Docusaurus 本機預覽
```

### WARP

只能在 Windows 上執行（`win32/` 內是預先編好的 binary）。使用方式見 [docs/research/clients/WARP/usage.md](../research/clients/WARP/usage.md)。

## 6. 注意事項

- 官方 client 的資源（GRF、exe）有版權，不在這些 repo 裡。
- 各官方伺服器都有反外掛。openkore 自述目前所有官方服都無法使用；修改 client 或連線官方服，可能違反服務條款。研究以私服和本機環境為前提。
