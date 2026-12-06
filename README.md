# 排班系統

ASP.NET Core MVC（.NET 10）＋ EF Core ＋ PostgreSQL。
規格、關聯圖、架構圖放在專案外的 `參考資料` 資料夾（含真實姓名，不進 Git）。
每一份程式碼的詳細說明見 [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。

## 專案結構

```
Schedule.slnx
├ src/Schedule.Web            主程式
│  ├ Data/Entities            20 張資料表的類別
│  ├ Data/AppDbContext.cs     資料表設定（主鍵、外鍵、檢查條件、索引）
│  ├ Data/SeedData.cs         初始資料（只有通用的出勤狀態、假別）
│  ├ Data/Migrations          資料庫結構版本
│  ├ Services                 排班推算、產生班表、加班與工時、請假時數、工作分配時間軸計算
│  ├ Controllers / Views      一般畫面（不用登入）
│  └ Areas/Admin              管理模式（需要登入）
├ tests/Schedule.Tests        xUnit 測試（排班推算、加班與請假時數、工作分配時間軸，用虛構的班組與班別）
└ docs/setup-db.sql           建立資料庫與帳號
```

## 開發環境第一次設定

> 下面每個指令框都是**一整行**，在 PowerShell 裡從哪個資料夾執行都可以，複製貼上按 Enter 即可，不用改任何字。
> 密碼一律由畫面詢問時輸入（畫面不顯示），**不要把密碼打進指令或這份文件**。
>
> 專案放在 `D:\claude\Schedule\APP`。放在別的位置時，把指令裡的 `D:\claude\Schedule\APP` 換成實際路徑。
>
> 畫面出現 `>>` 代表 PowerShell 以為指令沒打完：按 **Ctrl+C** 取消後重新貼一次。

整體流程：

| 步驟 | 做什麼 | 做幾次 |
|---|---|---|
| 1 | 安裝資料庫軟體 PostgreSQL，並鎖成只有本機能連 | 每台電腦一次 |
| 2 | 在 PostgreSQL 裡建立空的 `schedule` 資料庫和兩個帳號 | 每台電腦一次 |
| 3 | 告訴程式 `schedule_app` 的密碼 | 每台電腦一次（改密碼時再做） |
| 4 | 在 `schedule` 資料庫裡建立 20 張資料表和初始資料 | 第一次，以及之後資料表結構有變動時 |
| 5 | 啟動網站 | 每次要用時 |

### 1. 安裝 PostgreSQL 17

**這一步在做什麼**：PostgreSQL 是存放所有班表資料的資料庫軟體。開發機和正式伺服器要用同一個大版本（這裡用 17），避免開發機能用、伺服器不能用的情況。

到 <https://www.postgresql.org/download/windows/> 下載 EDB 的 17.x 安裝程式，安裝過程：

| 畫面 | 選擇 | 原因 |
|---|---|---|
| Select Components | 勾 PostgreSQL Server、Command Line Tools（pgAdmin 可選） | Server 是資料庫本體；Command Line Tools 含步驟 2 要用的 `psql`；pgAdmin 是看資料的視窗工具 |
| Password | 設定 **postgres** 的密碼，自己記住 | postgres 是整套資料庫的超級管理員，只在步驟 2 用一次 |
| Port | 保留 5432 | 程式預設連 5432；這只是本機內部的門牌號碼，下面會鎖成外部連不到 |
| Locale | 選 **C** | 排序規則固定，開發機與伺服器結果一致 |
| 結束時的 Stack Builder | 按 Cancel | 下載額外套件的工具，用不到 |

裝完後，讓開發機的資料庫**只有本機連得到**（內網、ZeroTier、外部都連不到）。

**為什麼**：安裝程式預設可能接受所有網路卡的連線；開發機只有自己的程式要連，不需要對外開放。

1. 用系統管理員身分編輯 `C:\Program Files\PostgreSQL\17\data\postgresql.conf`，改成 `listen_addresses = 'localhost'`（行首若有 `#` 一併刪除）。
   這行決定 PostgreSQL 在哪些網路介面上接受連線；`localhost` 表示只接受本機。
2. 檢查同資料夾的 `pg_hba.conf`，`host` 開頭的規則只留 `127.0.0.1/32` 和 `::1/128`。
   這個檔案決定「哪些 IP 可以用哪個帳號登入」；這兩個位址都代表本機。
3. 用**系統管理員身分**開 PowerShell，重啟服務，讓上面的修改生效：

```powershell
Restart-Service postgresql-x64-17
```

| 參數 | 意思 |
|---|---|
| `Restart-Service` | PowerShell 指令：停止再啟動一個 Windows 服務 |
| `postgresql-x64-17` | PostgreSQL 17 安裝後建立的服務名稱（可在「服務」管理員看到） |

4. 確認只聽本機。結果只能看到 `127.0.0.1`、`::1`；看到 `0.0.0.0` 或 `::` 表示第 1 點沒改成功：

```powershell
Get-NetTCPConnection -LocalPort 5432 -State Listen | Format-Table LocalAddress,LocalPort
```

| 參數 | 意思 |
|---|---|
| `Get-NetTCPConnection` | 列出這台電腦的網路連線與等待連線的連接埠 |
| `-LocalPort 5432` | 只看本機 5432 這個連接埠 |
| `-State Listen` | 只看「正在等別人連進來」的狀態 |
| `\|` | 把前面的結果交給後面的指令 |
| `Format-Table LocalAddress,LocalPort` | 用表格只顯示「在哪個位址等」和「哪個連接埠」兩欄 |

5. 確認防火牆沒有開放 PostgreSQL。要沒有任何結果；有的話到「Windows Defender 防火牆 → 進階設定 → 輸入規則」停用該規則：

```powershell
Get-NetFirewallRule -Direction Inbound -Enabled True | Where-Object { $_.DisplayName -like "*Postgre*" }
```

| 參數 | 意思 |
|---|---|
| `Get-NetFirewallRule` | 列出 Windows 防火牆規則 |
| `-Direction Inbound` | 只看「輸入」規則（別人連進來） |
| `-Enabled True` | 只看目前啟用中的規則 |
| `Where-Object { ... }` | 篩選：只留下符合大括號條件的 |
| `$_.DisplayName -like "*Postgre*"` | 條件：規則名稱含有 Postgre（`*` 代表任意文字） |

### 2. 建立資料庫與帳號

**這一步在做什麼**：用超級管理員 postgres 登入，執行 `docs\setup-db.sql`，內容是：

1. 建立兩個帳號 `schedule_app`、`schedule_readonly`
2. 建立空的資料庫 `schedule`（UTF8 編碼，擁有者是 `schedule_app`，所以程式能在裡面建資料表）
3. 讓 `schedule_readonly` 只能查詢，包括之後才建立的資料表

此時資料庫還是空的，資料表在步驟 4 才建立。

```powershell
& "C:\Program Files\PostgreSQL\17\bin\psql.exe" -U postgres -f "D:\claude\Schedule\APP\docs\setup-db.sql"
```

| 參數 | 意思 |
|---|---|
| `&` | PowerShell 執行「用引號包住的程式路徑」時要加在前面 |
| `"C:\...\psql.exe"` | PostgreSQL 的命令列工具，用來連資料庫、執行 SQL |
| `-U postgres` | 用哪個帳號登入（U = User），這裡用超級管理員 postgres |
| `-f "...\setup-db.sql"` | 執行這個檔案裡的 SQL（f = file），執行完就結束 |
| （沒寫的） | 主機預設 localhost、連接埠預設 5432、資料庫預設 postgres |

會依序詢問三個密碼（輸入時畫面不顯示，打完按 Enter，不要留空）：

| 順序 | 提示 | 輸入 |
|---|---|---|
| 1 | `使用者 postgres 的密碼` | 安裝時設定的 postgres 密碼 |
| 2 | `Password for schedule_app` | **新設**：排班系統程式連線用（讀寫）。步驟 3 要再輸入一次同一個 |
| 3 | `Password for schedule_readonly` | **新設**：給人查資料用（唯讀），與上一個不同 |

三個帳號的用途：

| 帳號 | 用途 |
|---|---|
| `postgres` | 整套 PostgreSQL 的超級管理員，只在這一步用 |
| `schedule_app` | 排班系統程式用，只能存取 `schedule` 資料庫 |
| `schedule_readonly` | 用 pgAdmin、Excel 等工具查資料，只能看不能改 |

**成功**：看到 `CREATE ROLE`、`CREATE DATABASE`、`GRANT`，且沒有 `ERROR`。
**注意**：只能跑一次；重跑會出現「role already exists」，表示之前已經建好了，不用再跑。

### 3. 把 schedule_app 的密碼告訴程式

**這一步在做什麼**：步驟 2 在 PostgreSQL 那邊設了 schedule_app 的密碼（裝鎖），這一步把**同一個密碼**交給程式（給鑰匙），程式連資料庫時才開得了鎖。

密碼不寫在專案檔案裡（會進 Git），而是存在 Windows 使用者資料夾的 User Secrets：
`%APPDATA%\Microsoft\UserSecrets\e591775c-537c-4111-85a9-6851956c5542\secrets.json`
（專案資料夾外、不會進 Git、只在這台電腦、沒有加密）。程式啟動時會自動讀取。

```powershell
powershell -ExecutionPolicy Bypass -File "D:\claude\Schedule\APP\docs\set-db-password.ps1"
```

| 參數 | 意思 |
|---|---|
| `powershell` | 開一個新的 PowerShell 來執行腳本 |
| `-ExecutionPolicy Bypass` | Windows 預設禁止執行 `.ps1` 腳本檔；這個參數只對這一次執行放行，不會改電腦的設定 |
| `-File "...\set-db-password.ps1"` | 要執行的腳本檔 |

腳本裡做的事：詢問密碼（`Read-Host -AsSecureString`，輸入不顯示）→ 執行
`dotnet user-secrets set "Database:Password" <密碼> --project src\Schedule.Web`：

| 參數 | 意思 |
|---|---|
| `dotnet user-secrets set` | 在 User Secrets 存一個設定值 |
| `Database:Password` | 設定的名稱；程式（`Program.cs`）用這個名稱讀取資料庫密碼 |
| `--project src\Schedule.Web` | 存給哪個專案；依專案裡的 UserSecretsId 決定存到哪個資料夾 |

畫面出現「schedule_app 的密碼」時輸入，按 Enter。
**成功**：看到 `完成：已儲存。`
之後改了 schedule_app 的密碼，再跑一次這行即可。

這個步驟只在開發機做；正式伺服器改用環境變數，見下方「正式伺服器」。

### 4. 建立資料表

**這一步在做什麼**：在步驟 2 建好的空資料庫 `schedule` 裡，依照程式裡的資料表定義（`src\Schedule.Web\Data\Migrations`）建立資料表。指令有三段，用 `;` 串成一行：

| 指令 | 作用 |
|---|---|
| `cd "D:\claude\Schedule\APP"` | 切到專案資料夾，後面兩段要在這裡執行 |
| `dotnet tool restore` | 安裝專案指定版本的 `dotnet-ef` 工具（版本記在 `dotnet-tools.json`），已經裝過會直接略過 |
| `dotnet ef database update --project src\Schedule.Web` | 編譯程式 → 用 schedule_app 帳號連到資料庫 → 執行還沒做過的 Migration |
| `;` | 分隔多個指令，依序執行 |

`dotnet ef database update` 的參數：

| 參數 | 意思 |
|---|---|
| `dotnet ef` | Entity Framework 工具：管理資料表結構 |
| `database update` | 把資料庫更新到程式裡最新的 Migration |
| `--project src\Schedule.Web` | 資料表定義和 Migration 在哪個專案；連線字串也從這個專案的設定（`appsettings.json` + User Secrets）讀 |

Migration 執行的內容：

- 建立 20 張資料表（人員、班組、班別、出勤、加班、請假、工作安排…）與主鍵、外鍵、檢查條件、索引
- 開啟 `btree_gist` 擴充功能，用來防止同一人的班組期間重疊
- 寫入初始資料：出勤狀態（上班、輪休、國定假日、休息日加班、請假）、假別（特休、事假、病假、公假、其他假）。班別、班組、產線機台、工作項目不在這裡，之後在「設定」畫面新增
- 在 `__EFMigrationsHistory` 資料表記錄做過哪些 Migration，所以重跑不會重複建立

```powershell
cd "D:\claude\Schedule\APP"; dotnet tool restore; dotnet ef database update --project src\Schedule.Web
```

**成功**：最後一行是 `Done.`
第一次執行時前面會出現一段 `fail: ... SELECT ... FROM "__EFMigrationsHistory"`，是正常的：EF 先查紀錄表，第一次還不存在，接著就會建立。
**之後**：拉到新版程式、資料表結構有改時，再跑一次同一行，只會套用新的部分，資料不會被清掉。

常見錯誤：

| 訊息 | 原因 | 處理 |
|---|---|---|
| `Build failed`，訊息有 `being used by another process` | Visual Studio 或其他視窗正在執行這個網站，檔案被鎖住 | 停止 Visual Studio 的執行（Shift+F5）或關掉執行網站的視窗，再跑一次。還是一樣：開「工作管理員 → 詳細資料」，結束 `Schedule.Web.exe` |
| `password authentication failed for user "schedule_app"` | 步驟 3 存的密碼和步驟 2 設的不同 | 重做步驟 3 |
| `Failed to connect to 127.0.0.1:5432` | PostgreSQL 服務沒有啟動 | 用系統管理員身分執行 `Start-Service postgresql-x64-17` |

### 4-1. （選用）一次匯入自己單位的班別、班組、工作項目

**這一步在做什麼**：步驟 4 只建立了通用的出勤狀態。班別時段（幾點到幾點）、班組和輪班規則、工作項目是各單位自己的資料，**不寫在程式碼裡、也不進 Git**。

- **一般做法**：跳過這一步。網站開起來後，到「設定 → 班別時段」「設定 → 班組與輪班」「設定 → 工作項目」用畫面新增。
- **要一次搬很多筆時**（例如把開發機的設定搬到正式伺服器）：寫成本機的 SQL 檔 `docs\company-seed.local.sql`，用 schedule_app 帳號執行。這個檔名結尾是 `.local.sql`，`.gitignore` 會排除它，不會被提交。已經有的資料不會重複新增。

```powershell
& "C:\Program Files\PostgreSQL\17\bin\psql.exe" -U schedule_app -d schedule -f "D:\claude\Schedule\APP\docs\company-seed.local.sql"
```

| 參數 | 意思 |
|---|---|
| `-U schedule_app` | 用系統帳號登入（會問 schedule_app 的密碼） |
| `-d schedule` | 連到 schedule 資料庫 |
| `-f "...\company-seed.local.sql"` | 執行這個檔案 |

**成功**：看到 `INSERT 0 2`、`INSERT 0 3` 這類訊息，最後是 `COMMIT`。數字是這次新增的筆數，已經有的會顯示 0。

### 5. 執行

**這一步在做什麼**：編譯並啟動網站。網站啟動後會連到資料庫，用瀏覽器就能操作。

```powershell
dotnet run --project "D:\claude\Schedule\APP\src\Schedule.Web" --launch-profile http
```

| 參數 | 意思 |
|---|---|
| `dotnet run` | 編譯並執行程式 |
| `--project "...\Schedule.Web"` | 要執行哪個專案 |
| `--launch-profile http` | 使用 `Properties\launchSettings.json` 裡名為 http 的設定：網址 `http://localhost:5068`、開發模式 |

看到 `Now listening on: http://localhost:5068` 就可以用瀏覽器開 <http://localhost:5068>。
這個視窗要保持開著，網站才會繼續執行；按 Ctrl+C 停止。也可以改用 Visual Studio 開 `Schedule.slnx` 按 F5 執行，效果相同。

第一次點「管理登入」會要求建立管理員帳號。

## 正式伺服器

步驟 1、2 的做法相同（同一份 `setup-db.sql`；選用的 4-1 本機 SQL 檔要另外帶過去），差別如下，細節寫在部署手冊：

| 項目 | 開發機 | 正式伺服器 |
|---|---|---|
| `listen_addresses` | `'localhost'` | 伺服器內網 IP 或 `'*'` |
| `pg_hba.conf` | 只有 `127.0.0.1/32`、`::1/128` | 加一行 `host schedule all <內網網段> scram-sha-256`，只開放給內網 |
| 防火牆 5432 | 不開 | 只允許內網網段 |
| 程式的資料庫密碼 | User Secrets | 環境變數 `Database__Password` |
| 需要安裝的 .NET | SDK 10（開發、編譯用） | 不用 SDK：在開發機 `dotnet publish` 打包，複製到伺服器；伺服器只需 ASP.NET Core Runtime 10，或打包成自帶 runtime（self-contained）就什麼都不用裝 |
| 建立資料表 | `dotnet ef database update` | 開發機產生 SQL 檔（`dotnet ef migrations script --idempotent`），在伺服器用 psql 執行 |
| 執行方式 | `dotnet run` | 打包後的程式以 Windows 服務或 IIS 執行 |
| 使用者 | 本機瀏覽器 | 內網任何電腦用瀏覽器開 `http://伺服器:連接埠`，不用安裝任何東西 |

密碼都要設強密碼：伺服器上整個內網都連得到 5432。

## 使用流程

上方功能列：

| 功能 | 內容 | 需要登入 |
|---|---|---|
| 班表 | 月班表（每人每天）、產生班表 | 產生班表要 |
| 工作分配（首頁） | 某一天的工作分配表：當天上班的人每人一直行、每小時一橫列，色塊是那段時間做的工作（產線、機台、工作項目）；誰休息請假；每日備註 | 看不用；新增、修改工作和備註要登入 |
| 加班請假 | 加班：登記、當月清單、每人累計、超過每日工時或每月加班上限會提醒。請假：選開始～結束的日期時間，依每天的班自動切開、當月清單、每人每種假別時數 | 要 |
| 統計 | 每月加班時數報表、匯出（開發中） | 不用 |
| 設定 | 人員、班組與輪班、班別時段、假別、國定假日、產線與機台、工作項目；帳號（開發中） | 要 |

第一次使用，班表和工作分配首頁會顯示步驟引導：

1. 建立管理員帳號
2. 設定 → 班別時段：新增日班、夜班等時段（名稱建議用「日班」「夜班」「常日班」，月班表格子會顯示第一個字；同時設定顏色、每月加班上限、每日工時上限）
3. 設定 → 班組與輪班：新增班組，設定上幾天休幾天、起算日
4. 設定 → 人員：新增人員，同時指定班組、班別時段、開始日
5. 班表 → 產生班表：選月份，一次產生兩個月

功能列的項目統一定義在 `src/Schedule.Web/Navigation/NavMenu.cs`。

日期一律是「年/月/日」：日期欄位顯示成 `2026/12/07`（不跟著電腦語系變成 12/07/2026），可以直接打 `2026/12/7`、`2026-12-07` 或 `20261207`，也可以按右邊的 📅 從月曆選；月份欄位顯示成 `2026/12`。畫面上列出的日期（起算日、在職期間、班表已產生到…）也都是 `2026/12/07`。

### 月班表怎麼看

- 顏色對照表：右上角的「班別顏色對照」按鈕，點一下展開每種顏色代表什麼，再點一下收起來
- 上班日：格子的字和底色跟著「班別時段」的設定（字＝「格子顯示字」，沒填就用名稱第一個字）
- 休、國定假日、休息日加班（綠色「加」）：用系統內建出勤狀態的顏色
- 格子下面的紅字 `+2`：那天登記了 2 小時加班；滑鼠移到格子上會顯示完整說明（包含當天的工作分配）
- 請假：格子從左到右代表那天的班（到班～離班），請假的時段塗上假別顏色（顏色在「設定 → 假別」設定），下面咖啡色字 `-4` 是請假時數（扣掉休息）。例如日班請上半天，左半邊變色；整天請假整格變色，字改成假別的字（特、病…）
- 每個人排在「目前」所屬的班組底下；月中調過班組的人，調之前的日子照舊顯示

### 設定國定假日

設定 → 國定假日：每年一張清單，‹ › 切換年份。

1. 填日期、名稱，選「放假」或「補班」，按「新增」
2. 只影響「照星期排」而且勾了「跟國定假日」的班組：上班日遇到放假變成國定假日，休息日遇到補班變成上班。週期輪班的班組不受影響。頁面上方會列出目前跟國定假日的班組；沒有的話會用紅字提醒
3. 新增或刪除**今天以後**的日子，那天已經產生的班表會自動重算（手動改過的不動）；今天以前的不改
4. 名稱或種類打錯時，刪掉再新增一次

建議每年年底先把下一年的國定假日輸入好，再產生 1 月的班表。

### 登記加班

1. 加班請假 → 加班，先看到這個月的加班清單；按上方「＋ 新增加班」進到登記畫面
2. 先勾選誰要加班（列出所有在職人員，可以多選、可以搜尋）；每個人右邊的色塊是他在所選日期的班別
3. 再選日期和時間：開始時間自動帶入勾選的人當天的下班時間；時間以 15 分鐘為單位，結束早於開始代表跨夜。勾選的人那天沒有班表會用紅字提醒
4. 如果會超過「每日工時上限」或「每月加班上限」，表單下方會出現黃色提醒；只是提醒，仍可登記
5. 按「登記」，回到加班清單。清單可以篩選人員、編輯、刪除（會跳視窗確認），右邊是每人本月累計（班別固定加班＋登記加班）

計算方式：

| 項目 | 怎麼算 | 上限在哪裡設 |
|---|---|---|
| 當天工時 | 上班日＝班別「到班～離班」扣休息＋當天加班；休息日只算加班 | 班別時段的「每日工時上限」（預設 12；休息日沒有班別，用 12） |
| 本月加班 | 每個上班日的班別固定加班＋登記的加班 | 班別時段的「每月加班上限」（預設 46；用當月最後所屬班別的上限） |

休息日來加班時，那天會改成「休息日加班」並標成手動修改，重新產生班表不會蓋掉；刪掉那天最後一筆加班會還原成休息。有加班紀錄的日子，重新產生班表時也不會被刪掉。

### 登記請假

1. 加班請假 → 請假，先看到這個月的請假清單；按上方「＋ 新增請假」進到登記畫面
2. 勾選誰要請假（和加班一樣可以多選、搜尋）
3. 選假別（特休、事假、病假、公假、其他假；要新增或改顏色到「設定 → 假別」）
4. 選開始日期、開始時間、結束日期、結束時間（15 分鐘為單位）。勾人後會自動帶入他那天的整個班；勾選的人班別相同時，有「上半天」「下半天」「整個班」按鈕，旁邊顯示扣掉休息後的時數
   - 系統依每天的班切成每天一筆，例如 12/5 13:00 ～ 12/7 12:00 → 12/5 下午、12/6 整天、12/7 上午
   - 休息日、休息時間、班以外的時間不算；夜班跨過午夜也照樣切（例如 12/6 01:00～05:00 算在 12/5 的夜班）
5. 按「登記」，回到請假清單。清單可以篩選人員、編輯、刪除（會跳視窗確認），右邊是每人本月每種假別的時數。跨好幾天的請假是每天一筆，要整段取消就每筆都刪

請滿整個班時，那天的狀態會改成「請假」（重新產生班表不會蓋掉，也不算班別固定加班）；刪掉或改短後會改回上班。當天工時（加班的每日上限提醒）會扣掉請假時數。

### 分配工作

先到「設定 → 產線與機台」建產線和機台（機台類型要和「設定 → 工作項目」的「適用機台類型」寫法一樣），以及「設定 → 工作項目」建工作類別和項目。

1. 首頁「工作分配」（要登入才能安排；沒登入只能看）：選日期（‹ › 或直接選），下面同一個班別（例如日班）的人不分班組並排在同一張表，每人一直行、每小時一橫列（從到班時間開始）。有人登記了加班，表會往前或往後延長到涵蓋加班時間（標題寫「加班到 20:30」），加班的人那段是半透明的綠色斜紋、蓋在工作色塊上面、標「加班」（一眼看出哪段工作是加班），其他人延長出來的那段是灰底（不在班內）。整天請假、休息的人不會列出來
2. 在某個人的直行空白處**按住往下拖一段** → 放開後進到新增頁，時間就是拖過的那幾格（以一格＝一小時為單位，不用對準分鐘；要精確到 5 分鐘，等色塊出來再拖上下緣調整）；點兩下空白格子是那一列起一小時（點一下不會動作）；或按右上「＋ 新增工作」，預設整個班
3. 選時間（或勾「整個班」）→ 產線 → 機台（只列出這條產線的）→ 工作項目（選了機台時只列出這台機台類型能做的）→ 勾要派的人（只列當天上班的，可以多選）
4. 存檔後回到分配表，工作是一塊色塊（顏色＝工作類別的顏色），上面直接寫時間、產線・機台・工作項目（有選產線、機台才寫）和說明。點兩下色塊進修改頁（點一下不會動作）。時間都以 5 分鐘為單位
   - **改時間長短**：滑鼠移到色塊上，右上角、右下角會出現小把手，上下拖曳就直接改開始、結束時間
   - **移動、轉派**：按住色塊中間拖到任意一格，放開就搬過去：上下拖是改時間（長度不變），拖到別人的直行就轉給他（例如 PM 往後延一小時、或改給別人做）
5. 色塊右上角的「⋯」有選單：**修改**、**複製**、**刪除**。按「複製」後點任意一個人的任意一格，就複製一份給他、從那裡開始（Esc 取消）。修改頁也有「複製成新工作」，會帶入時間和內容，再選人（也可以換日期）
6. **拖到班外會問要不要報加班**：新增、移動、複製、拉長色塊時，只要時間超出那個人的班（和已登記的加班），會跳出視窗，只寫加班上限到幾點（例如「小明 加班上限到 22:00（每日工時上限）」），按鈕：
   - **加班到 21:45**：照放，超出的部分幫他登記加班（15 分鐘為單位往外取整，例如做到 20:10 → 加班到 20:15；和原本的加班相接就直接延長那一筆）。拖一段新增時是到新增頁，「超出班的部分幫他報加班」已經勾好
   - **不加班**：放回能上班的時間裡（移動、複製長度不變，往前或往後挪；拉長、新增就切掉超出的部分）
   - 上限依**每日工時上限**和**每月加班上限**（在「班別時段」設定）算。超過上限時第一個按鈕會變成「加班到 22:00」（剛好到上限），只報到上限為止，工作也縮到（或往前挪到）那個時間為止
   - 到班前加班的按鈕寫「06:30 開始加班」
   - 拖到表的最上面或最下面停住，表會一列一列長出來（約 0.4 秒一列），最多長到某個人的每日工時上限
   - 新增、修改頁也可以自己勾「超出班的部分幫他報加班」
7. 同一個人時間重疊、或工作超出他的班（加班時間算在班內），只會黃色提醒、照樣存；表上重疊的會在那個人的直行裡左右並排並加紅框，超出班的用虛線框
8. 灰色斜線是休息時間，淡色區塊是請假的時段
9. 上方的「每日備註」寫交接、注意事項，按「儲存備註」；清空再儲存就刪掉

沒登入的人打開「工作分配」只看得到分配表和每日備註，不能新增或修改。

在「班表」把滑鼠移到某個人某一天的格子上，會馬上跳出說明框，列出那天的班和**工作分配的各時段內容**；有分配工作的格子右上角有一個藍點。在格子上**點兩下**（不用登入），會直接跳到那天的「工作分配」。

## 測試

```powershell
dotnet test
```

## 設定與密碼

| 設定 | 開發環境 | 正式環境 |
|---|---|---|
| 連線字串（不含密碼） | `appsettings.json` 的 `ConnectionStrings:Default` | 同左，或環境變數 `ConnectionStrings__Default` |
| 資料庫密碼 | User Secrets `Database:Password` | 環境變數 `Database__Password` |

## 修改資料表結構

```powershell
dotnet ef migrations add <名稱> --project src\Schedule.Web -o Data/Migrations
dotnet ef database update --project src\Schedule.Web
```

Migration 檔案要一起提交到 Git。

### 拉到新版程式之後

新版如果有改資料表（`Data/Migrations` 多了檔案），先停掉正在執行的網站，再跑一次步驟 4 的指令，只會套用新的部分，資料不會被清掉：

```powershell
cd "D:\claude\Schedule\APP"; dotnet ef database update --project src\Schedule.Web
```

| Migration | 內容 |
|---|---|
| `InitialCreate` | 建立全部資料表與初始資料 |
| `RestDayOvertimeColor` | 出勤狀態「加班」改名「休息日加班」、改綠色 |
| `ShiftShortName` | 班別時段加「格子顯示字」 |
| `ShiftDailyHourCap` | 班別時段加「每日工時上限」（預設 12 小時） |
| `LeaveTypes` | 假別加「格子顯示字」；新增特休、事假、病假、公假，原本的「請假」改名「其他假」 |
