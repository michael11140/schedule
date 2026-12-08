# 部署手冊（正式機）

> 照順序做，一次一步。密碼一律在畫面詢問時輸入（畫面不顯示），**不要把密碼打進指令、這份文件或任何檔案**。
> 指令框都是一整行，複製貼上按 Enter。標「系統管理員」的要用「以系統管理員身分執行」開的 PowerShell。
> 角括號 `<...>` 是要換成實際值的地方（例如 `<內網網段>`），換的時候連 `<>` 一起換掉。

## 整體流程

| 步驟 | 在哪台做 | 做什麼 | 做幾次 |
|---|---|---|---|
| 1 | 正式機 | 安裝 PostgreSQL 17，開放給公司內網 | 一次 |
| 2 | 正式機 | 建 `schedule` 資料庫和兩個帳號，確認能開 `btree_gist` | 一次 |
| 3 | 開發機 | 打包程式、產生建資料表的 SQL 檔 | 每次上新版 |
| 4 | 正式機 | 放程式、放設定檔 | 一次（之後更新見步驟 9） |
| 5 | 正式機 | 建資料表 | 第一次，以及之後有改資料表時 |
| 6 | 正式機 | 建 Windows 服務、設密碼、開防火牆 | 一次 |
| 7 | 正式機 | 啟動、建第一個超級管理者 | 一次 |
| 8 | 正式機 | 備份與還原 | 備份：每次更新前＋定期 |
| 9 | 兩台 | 更新版本 | 每次上新版 |

正式機上的資料夾（可以換磁碟機，但後面的指令要跟著改）：

| 資料夾 | 放什麼 |
|---|---|
| `D:\Schedule\app` | 網站程式（步驟 3 打包出來的檔案） |
| `D:\Schedule\deploy` | 每次上版帶過來的 `migrate.sql` |
| `D:\Schedule\backup` | 資料庫備份 |

### 先決定 `<內網網段>` 要填什麼

後面有三個地方要填 `<內網網段>`，三個都填**同一個值**：

| 步驟 | 地方 | 管什麼 |
|---|---|---|
| 1-2 | `pg_hba.conf` | 哪些電腦可以用帳號密碼登入資料庫 |
| 1-4 | 防火牆規則「PostgreSQL (內網)」 | 哪些電腦連得到資料庫的 5432 埠 |
| 6-4 | 防火牆規則「排班系統網站」 | 哪些電腦打得開網站的 8080 埠 |

**寫法**：`起始位址/數字`。斜線後的數字表示前面幾位是固定的，數字越小，涵蓋越多台電腦。

| 填 | 涵蓋 | 什麼時候用 |
|---|---|---|
| `10.0.0.0/8` | 10.任何.任何.任何 | 公司電腦都是 10 開頭 |
| `10.20.0.0/16` | 10.20.任何.任何 | 只開放 10.20 開頭的 |
| `10.20.30.0/24` | 10.20.30.任何 | 只開放同一個網段（通常是同一層樓、同一個部門） |
| `172.16.0.0/12` | 172.16～172.31 開頭 | 公司電腦是 172 開頭 |
| `192.168.0.0/16` | 192.168.任何.任何 | 公司電腦是 192.168 開頭 |

**怎麼知道公司是幾開頭**：在幾台同事的電腦（不同樓層、部門）開 PowerShell 打 `ipconfig`，看「IPv4 位址」那一行，找出它們共同的開頭。不確定就問資訊部「公司內網的網段是什麼」，他們會給你像上表那樣的寫法。

**要開放好幾段**（例如 10 開頭和 192.168 開頭都要）：

- `pg_hba.conf`：每段一行，例如：
  ```
  host    schedule    all    10.0.0.0/8        scram-sha-256
  host    schedule    all    192.168.0.0/16    scram-sha-256
  ```
- 防火牆：用逗號分開，例如 `-RemoteAddress 10.0.0.0/8,192.168.0.0/16`。

**不要填 `0.0.0.0/0`**（意思是「任何地方」），也不要把 `-RemoteAddress` 拿掉。正式機只要有一張網卡碰得到外面，全世界都能來試資料庫密碼。

**要注意**：公司的 VPN、ZeroTier 等遠端連線如果也是同樣開頭（例如 10 開頭），那些連線也會被放行。不希望這樣的話，問資訊部，改填更小的範圍。

