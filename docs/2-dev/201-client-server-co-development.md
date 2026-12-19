# 201 Client 與 Server 共同開發

一個功能常常兩邊都要改。這份說明兩邊怎麼分工、封包怎麼一起改、怎麼同時開起來測。單獨改一邊時看 [211 Client 開發指南](21-client/211-client-development.md) 或 [221 Server 開發指南](22-server/221-server-development.md)。

## 1. 誰負責什麼

| | Server | Client |
| --- | --- | --- |
| 決定 | 數值、傷害、機率、任務進度、能不能做 | 怎麼畫、怎麼操作、顯示什麼字 |
| 資料 | `ro_server/data/import/`、資料庫 | GRF、`build/` 的資料表 |
| 不做 | 不傳圖片 | 不自己算結果，只送「我想做什麼」 |

兩邊靠同一組編號對上：物品、職業、魔物、技能、特效、任務的 ID。新增內容時先決定編號，兩邊用同一個。

封包的定義只有一份：`protocol/packets.yaml`。C++ 和 C# 的程式都從它產生。

```mermaid
flowchart LR
    Y["protocol/packets.yaml"] --> G["gen_packets.py"]
    G --> CPP["ro_core<br/>packets_gen.hpp／.cpp"]
    G --> CS["RoServer.Protocol<br/>Packets.g.cs"]
    G --> V["protocol/vectors<br/>測試資料"]
    CPP --> T1["ctest"]
    CS --> T2["dotnet test"]
    V --> T1
    V --> T2
```

## 2. 一起加一個封包

先分清楚是哪一種：

- **RO 本來就有的**：號碼、長度、欄位照 rAthena 在 `PACKETVER 20260219` 的定義。
- **本專案自己的**（只有 `ro_server` 會送）：加 `custom: ro_server`，用 rAthena 沒用到的號碼，而且要有設定可以關掉。規則見 [ro_server 自己的封包](22-server/226-custom-packets.md)。

步驟：

1. 在 `protocol/packets.yaml` 加定義：

   ```yaml
   - name: ZC_UPDATE_RANKING_POINT
     id: 0x097e
     dir: s2c          # c2s：client 送；s2c：server 送
     server: map
     length: 12        # 變長寫 -1，長度欄會自動處理
     source: "upstream/rathena/src/map/packets.hpp:1632-1638"
     fields:
       - {name: type, type: u16}
       - {name: points, type: u32}
       - {name: points_total, type: u32}
   ```

2. 產生兩邊的程式：`python tools/datagen/gen_packets.py`。產生的檔案不要手改。
3. Server：在 `ro_server/src/RoServer.Modules.Network/` 處理收到的封包，用 `player.Send(new Zc...)` 送出。
4. Client：加處理函式並登記（[34](21-client/211-client-development.md) §4.1）。
5. 封包位元組的測試資料已經自動產生（`protocol/vectors/`），兩邊的測試都會讀。再到 `ro_server/tests/RoServer.Integration.Tests/` 補一個真的連線收送的測試。
6. 檢查產生的檔案是最新的：`python tools/datagen/gen_packets.py --check`。

這些改動放在同一個 commit。分開送的話，中間的版本兩邊會對不上：client 遇到不認得的封包長度，會直接斷線。

## 3. 同時開起來

三個終端機，都在 repo 根目錄：

```powershell
# 1. 資料庫（開一次就好）
docker compose -f ro_server/docker/compose.yml up -d

# 2. server，開發模式：C# 內容改了會自動重載，並打開管理工具
dotnet run --project ro_server/src/RoServer.Host -- --content-reload --mcp

# 3. client，連 7900，印出封包
dist/ro_client.exe --online --host 127.0.0.1 --port 7900 --trace
```

改了什麼，就重做對應的步驟：

| 改的東西 | 要做的事 |
| --- | --- |
| `ro_server/src/RoServer.Content/` | `dotnet build ro_server/src/RoServer.Content`，大約半秒後自動生效，不用重登 |
| `ro_server/data/import/`、NPC 腳本、其他 C# | 重開 server。Ctrl+C 會先存檔 |
| C++ | 關掉 client，重建，再連 |
| `packets.yaml` | 重新產生，兩邊都重建 |
| `build/` 的資料表、GRF | 重開 client |
| 翻譯表 | 重跑 `build_twro_text.py`，重開 client |

## 4. 用 rAthena 當對照

rAthena 用 6900，`ro_server` 用 7900，兩台可以同時開。同一支 client 只換 `--port`，就能比較同一個動作的結果：

| 現象 | 多半是哪一邊 |
| --- | --- |
| 兩台伺服器上都不對 | client |
| rAthena 正常，`ro_server` 不對 | server。用 `--trace` 比兩邊收到的封包 |
| 封包一樣，畫面不一樣 | 查角色資料或資料表是否不同 |

例如裝備在 `ro_server` 上沒畫出來、在 rAthena 上正常，就是 server 的外觀封包少了欄位，不用去找繪圖程式。

## 5. 自動測試

| 範圍 | 指令 |
| --- | --- |
| 封包定義 | `python tools/datagen/gen_packets.py --check` |
| Client | `ctest --test-dir build -C Release` |
| Server | `dotnet test ro_server/RoServer.slnx -c Debug` |
| 兩邊一起 | `tools/mcp/scenarios/` 的情境腳本：真的開 client、操作、截圖 |

GitHub 上的 workflow 只能手動觸發，送 PR 前請在自己電腦跑完。

## 6. 一個功能從頭到尾

1. **查規則**：看 rAthena 原始碼、[研究索引](../5-research/README.md)、遊戲內的實際情況。把結論和出處寫進 `docs/`。
2. **決定介面**：需要哪些封包和編號。已有的就用已有的。
3. **先做 server**，用整合測試確認封包內容和時機。
4. **再做 client**，用 `--trace` 確認收到，然後看畫面。
5. **兩邊一起測**，截圖檢查。
6. **更新文件**：功能文件、索引、使用手冊。
7. 一個功能一個分支，commit message 用 `feat:`、`fix:`、`docs:` 這類開頭。

劇情類的功能另外有一份完整的例子：[231 新增劇情流程](23-story/231-adding-story-quests.md)。

[回操作手冊](../1-guide/README.md)
