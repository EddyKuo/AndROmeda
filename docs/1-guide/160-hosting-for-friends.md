# 160 開伺服器給朋友玩：放哪裡

目標是讓 500 人上下的朋友一起玩，最好免費。資料是 2026-12-28 查的，流量和 CPU 是同一天在本機量的。

## 1. 結論

| 選項 | 費用 | 撐得住 500 人同時在線嗎 | 適合 |
| --- | --- | --- | --- |
| **自己的電腦＋固定 IP** | 0（電費、網路費照舊） | CPU 和記憶體夠，用 500 個機器人測過。上傳頻寬要自己確認 | 電腦可以一直開著 |
| **Oracle Cloud 免費主機** | 0 | 流量和記憶體夠，CPU 可能不夠，要實測 | 不想開著自己的電腦，同時在線約 200 人以內（推論） |
| 便宜的 VPS（4 核、8 GB） | 每月約 €6 起 | CPU 要實測 | Oracle 申請不到，或要更穩定 |
| Google Cloud 免費主機 | 0 | 不行，流量 35 分鐘就用完 | － |
| AWS、Azure 的免費額度 | 0，但有期限 | － | 只適合短期試 |

先分清楚「500 個朋友」是總人數還是同時在線。如果是總共 500 人，同時在線會少很多，Oracle 免費主機就比較有機會撐住。

## 2. ro_server 要多少資源

量法：一台測試用的 ro_server，500 個機器人（`ro_bot`）全部在同一張地圖走路、聊天、打怪 40 秒。機器人和伺服器在同一台電腦上，沒有經過網路。電腦是 Ryzen 9 5900X，當時還有別的測試在跑。流量是在 `ro_bot` 的暫時版本裡加計數器量的，沒有放進 repo。

| 項目 | 50 人 | 500 人 | 出處 |
| --- | --- | --- | --- |
| 伺服器送給每個人 | 167 B/s，每秒收 3.0 次 | 576 B/s，每秒收 8.3 次 | 2026-12-28 |
| CPU | 一顆核心的 16% | 一顆核心的 61% | 2026-12-28 |
| 同上，負載較重的一次 | － | 一顆核心的 92% | － |
| 記憶體（不含 PostgreSQL） | 623 MB | 657 MB，最高看過約 930 MB | 同上兩次 |

換算（推論）：

- 每次傳送再加 40 bytes 的 TCP/IP 標頭，每個人約 0.95 KB/s。
- 500 人就是約 3.8 Mbps。整個月 24 小時都滿員，約 **1.2 TB**。
- 真人會放技能、擠在城裡，看到的人和怪更多。抓五倍是每月 6 TB、19 Mbps。

## 3. 各家免費方案

### 3.1 Oracle Cloud Always Free