**之後要改**：
- `pg_hba.conf`：改完重啟資料庫，`Restart-Service postgresql-x64-17`。
- 防火牆（系統管理員 PowerShell）：
  格式（不能直接執行，`<新的網段>` 要換掉）：
  ```text
  Set-NetFirewallRule -DisplayName "PostgreSQL (內網)" -RemoteAddress <新的網段>
  ```
  例：改成只開放 10.20 開頭（可以直接執行）：
  ```powershell
  Set-NetFirewallRule -DisplayName "PostgreSQL (內網)" -RemoteAddress 10.20.0.0/16
  ```
  網站那條也要改，名稱換成 `"排班系統網站"`：
  ```powershell
  Set-NetFirewallRule -DisplayName "排班系統網站" -RemoteAddress 10.20.0.0/16
  ```

---

## 1. 安裝 PostgreSQL 17（正式機）

**這一步在做什麼**：裝資料庫軟體。版本要和開發機一樣是 17。

安裝畫面的選擇和 README「1. 安裝 PostgreSQL 17」相同（Locale 選 **C**、Port 保留 5432、postgres 密碼自己記住）。

裝完後，開放給**公司內網**連線（有資料庫帳號的人可以直接查資料），但不能對外：

1. 用系統管理員身分編輯 `C:\Program Files\PostgreSQL\17\data\postgresql.conf`：`listen_addresses = '*'`（行首有 `#` 要刪掉）。
   意思是所有網路卡都接受連線；誰能真的登入由下一點決定。
2. 編輯同資料夾的 `pg_hba.conf`，在檔案最後加一行（`<內網網段>` 的填法見上面「先決定 `<內網網段>` 要填什麼」）：

格式（`<內網網段>` 要換掉）：

```text
host    schedule    all    <內網網段>    scram-sha-256
```

例：公司電腦都是 10 開頭（這行可以直接貼進檔案）：

```text
host    schedule    all    10.0.0.0/8    scram-sha-256
```

| 欄位 | 意思 |
|---|---|
| `host` | 從網路連進來的連線 |
| `schedule` | 只能連 schedule 這個資料庫 |
| `all` | 任何資料庫帳號（還是要有正確的密碼） |
| `<內網網段>` | 只接受這個網段的電腦 |
| `scram-sha-256` | 用密碼登入（加密比對） |

3. 系統管理員 PowerShell 重啟資料庫：

```powershell
Restart-Service postgresql-x64-17
```

4. 系統管理員 PowerShell 開防火牆 5432，只給內網：

格式（不能直接執行，`<內網網段>` 要換掉）：

```text
New-NetFirewallRule -DisplayName "PostgreSQL (內網)" -Direction Inbound -Protocol TCP -LocalPort 5432 -RemoteAddress <內網網段> -Action Allow
```

例：公司電腦都是 10 開頭（可以直接執行）：

```powershell
New-NetFirewallRule -DisplayName "PostgreSQL (內網)" -Direction Inbound -Protocol TCP -LocalPort 5432 -RemoteAddress 10.0.0.0/8 -Action Allow
```

| 參數 | 意思 |
|---|---|
| `-Direction Inbound` | 別人連進來的方向 |
| `-Protocol TCP -LocalPort 5432` | PostgreSQL 的連接埠 |
| `-RemoteAddress <內網網段>` | 只允許內網的電腦 |
| `-Action Allow` | 允許 |

**成功**：從另一台內網電腦用 pgAdmin 連 `<正式機 IP>:5432` 會要求帳號密碼（步驟 2 建好帳號後就能登入）。

## 2. 建資料庫與帳號（正式機）

