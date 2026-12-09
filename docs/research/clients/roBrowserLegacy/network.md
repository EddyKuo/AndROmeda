# Network：PACKETVER、封包定義、transport 與伺服器相容性

主要檔案：`src/Network/NetworkManager.js`、`PacketStructure.js`、`PacketRegister.js`、`PacketVersions.js`、`PacketVerManager.js`、`PacketLength.js`、`Packets/packetsYYYY_len_main.js`、`PacketCrypt.js`、`SocketHelpers/{WebSocket,NodeSocket}.js`。

## 1. PACKETVER 是怎麼決定的

PACKETVER（client 日期，如 `20130618`）決定封包格式、長度表、UI 版本與要載入哪些資料檔。來源優先序：

1. **伺服器設定**：`servers[i].packetver`。`LoginEngine.init` 讀 `Configs.get('packetver')`（server 設定會蓋過全域，見 `src/Core/Configs.js` 的 `get`），若是純數字就 `PACKETVER.value = parseInt(...)`（`src/Engine/LoginEngine.js` 第 92–103 行）。拿不到就顯示 `Sorry, no PACKETVER configs found.`。
2. **從官方 exe 自動偵測**：`packetver` 未設或設成字串 `'executable'` 時，`Client.init` 會在使用者拖放的檔案中找 `.exe`（`Utils/Executable.js` 的 `isROExec`：副檔名 `.exe` 且大小 3–7 MB），讀 PE header 的 `TimeDateStamp`（`0x3C` 取 PE offset → 跳過 `PE\0\0` 與 4 bytes → 讀 uint32 秒數），換成 `YYYYMMDD` 當 PACKETVER（`src/Core/Client.js`、`src/Utils/Executable.js`）。程式內有 `// TODO: check in the Executable binary`，判斷只靠檔名與大小。
3. 後備：`PacketVerManager.value` getter 在 `_value` 為 0 時回 `ROConfig.servers[0].packetver` 或 `ROConfig.packetver`。

設定 PACKETVER 時會呼叫 `PacketLength.init(v)` 並印 `[PACKETVER] Set packet version <date>`。

FAQ（docs/README.md §10.1）：roBrowser 沒有固定 client 版本，會「繼承最接近且不晚於設定日期」的封包格式；日期越舊功能越完整，建議用 2015 年以前；client 日期必須等於伺服器的 PACKETVER。

## 2. 封包定義的三件組

| 檔案 | 作用 | 規模 |
|---|---|---|
| `PacketStructure.js` | 每個封包一個建構函式：入站（AC/HC/ZC/SC）用 `function(fp, end)` 以 `BinaryReader` 解析並設 `.size`；出站（CA/CH/CZ/CS）實作 `.prototype.build()` 以 `BinaryWriter` 組封包 | 15,989 行，1193 個定義（ZC 714、CZ 371、AC 33、HC 27、CH 23、CA 18、SC 3、CS 1）；入站解析內有 187 處 `PACKETVER.value` 分支 |
| `PacketRegister.js` | opcode → 入站結構對照，`NetworkManager` 啟動時 `registerPacket` | 935 個 opcode |
| `PacketVersions.js` | **出站**封包隨日期變動的 opcode／長度／欄位 offset。格式：`日期: [[PACKET.CZ.X, opcode, length, offset1, offset2, ...], ...]`。檔頭註明 Based on Hercules `src/map/packets.h`，並保留大量註解掉的 `packet(0x..., clif->p...)` 原始行 | 5,954 行，200 個日期區段（`0`、`20040705` … `20190904`、`20211103`） |

出站封包例（`PACKET.CZ.REQUEST_MOVE.prototype.build`）：

```js
const ver = this.getPacketVersion();      // [date, opcode, length, offset...]
const pkt = new BinaryWriter(ver[2]);
pkt.writeShort(ver[1]);
pkt.view.setPos(ver[3], this.dest, true);
```

`PacketVerManager.addSupport(date, list)` 把各日期的 `[date, opcode, len, offsets…]` 推進 `Struct.prototype.versions`；`getPacketVersion()` 依目前 PACKETVER 選「最後一個 ≤ PACKETVER 的日期」。也就是說，同一個邏輯動作（移動、攻擊、撿物品…）在 2004–2018 年的 kRO client 會被「打亂」成不同 opcode，roBrowser 靠這張表追上。

### 封包長度表

