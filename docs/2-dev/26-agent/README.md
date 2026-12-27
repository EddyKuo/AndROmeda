# docs/2-dev/26-agent

本分類規劃的 **RO Agent**（`ro-agent`）是透過本機 IPC 操作 `ro_client` 的外部程序，玩家可在遊戲視窗看到角色行動。直接連線到伺服器的無頭測試工具 `ro_bot` 見 [259 伺服器測試工具](../25-programs/259-server-test-tools-design.md)。

第一階段 261～267 涵蓋單一 Client 的 IPC 與 Python Agent，v0.1～v1.0 都已實作，並在本專案的 `ro_server` 上實測過主要流程（[267](267-python-agent-implementation.md)）。玩家怎麼安裝和使用看 [ro_agent/README](../../../ro_agent/README.md)。

| 編號 | 文件 | 內容 |
| --- | --- | --- |
| 261 | [Client Game API 設計與實作契約](261-client-game-api.md) | 本機 `127.0.0.1` NDJSON IPC、增量快照、操作票據、輸入來源仲裁、名稱／尋路查詢與相容性 |
| 262 | [Client 外掛平台與生命週期設計](262-client-plugin-platform.md) | 方案 B 獨立子程序管理、`plugin.json`、細分權限與控制租約、代繪面板、Attach 除錯與交付順序（P0～P8） |
| 263 | [RO Client 自動遊玩外掛設計與實作規格](263-client-agent.md) | 外部 `ro-agent` 程序：練功、MVP、移動、喝水、撿物、補給對帳與手動接管（A0～A7）。§16 是目前的停止原因與已知限制 |
| 264 | [職業成長打法與可設定戰鬥策略](264-agent-job-profiles.md) | 20 條職業路線、技能選擇、角色能力查核與 `jobs/*.yaml` 流派模組 |
| 265 | [Agent 可修改 YAML 設定檔規格與 OpenKore 對照範本](265-agent-control-files.md) | ro-agent 資料夾裡有什麼（§2.1）、一個方案一個檔案的寫法（§2.2）、所有欄位、JSON Schema 防呆、中文名解析與熱重載。帳密檔、瞬移找怪在 §5.6～§5.7 |
| 266 | [Client 外掛 IPC 協定與驗收案例](266-plugin-ipc-protocol.md) | 本機 NDJSON 契約、能力協商、重連與失敗復原。欄位、操作與代碼表在 §13～§15 |
| 267 | [RO Agent 第一版 Python 實作與 Console 設計](267-python-agent-implementation.md) | Textual、Mock、Replay、IPC 串接與打包驗收 |
| 268 | [RO Agent 第二階段：多 Client 與隊伍指揮](268-multi-agent-director.md) | 多視窗配對、協作協定、接管與 S2 里程碑 |
| 269 | [RO Agent 第二階段：隊伍 AI、隊形與協作](269-party-ai-formation.md) | 坦補打分工、跟隨、集火、救援及 MVP |

## 從哪裡開始看

1. **想看懂並直接修改 Agent 打法／喝水／撿物／賣店清單**：直接讀 [265](265-agent-control-files.md)，對照各職業路線看 [264](264-agent-job-profiles.md)。
2. **要了解 `ro_client` 宿主如何提供版本化外掛插槽（免頻繁動 Client）**：看 [261](261-client-game-api.md) 的 Game API 轉接、[262](262-client-plugin-platform.md) 的外部子程序宿主與 `P0`～`P3` 核心範圍，以及 [266](266-plugin-ipc-protocol.md) 的本機 NDJSON 線上協定；`ro_client` 本體建置見 [211](../21-client/211-client-development.md)、[212](../21-client/212-source-layout.md)。
3. **要開發或擴充外部 `ro-agent` 外掛程序**：讀 [263](263-client-agent.md) 的決策狀態機與 [267](267-python-agent-implementation.md) 的 Python＋Textual Console 實作與 Mock／Replay 驗收規格。

## 怎麼修改

動手前先看 [281 踩雷與測試紀錄](../28-agent-testing/281-agent-lessons.md) §2 的速查表，它會指到 281～283 的章節。發現新的雷也寫回那裡。

26 已滿九份，新增文件依[總索引](../../README.md)的編號規則另選分類，測試相關的放 [28](../28-agent-testing/README.md)。

## 相關文件

- [21 Client 開發索引](../21-client/README.md)：`ro_client` 建置（[211](../21-client/211-client-development.md)）、目錄結構（[212](../21-client/212-source-layout.md)）、MCP 控制介面（[214](../21-client/214-mcp-control.md)）
- [558 OpenKore 研究筆記](../../5-research/55-upstream/558-openkore/README.md)：上游 `upstream/openkore/control/` 與 AI 迴圈考據
- [253 ro_client 設計](../25-programs/253-ro-client-design.md)
- [351 GPS 跨地圖尋路](../../3-features/35-movement/351-gps.md)
- [238 每個職業從初心者到四轉](../23-story/238-job-paths.md)
