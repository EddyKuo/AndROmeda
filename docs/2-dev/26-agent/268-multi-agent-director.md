# 268 RO Agent 第二階段：多 Client 與隊伍指揮

2026-12-23 · 第二階段目標，尚未實作或量測。適用自研或明確允許多開及自動化的伺服器。

**完成畫面**　玩家選擇一份隊伍方案，核對四個遊戲視窗中的角色後開始。騎士帶隊、祭司維持隊友、巫師清群、獵人支援。玩家能在同一個 Console 看見每人正在做什麼，隨時接管其中一人或停止全隊。錄影保留完整冒險過程與可定位的救援、擊殺及升級時間點。

## 1. 第一階段交接

[267](267-python-agent-implementation.md) 的第一階段解決一個 Client 搭配一個 Agent 的觀察、決策與操作，含單一角色對遊戲內隊友的反應。第二階段增加多個代理間的協商、任務指揮和錄影。這裡的里程碑 S2.1～S2.5 與 [262](262-client-plugin-platform.md) 平台 P2、[263](263-client-agent.md) 功能 A2 分開編號。

可先用多個 Mock 開發。連接真實角色前，單機要通過操作票據、撤權、重連對帳及人工接管，並核對 [106 版本矩陣](../../1-guide/106-version-matrix.md)。第一個協作版本可手動登入及組隊。建立隊伍、邀請、答覆邀請用 `act.party`（[266 §15](266-plugin-ipc-protocol.md#15-動作種類v10-定稿)），不用 Director 的簡單做法見 [265 §5.17](265-agent-control-files.md#517-party自動組隊)。轉交遊戲內隊長還沒有對應的動作。

## 2. 一個角色一條操作通道

```mermaid
flowchart TD
  D[RO Agent Director] <-->|任務與回報| A[Agent A 坦職]
  D <-->|任務與回報| B[Agent B 補師]
  D <-->|任務與回報| C[Agent C、D 輸出]
  A <-->|266 IPC| X[Client A]
  B <-->|266 IPC| Y[Client B]
  C <-->|各自的 266 IPC| Z[Client C、D]
  X & Y & Z <--> S[同一遊戲伺服器]
```

- **Director** 建議用同一 Python 專案的獨立程序 ro_agent/director。管理方案、成員、隊形、集合、任務進度與團隊事件。只發戰術目標，不直接持有 Client 的操作租約。
- **Agent** 依 [264](264-agent-job-profiles.md) 與 [265](265-agent-control-files.md) 決定技能、保命與移動。每人只連一個 Client，保留拒絕不安全或不可執行任務的權利。禁止用隊友觀測或 Director 要求繞過視野、資源、交易及地圖限制。
- **Client** 依 [266](266-plugin-ipc-protocol.md) 驗證並派送。伺服器確認真正隊伍、所在副本、傷害、掉落與任務結果。Director 不能自行宣告遊戲內已組隊。

## 3. 隊伍方案與啟動

以下是擬議的 teams/adventure_team.yaml。slot 是隊伍中的固定代號，character 是供玩家核對的別名。不得放入密碼、PIN、連線權杖或直播金鑰。

```yaml
team: adventure_team
mission: mvp_hunting
leader: front
required_roles: [tank, healer]
rally: {map: prt_fild08, cell: [160, 185]}
formation: travel
on_member_loss: regroup
members:
  - {slot: front, character: knight, role: tank, profile: knight_guard}
  - {slot: care, character: priest, role: healer, profile: priest_support}
  - {slot: magic, character: wizard, role: magic_dps, profile: wizard_area}
  - {slot: rear, character: hunter, role: ranged_dps, profile: bow_ranged}
recording: {mode: manual, primary: front, backup: care, required: false}
```

1. 預檢重複 slot、角色、Client 實例與錄影來源，確認 leader 存在、角色具備必要能力，集合格可達。Console 顯示每個視窗的角色、職業、隊伍、連線、控制權與錄影綁定。
2. 支援**「附掛已開啟視窗（`--attach`）」**與**「從零全自動開局（`director --launch`）」**兩種啟動途徑（同一席位不得重複啟動）：
   - **全自動開局（`--launch`）**：Director 依 `members` 席位順序，為每席預先建立專屬單次握手連線檔（`--plugin-ipc-file`）、實例標籤（`--instance <slot>`）與獨立偏好檔（[client_run.cpp](../../../ro_client/src/app/client_run.cpp#L99-L170) 的 `--prefs <slot>.ini`，副視窗加 `--mute --no-bgm`），再親手分批啟動各席 `ro_client` 與對應 `ro_agent`。**即使四個視窗都是全新空白帳號、尚未登入也尚未建立角色，從視窗打開的第 0 毫秒起各席 Agent 就已 100% 綁死自己的 Client**，可各自依本機私密憑證與 `profile` 內的 `character` 規格（[265 §5.1](265-agent-control-files.md)）全自動完成登入、創角、進圖新手開局與集合會合。
   - **中途附掛（`--attach`）**：掃描 `runtime/instances/<hostPid>.json`（[262 §2](262-client-plugin-platform.md)），按已登入的角色名或 `--instance <slot>` 配對現有視窗。各席 `ro_agent` 的 `stateDir` 與 SQLite／事件紀錄一律按席位隔離。
3. 為每趟任務分配 runId，每個席位使用獨立一次性配對憑證。結合 [266 `plugin.hello`](266-plugin-ipc-protocol.md) 回傳的 `hostPid`、伺服器、角色鍵、遊戲隊伍及 Client 實例核對身分，不單靠視窗排列或角色顯示名。未配對、跨服、角色不符或觀察模式僅顯示狀態。
4. 進入集合，等待所有必要成員回報就緒。開始前若要求錄影，還須收到錄製中的確認。可選成員逾時按方案降級，缺必要職責就等待或收隊。
5. 結束時先停止新任務，逐一核對未決操作與結果，再結束錄影。保留未確認席位，不能把斷線當作已停止。預設不關閉玩家視窗。

## 4. Director 與 Agent 協作契約

另設本機 loopback NDJSON 通道，獨立的 teamProtocolVersion 與憑證，不重用 266 的 pluginToken。Director 只接受主動配對的席位。每個方向有界佇列，保留停止、撤權與回報通道。以下為提案，未加入 266 的 Client 命令集。

| 訊息 | 內容與限制 |
| --- | --- |
| member.ready／member.state | slot、綁定世代、角色、地圖、副本證據、座標、存活、HP／SP 區間、可用職責與資料新鮮度。只分享任務必要資料 |
| team.plan | runId、teamEpoch、planId、接收席位、任務、目標線索、有效期及完成條件。每席最多一個主要任務 |
| plan.ack／plan.result | 接受、拒絕原因、已過期、執行中、成功、失敗或取消。接受不能當成遊戲操作成功 |
| claim.request／grant／release | 以任務、目標、效果及期限協調治療、復活、Buff、拾取與控場，詳見 [269](269-party-ai-formation.md) |
| team.hold／team.stop | 暫停推進或終止本趟控制，優先於一般指令。每席回報已停派與尚待核對的操作 |
| timeline.event | 帶來源事件鍵及本機單調時間，供事後去重、校時與標記 |

```json
{"teamProtocolVersion":1,"runId":"run-01","teamEpoch":4,"slot":"rear","bindingEpoch":2,"seq":81,"cmd":"team.plan","planId":"p42","ttlMs":1200,"goal":"protect","ally":"care","area":{"map":"prt_fild08","cell":[160,185]}}
```

接收者先驗證 runId、teamEpoch、bindingEpoch 與序號，再以本機有效觀測決定是否接受。過期、舊世代或重複 planId 不得重做；重試沿用原期限。期限由 Director 授予剩餘時間，扣除傳輸不確定性，不能直接比較不同程序的單調時間原點。斷線、換角、換隊或重派職責時使舊計畫失效。各 Client 的 `mapEpoch`、`firstSeenSeq` 與 `ticketId` 只在本機有效，不能跨 Client 照抄 `UnitKey`；但標準 RO 封包內的 `unit_id`（玩家 `AccountId`、魔物與掉落物 `GID`）在同一伺服器地圖／副本實例內為全場唯一 32-bit 識別碼，因此跨視角目標線索應攜帶 `(map, serverUnitId, kind, approxCell)`，讓接收席位即使面對多隻同名疊怪也能在本機 `VisibleUnits` 零歧義核對種類與座標後轉成本機 `UnitKey`（若本機視野尚未見到或資訊不符則回報拒絕／待接近）。

## 5. 接管與故障

優先順序為玩家停止／接管、宿主限制、角色保命、當前隊伍任務、個人練功。單人接管只撤銷該席位自動操作，其他角色不得強制它移動。團隊職責因此不足時停止開怪並重整。全隊停止由每個 Agent 各自執行 266 的釋放流程，失聯者另靠本機逾時保護。

協作模式下 Agent 即使仍能向 Client 心跳，也必須監看 Director 存活。失聯即停止新接敵、交易與跟隨，取消舊計畫；最多完成預先允許且有期限的必要自保，隨後釋放租約。預設不切回個人自動練功。重新加入先同步角色、隊伍與未決帳本，再由玩家恢復。Director 重新選派戰術領隊不代表遊戲內隊長已變更。

## 6. 第二階段交付順序

| 里程碑 | 成果 | 驗收 |
| --- | --- | --- |
| S2.1 | Mock 雙角色與 Director Console | 坦補集合、跟隨、斷線、重複指令及人工接管可重播，不操作真實 Client |
| S2.2 | 雙 Client 實機與單視窗錄影 | 一人接管時另一人不再拉怪。兩席停止有各自回報，錄影能定位緊急救援 |
| S2.3 | 四人練功與補給 | 集合、遇敵、救援、拾取、換圖及回補形成循環，落隊時不進下一區 |
| S2.4 | 六人 MVP 與多視角錄製 | 驗證分工、復活、撤退及錄影切換，鏡頭失效不影響遊戲控制 |
| S2.5 | 長時間穩定性與剪輯支援 | 重啟一席、Director 中斷、磁碟不足及時間漂移都有可查紀錄，匯出標記與片段清單 |

四人任務是主要展示目標，六人用來驗證擴充性。
