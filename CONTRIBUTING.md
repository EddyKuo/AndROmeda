# 參與貢獻

歡迎回報問題、送 pull request，特別歡迎一起修翻譯。

## 翻譯

rAthena 送來的 NPC 對話、NPC 名、怪物名和系統訊息都是英文，client 會查表換成繁體中文。這些表在 `tools/twro_text/tables/`，大部分是 AI 先翻、再人工抽查，一定還有不通順或譯錯的地方。

### 格式

每個 `.tsv` 檔開頭的 `# source:` 註明英文出自哪個 rAthena 腳本。之後每列三欄，用 Tab 分隔：

```text
類型	英文原文	中文
say	[Lady]	[太太]
```

- **類型**：`say`、`menu`、`talk`、`sys`、`name`、`mobname`、`term` 等。
- **英文原文**：rAthena 腳本裡的字串，**不要改**，client 靠它比對。
- **中文**：要修的是這一欄。

規則：

- `\n` 是換行，`{*}` 是程式會填進去的數字或名字，`^RRGGBB` 是顏色碼。這三種的數量要和英文一樣。
- `{keep}` 表示保留原文，例如 NPC 講的外星話。
- 人名、地名、職業名、道具名照 twRO 官方寫法。不確定的話，在 PR 裡寫出來。
- 用台灣的用語和全形標點。

### 改完之後

```sh
python tools/twro_text/twro_text_check.py --strict tools/twro_text/tables/你改的檔案.tsv
```

它會檢查 `{*}` 和色碼的數量、有沒有留英文、有沒有簡體字。整套重新產生的步驟見 [342-twro-text-all.md](docs/3-features/34-text/342-twro-text-all.md) §5。

PR 一次改一個主題（例如「普隆德拉的 NPC」）比較好審。

## 程式

- 先看開發指南：[Client](docs/2-dev/21-client/211-client-development.md)、[Server](docs/2-dev/22-server/221-server-development.md)、[共同開發](docs/2-dev/201-client-server-co-development.md)、[新增劇情](docs/2-dev/23-story/231-adding-story-quests.md)。
- Client 是 C++20，用 CMake 建置，步驟見 [README](README.md#2-從原始碼建置)。
- 送 PR 前先跑：
  ```sh
  cmake --build build --config Release
  ctest --test-dir build -C Release
  build/ro_client/Release/ro_client.exe --list-modules --check ro_client/tests/modules_expected.txt
  build/ro_client/Release/ro_client.exe --list-handlers --check ro_client/tests/packet_handlers_expected.txt
  ```
- 改到 `ro_server/` 時另外跑 `dotnet test ro_server/RoServer.slnx -c Debug`。
- 封包照目標 PACKETVER（20260219）的 rAthena 定義，不要照猜的。
- 參考其他專案時，在註解寫出處（檔案路徑）。從其他專案搬程式碼，要確認授權相容 GPL-3.0，並更新 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
- commit message 用 Conventional Commits（`feat:`、`fix:`、`docs:`……）。

## 不能放進 repo 的東西

Gravity 的遊戲檔和從它們做出來的東西都不能 commit，包括：

- GRF；
- 圖片、地圖、音效、lub；
- HD 材質包；
- 從 GRF 產生的資料表。

`assets/`、`build/`、`dist/` 已經在 `.gitignore` 裡。說明文件需要的截圖放 `docs/images/`，數量盡量少。