- `PacketLength.js` 靜態 import 2003–2025 共 23 個 `Packets/packetsYYYY_len_main.js`，依 PACKETVER 的年份選檔，再在檔內以 `if (packetver >= ...)` 細分。
- 長度檔頭標明「based in a part of Hercules」（Hercules Dev Team、Andrei Karas (4144)），作者 Alison Serafim。對照本機 Hercules，其原始資料是 `upstream/Hercules/src/common/packets/packets_len_main.h` 等單一大檔；roBrowser 把它拆成年份檔。
- `-1` 代表變長封包，第 2–3 byte 是總長。
- 額外硬寫：`0x097f` 預設 `-1`、`0x0980` 預設 `7`。

## 3. 收封包（`NetworkManager.receive`）

- 用 256 KB 起跳、可倍增的 ring buffer 累積 TCP/WS 資料。
- 迴圈：讀 2 bytes opcode → 查長度表 →（變長則再讀 2 bytes）→ 資料夠才切出完整封包 → `new Struct(fp, length)` → 呼叫 `hookPacket` 登記的 callback。
- **長度表沒有該 opcode 時，把目前 buffer 剩餘的所有 bytes 當成這個封包吃掉**（`packet_len = packet_len ? packet_len : avail`）。未註冊結構的封包會記 `Packet "0x...." not registered, skipping N bytes.`。
- `Network.read(cb)`：一次性的「原始讀取」hook，處理不帶 header 的資料：
  - char server 連線後先送 4 bytes 新 AID（`src/Engine/CharEngine.js` 第 98 行）。
  - PACKETVER < 20070521 時 map server 會先送 4 bytes 原始 AID（`src/Engine/MapEngine.js` 第 192–203 行；註解說明舊版只在 AID 單獨成一段時才正確，否則會讀錯 opcode 造成整條串流錯位）。
- 日誌：收送都以固定 1024 格 ring 佇列＋`requestIdleCallback` 非同步印出，避免阻塞；`packetDump: true` 時加印 hex dump。

## 4. 送封包與 keepalive

- `sendPacket(pkt)` → `pkt.build()` →（若目前是 zone socket 且 PacketCrypt 啟用）加密 header → `socket.send`。
- `setPing(cb)` 每 10 秒呼叫一次，並關閉舊 socket：
  - login 階段：`CA.CONNECT_INFO_CHANGED`（帶帳號 ID）
  - char 階段：`CZ.PING`（帶 AID）
  - map 階段：PACKETVER ≥ 20180307 用 `CZ.REQUEST_TIME2`，否則 `CZ.REQUEST_TIME`；`sec_HBT` 設定時另送 `CZ.HBT`。伺服器沒回上一個 ping 會警告。

## 5. Transport

| 檔案 | 用於 | 連線方式 |
|---|---|---|
| `SocketHelpers/WebSocket.js` | 瀏覽器／PWA | `ws(s)://<proxy>/<host>:<port>`，`binaryType = 'arraybuffer'` |
| `SocketHelpers/NodeSocket.js` | Electron | `window.electronAPI.createSocket(host, port)`（preload 的 `net.connect`），`isSupported()` 看 `electronAPI.isElectron` |
| `src/Engine/Replay/ReplaySocket.js` | `.rrf` 回放 | 假 socket，餵錄好的封包 |

`defaultSocketFactory` 在 Electron 優先用 NodeSocket；`Network.setSocketFactory()` 可換掉（Replay 用）。

### `forceUseAddress`

char／map server 位址原本取自封包內的 IP（`Network.utils.longToIP`）。`forceUseAddress: true` 時改用 server 設定的 `address`（`CharEngine.js` 第 78 行、`MapEngine.js` 第 161 行），用於 NAT／容器部署——否則 rAthena 回的內網 IP 從外面連不到。

## 6. PacketCrypt（封包 header 混淆）

`src/Network/PacketCrypt.js`：

- 實作 Hercules／官方的「封包 opcode 加密」：每送一個封包，`key0 = key0 * key1 + key2`，以 `(key0 >> 16) & 0x7fff` XOR opcode。
- 只在 zone（map）socket 上生效（`connect(..., isZone=true)` 時 `PacketCrypt.init()`）。
- `packetKeys` 設定：`true`＝依 PACKETVER 從內建表查；數字＝指定日期；陣列＝直接給三把 key。內建表 449 筆，日期 `20101123`～`20180314`。
- 預設 `packetKeys: false`。docs/README.md 要求「伺服器關閉 `packet_obfuscation`（尚未支援）」——但其實程式裡有 PacketCrypt，只是預設關閉、表到 2018-03 為止；rAthena／Hercules 實際的 key 演算法與表是否一致，本次沒有逐一核對。

