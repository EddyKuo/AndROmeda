# ro_server/docker/conformance

`compose.conformance.yml` 那台比對用 rAthena 的設定，唯讀掛到容器的 `conf/import/`。

## 內容

- `map_conf.txt` — 掛成 `conf/import/map_conf.txt`。`map_ip` 設本機，並 `import` `npc/custom/conformance/scripts_conformance.conf`，也就是 `ro_server/tests/script_conformance/` 的測試 NPC。
- `packet_conf.txt` — 掛成 `conf/import/packet_conf.txt`。`allow: all`，讓負載比對（`tools/gate/g6_rathena.py`）同時開的大量連線不被 rAthena 的 DDoS 保護擋掉。

## 怎麼修改

- 只給這台比對用的 rAthena 用，不影響平常的 `server/` rAthena。
- 新增的測試 NPC 放 `ro_server/tests/script_conformance/` 並列進那邊的 `scripts_conformance.conf`，這裡不用改。
- 改完重開容器：`docker compose -f ro_server/docker/compose.conformance.yml up -d`。

## 相關文件

- 439 ro_server 本地閘門（未公開）
- [259 伺服器測試工具設計](../../../docs/2-dev/25-programs/259-server-test-tools-design.md)
