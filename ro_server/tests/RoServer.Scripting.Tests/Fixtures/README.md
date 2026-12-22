# ro_server/tests/RoServer.Scripting.Tests/Fixtures

腳本測試用的 rAthena 比對資料，以及產生這些資料時用到的檔案。

## 內容

- `rathena-disasm-digest.txt` — rAthena 開 `DEBUG_DISASM` 輸出的腳本反組譯摘要。每個 NPC 檔一行：`檔名<TAB>行號=雜湊 …`，雜湊是正規化後區塊 SHA-256 的前 16 個十六進位字元。只存雜湊，不存反組譯文字。`RathenaDisassemblyTests` 拿 ro_server 編出的位元組碼跟它比。
- `rathena-disasm-fileline.patch` — 建置 `ro_server/docker/rathena-disasm.Dockerfile` 映像時套用的修補，只在每段反組譯前多印一行 `@@DISASM 檔名:行號`，摘要才對得到檔名和行號。修補只套用在映像裡，`upstream/` 本身不變。
- `constdump.cpp` — 在比對用的 rAthena 容器裡編譯執行的小程式，依序印出 rAthena 註冊的腳本常數，給 `ConstantTests` 核對。檔頭有完整的 `docker` 指令；輸出放在 `build/script-check/rathena-constants.tsv`，沒有這個檔時測試只記錄不比對。

## 怎麼修改

- 不要手改 `rathena-disasm-digest.txt`。rAthena 更新後照 427（未公開） 重新產生：用 `ro_server/docker/compose.disasm.yml` 取得 rAthena 的反組譯記錄，再設 `RO_DISASM_OUT`、`RO_DISASM_RATHENA_LOG`、`RO_DISASM_WRITE_DIGEST=1` 跑 `RathenaDisassemblyTests` 的 `WriteDumpsWhenAsked`，或用 `ro_server --script-disasm OUTDIR --rathena-log FILE --digest FILE`。
- 改 `rathena-disasm-fileline.patch` 後要重建 `compose.disasm.yml` 的映像。