## 7. 登入流程中的版本分支（重點）

| 條件 | 行為 | 位置 |
|---|---|---|
| PACKETVER < 20170315 | 接 `AC.ACCEPT_LOGIN`；≥ 20170315 接 `AC.ACCEPT_LOGIN3` 並保存 `webAuthToken` 給 web server 用 | `LoginEngine.js` 第 174–177、379 行 |
| `loginMode: 'han'` | 密碼補到 24 bytes，以 `rijndaelKey`/`rijndaelChain` 做 Rijndael ECB 後送 `CA.LOGIN_HAN`（IP、MAC 填假值） | `LoginEngine.js` 第 299–326 行 |
| 有 `clientHash`／`calculateHash` | 先送 `CA.EXE_HASHCHECK`（`calculateHash` 會下載 `hashFiles` 串接後 MD5） | 同上 |
| 建角 | < 20120307：`CH.MAKE_CHAR`；20120307–20151001：`MAKE_CHAR2`；之後 `MAKE_CHAR3` | `CharEngine.js` 第 533–544 行 |
| 刪角 | > 20100803：`CH.DELETE_CHAR3`（含預約刪除流程） | `CharEngine.js` 第 364 行 |
| 進 map | ≥ 20180307：`CZ.ENTER2`，否則 `CZ.ENTER` | `MapEngine.js` 第 179 行 |

### 角色清單 `CHARACTER_INFO` 區塊大小

`PacketVerManager.calculateBlockSize()` 依 PACKETVER 累加：基本 106 → 20061023（+2 改名旗標）→ 20081217 之後（HP/MaxHP 改 int）→ 20100720/27 或 ≥ 20100803（+16 lastMap）→ 20100803（刪除日）→ 20110111（robe）→ 20110928（slot addon）→ 20111025（rename addon）→ 20141016（sex）→ 20141022（body）→ 20170830（64-bit exp）→ 20211103（64-bit HP/SP）。大小對不上時會用已知大小 `[106,108,112,116,124,128,132,136,140,144,145,147,155,175]` 自動猜；可用 `charBlockSize` 強制指定。

## 8. 文字編碼

- 封包內字串：依 `docs/Encoding.md`，hybrid 資料先試 UTF-8，含 `�` 再退回使用者 codepage。
- 使用者 codepage 由 `langtype` 決定（`src/Utils/CodepageManager.js` `detectEncodingByLangtype`）：0 韓 `windows-949`、1 美 `windows-1252`、2 日 `shift-jis`、3 中 `gbk`、4 台 `big5`、5 泰 `windows-874`、6–13 `windows-1252`、14 俄 `windows-1251`、15 越 `windows-1258`、18 法 `windows-1252`、19 UAE `windows-1256`；另有 roBrowser 自訂 160–164、240–242（UTF-8/UTF-16），使用自訂值會與其他 client 不相容。
- 註解中致謝的參考：hercules.ws wiki Clientinfo.xml、siriuswhite.de codepage 文件。

## 9. 座標編碼（client 通用）

`BinaryReader.readPos()`：3 bytes 打包 `x(10 bits) | y(10 bits) | dir(4 bits)`；`readPos2()`：6 bytes 打包移動起點／終點 `x1,y1,x2,y2` 與子格位置 `subx,suby`（`src/Utils/BinaryReader.js` 第 332–373 行）。

## 10. 與 rAthena／Hercules 的相容性整理

- 兩者都是官方測試對象（docs/README.md §3.4）。
- 長度表與出站 opcode 表衍生自 Hercules；rAthena 的對應資料（`upstream/rathena/src/map/packets.hpp`、`clif_packetdb.hpp`）沒有被直接引用。
- 依 AGENTS.md：支援範圍是 kRO 2003–2025 共 23 個年份；**日期越新缺的功能越多**。
- 需關閉伺服器 `packet_obfuscation`（或自行設定 `packetKeys`）。
- 依賴 rAthena web-server（預設 port 8888）的功能：公會徽章 `/emblem/download`、`/emblem/upload`（`src/Engine/MapEngine/Guild.js`）、快捷列雲端存取 `/userconfig/load`、`/userconfig/save`（`src/UI/Components/ShortCut/ShortCut.js`）。本機 `upstream/rathena/src/web/web.cpp` 第 487–498 行有對應路由。
- 新增封包的步驟見 `docs/how-to/network-packet-development.md`：結構 → 註冊 opcode → 長度表 → 出站版本表 → engine 掛 hook。
