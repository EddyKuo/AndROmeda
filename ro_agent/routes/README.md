# ro_agent/routes

每個等級去哪張地圖。`tools/datagen/build_agent_routes.py` 讀這裡，產生 `presets/routes.json`。為什麼選這些圖見 [15 ro-agent 的練功路線](../../docs/1-guide/15-agent-routes/README.md)。

| 檔案 | 用途 |
| --- | --- |
| `swordman_merchant.yaml`、`mage_acolyte.yaml`、`archer_thief.yaml`、`expanded.yaml` | 單人路線，依職業分 |
| `party.yaml` | 隊長用的組隊路線 |
| `earners.yaml` | 只差錢的時候去的地方 |
| `bosses.yaml` | MVP，由划算排到不划算。還沒有實際打過 |
