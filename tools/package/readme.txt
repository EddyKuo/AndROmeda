RO 客戶端

開始玩
  1. 準備遊戲檔案。這裡沒有附 RO 的遊戲資料，請用你自己安裝的 twRO。
     把 data.grf、event.grf、data0.grf 放進 assets\twro\，或照下面寫在 ro_client.ini。
  2. 伺服器開在這台電腦時，先執行 start_ro_server.bat（需要 Docker Desktop）。
  3. 執行 start_ro_client.bat。

連別台伺服器
  在 start_ro_client.bat 旁邊新增 my_server.bat，用記事本寫這兩行，改成那台伺服器的位址和連接埠：

    set HOST=192.168.1.20
    set PORT=6900

  不要直接改 start_ro_client.bat，更新時會換成新的。my_server.bat 不會被動到。

遊戲檔案放在別的地方
  在 ro_client.exe 旁邊新增 ro_client.ini，存成 UTF-8。用不到的行不用寫。
  路徑可以從這個資料夾算起，也可以寫完整路徑。

    grf = ..\twRO
    hd = assets\hd
    city = assets\city

  grf   放 data.grf 的資料夾
  hd    HD 材質包（*.grf）的資料夾
  city  3D 地圖的資料夾，或是一個 .grf 檔

資料夾
  data\tables\  遊戲讀的對照表，不要改名或搬走
  studio\       看圖檔和紙娃娃的 ro_studio.exe
  server\       伺服器
  tools\        重做對照表的工具，玩遊戲用不到，用法看裡面的 使用說明.txt
  logs\         遊戲記下來給開發者看的東西，可以刪
  licenses\     授權
  有些資料夾不一定會附上。別的資料夾如果有自己的 說明.txt，先看那一份。

分享給別人之前
  assets\、logs\、ro_client.ini、my_server.bat，以及任何資料夾裡的帳號、設定和紀錄，
  都是你自己的，不要一起給出去。