以下來自[官方文件](https://docs.oracle.com/en-us/iaas/Content/FreeTier/freetier_topic-Always_Free_Resources.htm)，2026-12-28 讀的：

- ARM 主機（Ampere A1）一共 2 核、12 GB 記憶體，沒有期限。以前是 4 核、24 GB，[2026 年 6 月減半](https://www.infoq.com/news/2026/07/oracle-cloud-free-tier-limits/)，網路上很多舊教學還寫舊數字。
- 硬碟共 200 GB，對外流量每月 10 TB。
- 主機只能開在註冊時選的地區。離台灣近的有東京、大阪、首爾、新加坡，[沒有台灣](https://docs.oracle.com/en-us/iaas/Content/General/Concepts/regions.htm)。

要注意的：

- **不一定開得到。** 官方寫明會出現 `out of host capacity`，意思是那個地區暫時沒有免費主機，只能等或換可用區。
- **太閒會被收回。** 連續 7 天，CPU（第 95 百分位）、網路、記憶體三項都低於 20% 就算閒置，可能被收回。朋友少的時候很容易符合。
- **註冊要手機號碼和信用卡**，[沒有升級就不會扣款](https://docs.oracle.com/en-us/iaas/Content/FreeTier/freetier.htm)。
- **CPU 是最大的疑問。** ARM 單核比 5900X 慢，PostgreSQL 還要分一些。推論：同時 200 人左右應該夠，500 人會很吃緊。開好後用 `ro_bot` 測一次才知道。
- ro_server 沒有在 Linux 或 ARM 上跑過。它用 .NET 10，程式裡沒有找到只能在 Windows 用的呼叫；[Ubuntu 24.04 有 .NET 10 套件](https://learn.microsoft.com/en-us/dotnet/core/install/linux-ubuntu)，ARM 不能用 Microsoft 的套件來源。

### 3.2 其他雲端

| 服務 | 免費的內容 | 為什麼不適合 |
| --- | --- | --- |
| [Google Cloud](https://docs.cloud.google.com/free/docs/free-cloud-features) | e2-micro 一台，只有美國三個地區，對外流量每月 1 GB | 500 人約 35 分鐘就用完 1 GB，而且離台灣遠 |
| [AWS](https://aws.amazon.com/free/) | 新帳號最多 200 美元額度 | 6 個月或額度用完就關帳號 |
| [Azure](https://azure.microsoft.com/en-us/pricing/free-services) | 部分服務免費 12 個月 | 有期限。主機規格和流量在官方頁面沒讀到 |

### 3.3 不能直接連時的通道服務

| 服務 | 結果 |
| --- | --- |
| [playit.gg](https://playit.gg/) | 自訂 TCP 標示為付費功能。搜尋結果說月繳 5 美元、年繳每月 3 美元，官方價目表沒有讀到 |
| [Cloudflare Spectrum](https://developers.cloudflare.com/spectrum/protocols-per-plan/) | 任意 TCP 要企業方案，免費方案沒有 |
| [Tailscale](https://tailscale.com/pricing) | 免費版最多 6 個使用者，而且每個玩家都要裝程式 |

### 3.4 便宜的 VPS

- [Contabo](https://contabo.com/en/pricing/) 最小的 Cloud VPS 是 4 核、8 GB，約 €5.76／月（價目頁太長，只讀到摘要），流量不限但有合理使用規定。新加坡和日本要不要加價，查到的說法不一致，下單前看清楚。
- [Hetzner 新加坡](https://www.hetzner.com/cloud/regular-performance/) 2 核、4 GB 是 €26.99／月，只含 1 TB 流量，比較貴。

## 4. 用自己的電腦

這是裡面唯一測過 500 人的做法。需要：

1. **從外面連得到的 IP。** 有些網路沒有自己的對外 IPv4，要先問電信公司。中華電信可以把合約改成含 1 個固定 IP（[第三方教學](https://uptogo.com.tw/?p=1585317)），要不要錢請問客服，我沒有查到官方說明。
2. **上傳頻寬。** 依第 2 節的估計，500 人平均 4 Mbps，尖峰抓 20 Mbps。
3. **路由器**把 7900、7121、7122 三個 TCP 埠轉到這台電腦，Windows 防火牆也要放行。

缺點是電腦要一直開著，朋友也會知道你家的 IP，被人灌流量時整個家都會斷線。

## 5. 開放之前要改的

不管放哪裡都一樣，設定檔見 [109](109-server-command-line-reference.md)：

- `BindIp` 設 `0.0.0.0`，`PublicIp` 設朋友連得到的 IP。`PublicIp` 沒改的話，登入後會連不到選角畫面。
- `McpEnabled` 保持 `false`。
- 資料庫密碼不要用預設的 `ro`，5440 埠不要對外開。
- GM 帳號（group 99）換成強的密碼。
- 帳號要自己開：`ro_server.exe --add-account 帳號 密碼 M`，或用 `--add-accounts` 一次開很多個。沒有找到讓玩家自己註冊的功能，也沒有找到登入次數的限制。
- 定期備份資料庫。

## 6. 沒有做的

- 沒有註冊任何雲端帳號，也沒有在雲端跑過 ro_server。
- 沒有量台灣到東京、新加坡的延遲。
- 沒有查法律問題。遊戲圖檔和名稱是 Gravity 的，公開的伺服器有被檢舉下架的風險。