**這一步在做什麼**：和 README 步驟 2 一樣，用同一份 `setup-db.sql`。把開發機的 `D:\claude\Schedule\APP\docs\setup-db.sql` 複製到正式機的 `D:\Schedule\deploy\`。

```powershell
& "C:\Program Files\PostgreSQL\17\bin\psql.exe" -U postgres -f "D:\Schedule\deploy\setup-db.sql"
```

依序輸入：postgres 的密碼 → **新設** schedule_app 的密碼 → **新設** schedule_readonly 的密碼（三個都不同、都要強密碼，整個內網都連得到）。

**成功**：看到 `CREATE ROLE`、`CREATE DATABASE`、`GRANT`，沒有 `ERROR`。

接著確認 schedule_app 能開 `btree_gist`（防止同一人時段重疊要用的擴充功能）：

```powershell
& "C:\Program Files\PostgreSQL\17\bin\psql.exe" -U schedule_app -d schedule -c "CREATE EXTENSION IF NOT EXISTS btree_gist;"
```

| 參數 | 意思 |
|---|---|
| `-U schedule_app -d schedule` | 用程式帳號登入 schedule 資料庫（會問 schedule_app 的密碼） |
| `-c "..."` | 執行這一句 SQL 就結束 |

**成功**：`CREATE EXTENSION`（已經有了會是 `NOTICE: extension "btree_gist" already exists`，也算成功）。
**失敗**（`permission denied`）：把同一行的 `-U schedule_app` 改成 `-U postgres` 再跑一次（輸入 postgres 的密碼）；這台不是你管的話，請 DBA 在 schedule 資料庫執行那一句。

## 3. 打包程式（開發機）

**這一步在做什麼**：把網站編譯成正式機能直接執行的檔案（自帶 .NET，正式機不用另外裝），並產生建資料表的 SQL 檔。先停掉開發機正在跑的網站。

3-1. 產生 `migrate.sql`：

```powershell
cd "D:\claude\Schedule\APP"; dotnet restore; dotnet tool restore; dotnet build --no-restore -c Release src\Schedule.Web; dotnet ef migrations script --idempotent --no-build --configuration Release --project src\Schedule.Web -o "D:\claude\Schedule\release\migrate.sql"
```

| 指令 | 作用 |
|---|---|
| `dotnet restore` | 下載程式用到的套件 |
| `dotnet tool restore` | 安裝 `dotnet-ef` 工具 |
| `dotnet build --no-restore -c Release` | 用正式版設定編譯 |
| `dotnet ef migrations script --idempotent` | 把所有資料表變更寫成一個 SQL 檔；`--idempotent` 表示檔案會先檢查哪些做過，重跑只做沒做過的，**每次上版都可以整份跑** |
| `-o "...\migrate.sql"` | 寫到這個檔案（`release` 資料夾在 APP 外面，不會進 Git） |

**成功**：`D:\claude\Schedule\release\migrate.sql` 出現，最後一行是 `COMMIT;`。

3-2. 打包網站：

```powershell
cd "D:\claude\Schedule\APP"; dotnet restore src\Schedule.Web -r win-x64; dotnet publish src\Schedule.Web -c Release -r win-x64 --self-contained --no-restore -o "D:\claude\Schedule\release\app"
```

| 參數 | 意思 |
|---|---|
| `-r win-x64` | 打包給 64 位元 Windows |
| `--self-contained` | 把 .NET 一起打包，正式機不用裝 .NET |
| `-o "...\release\app"` | 輸出資料夾 |

**成功**：`D:\claude\Schedule\release\app\Schedule.Web.exe` 出現（整個資料夾約 140 MB）。

把整個 `D:\claude\Schedule\release` 資料夾複製到正式機（隨身碟或網路磁碟）。

## 4. 放程式與設定檔（正式機）

1. 把 `release\app` 裡的全部檔案放到 `D:\Schedule\app`，`release\migrate.sql` 放到 `D:\Schedule\deploy`。
2. 把開發機的 `docs\appsettings.Production.example.json` 複製到 `D:\Schedule\app\`，**改名**成 `appsettings.Production.json`，用記事本打開確認：

| 設定 | 範本的值 | 說明 |
|---|---|---|
| `Urls` | `http://0.0.0.0:8080` | 網站在 8080 埠接受所有網路卡的連線。8080 被佔用就換別的數字，步驟 6 的防火牆也要跟著換 |
| `ConnectionStrings:Default` | `Host=localhost;...;Username=schedule_app` | 資料庫和網站在同一台就不用改；不在同一台就把 `localhost` 改成資料庫那台的 IP。**這裡不放密碼** |
| `Logging` | 只記警告以上 | 正式機不用記每個請求 |

