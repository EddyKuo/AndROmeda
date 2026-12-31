製作資料表的工具

只是要玩遊戲，不用動這個資料夾。
遊戲讀的對照表在 data\tables\，已經做好了。更新 RO 的遊戲檔案、rAthena，或改了中文翻譯之後，才需要用這裡的工具重做。

先準備
  1. Python 3.10 以上（https://www.python.org/downloads/）。不用另外裝套件。
  2. twRO 的遊戲檔案：data.grf、data0.grf、event.grf，還有 System 資料夾，全部放在同一個資料夾。
     預設讀 assets\twro\，或 ro_client.ini 裡 grf 寫的資料夾。
  3. 參考資料。在 dist 或它往上三層以內的資料夾建立 upstream\，再執行：

       git clone https://github.com/rathena/rathena.git upstream/rathena
       git clone https://github.com/HerculesWS/Hercules.git upstream/Hercules
       git clone https://github.com/MrAntares/roBrowserLegacy.git upstream/roBrowserLegacy
       git clone https://github.com/kindraywind/rustnarok-client.git upstream/rustnarok-client

     這裡的表用的是下面這幾版。要做出一樣的內容，在各資料夾執行 git checkout：

       rathena           1c3305835acb7387463b9e1395c2b58082bc8a1b
       Hercules          6af607094184ca6711a5506d5a51bb37af7f5966
       roBrowserLegacy   2f9a9d6cf5b04a8ac7a44077080772046e15bcb7
       rustnarok-client  a44ffce34282335221497750dbbd5e8cb7bb5e4f

  4. 小地圖的 NPC 表另外要讀伺服器的 server\data\import\。

使用
  1. 關掉遊戲。
  2. 在這個資料夾開命令列，先看東西齊不齊，這一步不會改任何檔案：

       build_tables.bat --check

  3. 全部重做。也可以直接點兩下 build_tables.bat：

       build_tables.bat

  4. 重新開遊戲。

  只做其中一張，可以寫好幾個 --only：

       build_tables.bat --only quest_db.tsv --only pet_db.tsv

  檔案放在別的地方：

       build_tables.bat --twro D:\twRO --upstream D:\ro\upstream

  新表做好才會換掉舊的。做失敗、是空的，或大小不到原本的一半，就留著舊的，並印出原因。
  確定變短是對的，再加 --force。

每張表和做它的程式（都在 datagen\，twro_text.tsv 的在 twro_text\）
  appearance_db.json    build_appearance.py       角色、裝備、魔物、技能、特效用哪個圖檔
  ui_partials.tsv       build_ui_partials.py      物品說明、進入地圖時的名稱、製作材料
  quest_db.tsv          build_quest_db.py         任務視窗的標題和說明
  world_info.tsv        build_world_info.py       世界地圖、導航、成就、出席獎勵
  map_npcs.tsv          build_map_npcs.py         小地圖上的 NPC 和傳點
  server_cells.tsv      build_server_cells.py     伺服器的可走格和遊戲檔不同的地方，走路才不會卡
  shop_enchant_db.tsv   build_shop_enchant_db.py  合成、升級、改造、附魔
  hat_effect_db.tsv     build_hat_effects.py      頭飾特效
  pet_db.tsv            build_pet_db.py           寵物進化、自動餵食、配件
  item_delay_db.tsv     build_item_delays.py      快捷列的物品冷卻
  mob_element_db.tsv    build_mob_elements.py     魔物頭上的屬性圖示
  twro_text.tsv         build_twro_text.py        NPC 對話、魔物和 NPC 的中文名稱
  agent_catalog.tsv     build_agent_catalog.py    ro-agent 查物品、魔物、技能用的名稱
  mob_drops.tsv         build_mob_drops.py        大地圖和 /drops 視窗的掉落物、機率、重生時間

  packet_lengths_*.txt 是封包長度表，跟著程式版本走，這裡不重做。

其他檔案
  datagen\build_tables.py        build_tables.bat 執行的就是它，照順序叫上面每一支
  datagen\lub_json.py            上面幾支共用
  datagen\audit_mechanics.py     檢查 client 還缺哪些物品、技能、狀態的資料。要有原始碼才能跑，不會改表
  testing\skill_sweep_list.py    列出每個職業的技能，做 agent_catalog.tsv 時用
  twro_text\tables\              中文翻譯，改這裡再重做 twro_text.tsv
  twro_text\ 其他程式            找還沒翻的句子、檢查翻譯格式
  bin\ro_grf_tool.exe            看 GRF 裡有什麼、解出檔案
  bin\ro_lub_dump.exe            把 .lub 轉成文字

單獨執行任何一支，加 --help 看用法，例如：

       python datagen\build_quest_db.py --help