3. 把 `docs\set-service-password.ps1` 也複製到 `D:\Schedule\deploy\`（步驟 6 用）。

## 5. 建資料表（正式機）

**這一步在做什麼**：在空的 schedule 資料庫建 22 張資料表和初始資料（出勤狀態、假別）。之後每次更新都跑同一份檔案，只會做新的部分。

```powershell
& "C:\Program Files\PostgreSQL\17\bin\psql.exe" -U schedule_app -d schedule -v ON_ERROR_STOP=1 -f "D:\Schedule\deploy\migrate.sql"
```

| 參數 | 意思 |
|---|---|
| `-v ON_ERROR_STOP=1` | 遇到錯誤就停，不要繼續往下做 |
| `-f "...\migrate.sql"` | 執行步驟 3 產生的檔案 |

**成功**：一連串 `CREATE TABLE`、`INSERT`、`COMMIT`，沒有 `ERROR`。
**失敗**：把錯誤訊息貼給開發者，不要重跑別的東西。（第一次是空資料庫，失敗也沒有資料損失。）

（選用）要匯入開發機整理好的班別、班組、工作項目：見 README「4-1」，在正式機把指令裡的路徑換成你放 `company-seed.local.sql` 的位置。

## 6. 建 Windows 服務（正式機）

**這一步在做什麼**：讓網站變成 Windows 服務：開機自己啟動、當掉自己重開、不用一直開著視窗。服務名稱固定叫 `ScheduleWeb`（程式裡寫死，下面的指令都用這個名稱）。錯誤會寫進 Windows 事件檢視器的「應用程式」記錄，來源是 `Schedule.Web`。

6-1. 系統管理員 PowerShell 建服務：

```powershell
New-Service -Name ScheduleWeb -DisplayName "排班系統" -BinaryPathName "D:\Schedule\app\Schedule.Web.exe" -StartupType Automatic
```

| 參數 | 意思 |
|---|---|
| `-Name ScheduleWeb` | 服務名稱（指令用） |
| `-DisplayName` | 在「服務」管理員看到的名字 |
| `-BinaryPathName` | 要執行的程式 |
| `-StartupType Automatic` | 開機自動啟動 |

6-2. 當掉時自動重開（每次間隔 1 分鐘）：

```powershell
sc.exe failure ScheduleWeb reset= 86400 actions= restart/60000/restart/60000/restart/60000
```

| 參數 | 意思 |
|---|---|
| `sc.exe failure` | 設定服務失敗時要做什麼（一定要打 `.exe`，PowerShell 的 `sc` 是別的指令） |
| `reset= 86400` | 一天（86400 秒）沒再失敗就重新計數。`=` 後面的空格不能省 |
| `actions= restart/60000/...` | 前三次失敗都等 60000 毫秒（1 分鐘）後重開 |

6-3. 設定資料庫密碼（存成只有這個服務看得到的環境變數 `Database__Password`）：

```powershell
powershell -ExecutionPolicy Bypass -File "D:\Schedule\deploy\set-service-password.ps1"
```

輸入 schedule_app 的密碼。**成功**：`完成：已儲存。`

6-4. 開網站的防火牆，只給內網：

格式（不能直接執行，`<內網網段>` 要換掉）：

```text
New-NetFirewallRule -DisplayName "排班系統網站" -Direction Inbound -Protocol TCP -LocalPort 8080 -RemoteAddress <內網網段> -Action Allow
```

例：公司電腦都是 10 開頭（可以直接執行）：

```powershell
New-NetFirewallRule -DisplayName "排班系統網站" -Direction Inbound -Protocol TCP -LocalPort 8080 -RemoteAddress 10.0.0.0/8 -Action Allow
```

## 7. 啟動、建第一個超級管理者（正式機）

```powershell
Start-Service ScheduleWeb
```

**成功**：`Get-Service ScheduleWeb` 的 Status 是 `Running`。

**立刻**用正式機的瀏覽器開 `http://localhost:8080`，點「管理登入」，會出現建立第一個帳號的畫面，這組就是**超級管理者**。
（在建好之前，任何人打開都能建這組帳號，所以啟動後馬上做，建好再把網址告訴大家。）

之後內網任何電腦都用 `http://<正式機 IP 或電腦名稱>:8080` 開。

啟動失敗時看原因：

```powershell
Get-WinEvent -LogName Application -MaxEvents 20 | Where-Object { $_.ProviderName -eq "Schedule.Web" -or $_.ProviderName -eq ".NET Runtime" } | Format-List TimeCreated,Message
```

| 常見訊息 | 原因 | 處理 |
|---|---|---|
| `password authentication failed for user "schedule_app"` | 6-3 的密碼打錯 | 重跑 6-3，再 `Restart-Service ScheduleWeb` |
| `Failed to connect to ...:5432` | 資料庫沒啟動或 IP 寫錯 | `Start-Service postgresql-x64-17`；檢查 appsettings.Production.json 的 Host |
| `address already in use` / `Failed to bind` | 8080 被別的程式佔用 | 改 appsettings.Production.json 的 `Urls` 和防火牆規則的埠號 |
| `relation "..." does not exist` | 步驟 5 沒做或失敗 | 重做步驟 5 |

## 8. 備份與還原（正式機）

### 備份

**每次更新前一定要做**，平常也建議定期做（例如每週）。

```powershell
& "C:\Program Files\PostgreSQL\17\bin\pg_dump.exe" -U schedule_app -d schedule -F c -f "D:\Schedule\backup\schedule_$(Get-Date -Format yyyyMMdd_HHmm).dump"
```

| 參數 | 意思 |
|---|---|
| `pg_dump.exe` | 把整個資料庫匯出成一個檔案 |
| `-F c` | 壓縮的備份格式（還原用 pg_restore） |
| `-f "...schedule_日期_時間.dump"` | 檔名自動帶日期時間，例如 `schedule_20261210_0930.dump` |

**成功**：沒有訊息，`D:\Schedule\backup` 多一個 `.dump` 檔，大小不是 0。
備份檔要另外複製一份到別台電腦或網路磁碟：正式機壞掉時才救得回來。

### 還原

**會把目前資料庫整個換成備份當時的內容**，備份之後的修改都會不見。先停網站：

```powershell
Stop-Service ScheduleWeb
```

再還原（`<備份檔名>` 換成要還原的檔案）：

```powershell
& "C:\Program Files\PostgreSQL\17\bin\pg_restore.exe" -U schedule_app -d schedule --clean --if-exists --no-owner -v "D:\Schedule\backup\<備份檔名>.dump"
```

| 參數 | 意思 |
|---|---|
| `--clean --if-exists` | 先刪掉目前的資料表再建回備份的內容 |
| `--no-owner` | 不改資料表擁有者（都維持 schedule_app） |
| `-v` | 顯示每一步在做什麼 |

**成功**：最後沒有 `error`（`warning` 可以忽略）。然後 `Start-Service ScheduleWeb`。

## 9. 更新版本

| 順序 | 在哪 | 做什麼 |
|---|---|---|
| 1 | 開發機 | 拉到新版程式（`git pull`），做步驟 3，把 `release` 資料夾帶到正式機 |
| 2 | 正式機 | `Stop-Service ScheduleWeb` |
| 3 | 正式機 | 步驟 8 備份 |
| 4 | 正式機 | 步驟 5 跑新的 `migrate.sql`（沒改資料表也可以照跑，不會重複做） |
| 5 | 正式機 | 把 `release\app` 的檔案覆蓋到 `D:\Schedule\app`。**不要刪掉** `D:\Schedule\app\appsettings.Production.json`（release 裡沒有這個檔，覆蓋不會動到它） |
| 6 | 正式機 | `Start-Service ScheduleWeb`，用瀏覽器確認能開 |

新版有問題要退回：`Stop-Service ScheduleWeb` → 步驟 8 還原「更新前」那份備份 → 把舊版的 `app` 檔案放回去 → `Start-Service ScheduleWeb`。所以每次上版前，先把 `D:\Schedule\app` 整個複製一份（例如 `D:\Schedule\app_舊版日期`）。

## 帳號與密碼一覽

| 帳號 | 在哪 | 誰用 | 存在哪 |
|---|---|---|---|
| postgres | 資料庫 | 只有步驟 2 用 | 自己記住 |
| schedule_app | 資料庫 | 網站程式；備份、還原、建資料表 | 服務的環境變數（6-3），自己也要記住 |
| schedule_readonly | 資料庫 | 同事用 pgAdmin、Excel 查資料（只能看） | 告訴要查資料的人 |
| 超級管理者 | 網站 | 管理帳號、所有設定 | 自己記住 |
