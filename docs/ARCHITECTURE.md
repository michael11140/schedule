# 排班系統：程式架構介紹

這份文件說明專案裡每一份程式碼在做什麼。安裝、執行步驟請看 [README](../README.md)。

- 技術：ASP.NET Core MVC（.NET 10）＋ Entity Framework Core 10 ＋ PostgreSQL 17
- MVC 的分工：
  - **Model**：資料長什麼樣子（資料表、畫面要用的資料）
  - **View**：畫面（`.cshtml`，HTML 夾 C#）
  - **Controller**：收到網址請求 → 查資料 → 決定顯示哪個 View
- 網址對應規則：`/{Controller}/{Action}/{id}`，例如 `/Schedule/Index` 會執行 `ScheduleController.Index()`。
  管理功能放在 Admin 區（Area），網址前面多一段 `/Admin`，例如 `/Admin/Employees/Edit/E001`。

---

## 一、程式碼總覽

點檔名會跳到本文件裡的詳細說明；詳細說明的標題再點一次，才會開啟程式碼本身。

### 啟動與設定

| 程式碼 | 用途 |
|---|---|
| [Program.cs](#program) | 程式進入點：連資料庫、登入機制、網址規則 |
| [appsettings.json](#appsettings) | 設定檔：資料庫連線字串（不含密碼） |
| [appsettings.Development.json](#appsettings) | 開發環境的記錄等級 |
| [Properties/launchSettings.json](#launchsettings) | 開發時的啟動設定（網址、埠號） |
| [Schedule.Web.csproj](#csproj) | 專案檔：.NET 版本、使用的套件 |

### Controllers（控制器）

| 程式碼 | 網址 | 用途 |
|---|---|---|
| [TodayController.cs](#c-today) | `/`、`/Today` | 工作分配（首頁，原本的「今日」）：某天的工作分配表、誰休息請假、每日備註 |
| [ScheduleController.cs](#c-schedule) | `/Schedule` | 月班表 |
| [OvertimeController.cs](#c-overtime) | `/Overtime` | 加班：登記、清單、本月累計、上限提醒 |
| [LeaveController.cs](#c-leave) | `/Leave` | 請假：登記一段時間（依每天的班切開）、清單、本月請假時數 |
| [TasksController.cs](#c-tasks) | `/Tasks` | 工作分配：每人一直行、每小時一橫列的分配表，新增修改刪除工作、每日備註 |
| [AccountController.cs](#c-account) | `/Account/...` | 登入、登出、建立第一組管理員、改密碼 |
| [HomeController.cs](#c-home) | `/Home/...` | 舊網址轉址、錯誤頁 |
| [StatsController.cs](#c-stats) | `/Stats` | 統計：每月加班表、匯出 CSV |
| [Areas/Admin/Controllers/EmployeesController.cs](#c-employees) | `/Admin/Employees` | 人員管理、調班組、修改／刪除班組期間歷史 |
| [Areas/Admin/Controllers/GenerateController.cs](#c-generate) | `/Admin/Generate` | 產生班表 |
| [Areas/Admin/Controllers/CrewsController.cs](#c-crews) | `/Admin/Crews` | 設定：班組與輪班 |
| [Areas/Admin/Controllers/ShiftsController.cs](#c-shifts) | `/Admin/Shifts` | 設定：班別時段 |
| [Areas/Admin/Controllers/LeaveTypesController.cs](#c-leavetypes) | `/Admin/LeaveTypes` | 設定：假別 |
| [Areas/Admin/Controllers/HolidaysController.cs](#c-holidays) | `/Admin/Holidays` | 設定：國定假日 |
| [Areas/Admin/Controllers/TaskItemsController.cs](#c-taskitems) | `/Admin/TaskItems` | 設定：工作類別與工作項目 |
| [Areas/Admin/Controllers/LinesController.cs](#c-lines) | `/Admin/Lines` | 設定：產線與機台 |
| [Areas/Admin/Controllers/SettingsController.cs](#c-settings) | `/Admin/Settings/...` | 舊網址轉址 |
| [Areas/Admin/Controllers/UsersController.cs](#c-users) | `/Admin/Users` | 帳號管理：新增次級管理者、重設密碼（只有超級管理者） |

### Views（畫面）

| 程式碼 | 畫面 |
|---|---|
| [Views/Shared/_Layout.cshtml](#v-layout) | 每一頁共用的外框：上方功能列、訊息 |
| [Views/Shared/_GettingStarted.cshtml](#v-gettingstarted) | 第一次使用的步驟引導 |
| [Views/Shared/Error.cshtml](#v-error) | 錯誤頁 |
| [Views/Shared/_ValidationScriptsPartial.cshtml](#v-validation) | 表單即時檢查的 JavaScript |
| [Views/Shared/_QuarterTime.cshtml](#v-quartertime) | 時間選擇：小時＋分鐘下拉（加班請假 15 分鐘、工作分配 5 分鐘為單位） |
| [Views/Today/Index.cshtml](#v-today) | 工作分配（首頁） |
| [Views/Schedule/Index.cshtml](#v-schedule) | 月班表 |
| [Views/Overtime/Index.cshtml](#v-overtime-index) | 加班列表：當月清單、本月累計、「＋ 新增加班」按鈕 |
| [Views/Overtime/Create.cshtml](#v-overtime-create) | 新增加班（登記表單） |
| [Views/Overtime/Edit.cshtml](#v-overtime-edit) | 編輯一筆加班 |
| [Views/Leave/Index.cshtml](#v-leave-index) | 請假列表：當月清單、本月請假時數、「＋ 新增請假」按鈕 |
| [Views/Leave/Create.cshtml](#v-leave-create) | 新增請假（登記表單） |
| [Views/Leave/Edit.cshtml](#v-leave-edit) | 編輯一筆請假 |
| [Views/Shared/_TaskBoard.cshtml](#v-taskboard) | 工作分配表（每人一直行、每小時一橫列），顯示在工作分配首頁 |
| [Views/Tasks/Form.cshtml](#v-worktasks-form) | 新增、修改一筆工作 |
| [Views/Account/Login.cshtml](#v-login) | 管理登入 |
| [Views/Account/Setup.cshtml](#v-setup) | 建立第一組管理員 |
| [Views/Account/ChangePassword.cshtml](#v-changepw) | 改密碼 |
| [Areas/Admin/Views/Employees/Index.cshtml](#v-emp-index) | 人員清單 |
| [Areas/Admin/Views/Employees/Create.cshtml](#v-emp-create) | 新增人員 |
| [Areas/Admin/Views/Employees/Edit.cshtml](#v-emp-edit) | 編輯人員、調班組 |
| [Areas/Admin/Views/Generate/Index.cshtml](#v-generate) | 產生班表 |
| [Areas/Admin/Views/Crews/Index.cshtml](#v-crews-index) | 班組清單 |
| [Areas/Admin/Views/Crews/Edit.cshtml](#v-crews-edit) | 新增、編輯班組（含輪班預覽） |
| [Areas/Admin/Views/Shifts/Index.cshtml](#v-shifts-index) | 班別時段清單 |
| [Areas/Admin/Views/Shifts/Edit.cshtml](#v-shifts-edit) | 新增、編輯班別時段 |
| [Areas/Admin/Views/LeaveTypes/Index.cshtml](#v-leavetypes) | 假別清單 |
| [Areas/Admin/Views/LeaveTypes/Edit.cshtml](#v-leavetypes) | 新增、編輯假別 |
| [Areas/Admin/Views/Holidays/Index.cshtml](#v-holidays) | 國定假日清單＋新增 |
| [Areas/Admin/Views/Users/Index.cshtml](#v-users) | 帳號管理 |
| [Areas/Admin/Views/TaskItems/Index.cshtml](#v-tasks-index) | 工作類別與項目 |
| [Areas/Admin/Views/TaskItems/Category.cshtml](#v-tasks-category) | 新增、編輯工作類別 |
| [Areas/Admin/Views/TaskItems/Item.cshtml](#v-tasks-item) | 新增、編輯工作項目 |
| [Areas/Admin/Views/Lines/Index.cshtml](#v-lines-index) | 產線與機台 |
| [Areas/Admin/Views/Lines/Line.cshtml](#v-lines-line) | 新增、編輯產線 |
| [Areas/Admin/Views/Lines/Equipment.cshtml](#v-lines-equipment) | 新增、編輯機台 |
| [Views/_ViewImports.cshtml、_ViewStart.cshtml](#v-imports) | 所有 View 共用的 using 與外框設定 |
| [Areas/Admin/Views/_ViewImports.cshtml、_ViewStart.cshtml](#v-imports) | Admin 區的同上設定 |

### Models（資料）

| 程式碼 | 內容 |
|---|---|
| [Data/Entities/Scheduling.cs](#m-scheduling) | 排班設定：班別時段、班組、班組分段、國定假日、人員、人員班組期間 |
| [Data/Entities/Daily.cs](#m-daily) | 每日資料：出勤、加班、請假、工作安排、工作指派、每日備註 |
| [Data/Entities/Masters.cs](#m-masters) | 基本資料：管理員、出勤狀態、假別、工作類別與項目、產線、機台 |
| [Data/Entities/Codes.cs](#m-codes) | 固定代碼值（WORK、OFF、CYCLE…） |
| [Data/AppDbContext.cs](#m-dbcontext) | 資料表設定：主鍵、外鍵、檢查條件、索引 |
| [Data/SeedData.cs](#m-seed) | 初始資料：通用的出勤狀態、假別 |
| [Data/Migrations/](#m-migrations) | 資料表結構的版本紀錄 |
| [Models/ErrorViewModel.cs](#m-error) | 錯誤頁的資料 |
| 畫面用的 Model（寫在 Controller 檔案裡） | `TodayViewModel`、`MonthViewModel`、`LoginInput`、`EmployeeInput`… |

### Services（商業邏輯）與其他

| 程式碼 | 用途 |
|---|---|
| [Services/RotationCalculator.cs](#s-rotation) | 算某班組某天上班還是休息 |
| [Services/SchedulePlanner.cs](#s-planner) | 算出每人每天的班，並和現有資料比對 |
| [Services/ScheduleGenerator.cs](#s-generator) | 產生班表：讀資料庫 → 計算 → 寫回 |
| [Services/SetupStatus.cs](#s-setupstatus) | 第一次使用的進度 |
| [Services/OvertimeCalculator.cs](#s-overtime) | 加班時數、當天工時、每月累計與上限 |
| [Services/LeaveCalculator.cs](#s-leave) | 請假時數（扣休息）、是否整天、月班表格子的請假色塊 |
| [Services/DayLook.cs](#s-daylook) | 一天的出勤在畫面上顯示的字和顏色 |
| [Services/CrewPeriodChain.cs](#s-crewperiodchain) | 修改、刪除班組期間歷史時，前後期間怎麼接 |
| [Services/TaskTimeline.cs](#s-tasktimeline) | 工作分配表的計算：每小時的列、色塊的上下位置、重疊的並排與提醒 |
| [Navigation/NavMenu.cs](#n-navmenu) | 上方功能列的項目定義 |
| [wwwroot/css/site.css](#w-css) | 畫面樣式 |
| [wwwroot/js/site.js](#w-js) | 共用 JavaScript：日期欄位改成年/月/日、時間選擇的下拉同步、刪除前的確認視窗、工作分配表的拖曳、月班表格子的說明框 |
| [tests/Schedule.Tests/RotationCalculatorTests.cs](#t-tests) | 排班推算的測試 |
| [tests/Schedule.Tests/SchedulePlannerTests.cs](#t-tests) | 產生班表邏輯的測試 |
| [tests/Schedule.Tests/OvertimeCalculatorTests.cs](#t-tests) | 加班時數與工時計算的測試 |
| [tests/Schedule.Tests/LeaveCalculatorTests.cs](#t-tests) | 請假時數與格子上色的測試 |
| [tests/Schedule.Tests/TaskTimelineTests.cs](#t-tests) | 工作分配時間軸的測試 |
| [tests/Schedule.Tests/TaskLabelTests.cs](#t-tests) | 工作色塊文字（產線・機台・工作項目）的測試 |

### 一個請求怎麼跑

```
瀏覽器 /Schedule?year=2026&month=12
  → Program.cs 的網址規則找到 ScheduleController.Index(2026, 12)
  → Controller 透過 AppDbContext 查 attendances、crews、shift_types
  → 組成 MonthViewModel
  → 交給 Views/Schedule/Index.cshtml 畫成 HTML
  → 套上 Views/Shared/_Layout.cshtml 的外框（功能列）
  → 回傳給瀏覽器
```

---

## 二、啟動與設定

<a id="program"></a>
### [Program.cs](../src/Schedule.Web/Program.cs)

程式啟動時執行一次，依序做這些事：

1. **組資料庫連線**：從 `appsettings.json` 讀 `ConnectionStrings:Default`（不含密碼），再從 `Database:Password` 補上密碼。密碼在開發機來自 User Secrets，正式環境來自環境變數 `Database__Password`。
2. **註冊服務**：
   - `AppDbContext`：用 Npgsql 連 PostgreSQL，並把 C# 的屬性名稱自動轉成 snake_case 欄位名（`EmpNo` → `emp_no`）。
   - `TimeProvider.System`：取得「今天」的來源。測試時可以換成固定日期。
   - `ScheduleGenerator`：產生班表的服務。
3. **登入機制**：Cookie 登入。沒登入就去需要登入的頁面時，自動導到 `/Account/Login`；登入有效 8 小時。
4. **語系**：預設 zh-TW，另支援 en；只看 cookie `.AspNetCore.Culture`（不看瀏覽器語言，沒設定一律中文）。多語言做法見下方「多語言」。
5. **錯誤處理**：正式環境發生錯誤時顯示 `/Home/Error`，開發環境則顯示詳細錯誤。
6. **網址規則**：
   - `{area}/{controller}/{action}/{id}`：Admin 區
   - `{controller=Today}/{action=Index}/{id}`：一般畫面，沒指定時預設是首頁「工作分配」

<a id="appsettings"></a>
### [appsettings.json](../src/Schedule.Web/appsettings.json)、[appsettings.Development.json](../src/Schedule.Web/appsettings.Development.json)

- `ConnectionStrings:Default`：`Host=localhost;Port=5432;Database=schedule;Username=schedule_app`，不含密碼。
- `Database:Password`：留空，實際值放在 User Secrets 或環境變數。
- `Logging`：記錄等級。開發環境會顯示每一句 SQL。
- `Features:LanguageSwitch`：`false` 時右上角不顯示 LANGUAGE 下拉（T6 完成翻譯後改 `true`）。

<a id="i18n"></a>
### 多語言

- **`L` 選 `IStringLocalizer<SharedResource>`，不用 `IViewLocalizer`**。理由：我們用中文原文當 key、全站共用一份 `Resources/SharedResource.en.resx`；`IViewLocalizer` 要每個 View 各一份 resx，同一句話（如「儲存」）會在多處重複翻譯，Controller／DataAnnotations／JS 也用不到它。`IStringLocalizer<SharedResource>` 則 View、Controller、驗證訊息都能用同一份。`_ViewImports`（`Views` 與 `Areas/Admin/Views` 各一份）注入為 `L`。
- **新增畫面文字**：View 寫 `@L["中文原文"]`；有參數寫 `L["{0} 在 {1} 還沒有班表", a, b]`（不用 `$"..."` 當 key）。在 `SharedResource.en.resx` 補一筆 `<data name="中文原文"><value>English</value></data>`。沒補的會直接顯示中文。
- **JS 文字**：`site.js` 用 `t('中文原文', 參數…)`（`{0}` 代入參數，找不到回傳原文）。要用的 key 先登記在 `_Layout` 的 `jsKeys`，由 `window.i18n` 輸出。
- **語言選擇**：`POST /Home/SetLanguage`（culture＝`zh-TW`／`en`，`returnUrl` 只接受站內網址，邏輯在 `Services/LocalUrl.cs`）寫 cookie。只認 cookie，不看 `Accept-Language`。
- **驗證**：開發環境開 `/Home/I18nCheck`，cookie 為 en 顯示 `Language test`，zh-TW 顯示 `多語言測試`。

<a id="launchsettings"></a>
### [Properties/launchSettings.json](../src/Schedule.Web/Properties/launchSettings.json)

只在開發時使用（`dotnet run`、Visual Studio F5）。

| 設定名稱 | 網址 |
|---|---|
| `http` | `http://localhost:5068` |
| `https` | `https://localhost:7297`、`http://localhost:5068` |

兩個都設定 `ASPNETCORE_ENVIRONMENT=Development`。

<a id="csproj"></a>
### [Schedule.Web.csproj](../src/Schedule.Web/Schedule.Web.csproj)

- `TargetFramework net10.0`：使用 .NET 10。
- `UserSecretsId`：User Secrets 存放資料夾的名稱。
- 套件：

| 套件 | 用途 |
|---|---|
| `Npgsql.EntityFrameworkCore.PostgreSQL` | EF Core 連 PostgreSQL |
| `EFCore.NamingConventions` | 欄位名稱自動轉成 snake_case |
| `Microsoft.EntityFrameworkCore.Design` | `dotnet ef` 指令（migration）需要 |
| `ClosedXML` | 讀寫 Excel（統計匯出目前用 CSV，沒用到它） |

---

## 三、Controllers

> 標記說明：`[Authorize]` 表示要登入；`[HttpPost]` 表示表單送出；`[ValidateAntiForgeryToken]` 防止別的網站偽造表單送出。

<a id="c-today"></a>
### [TodayController.cs](../src/Schedule.Web/Controllers/TodayController.cs)

工作分配（首頁）。原本的「今日」和工作分配兩頁已合併成這一頁，功能列叫「工作分配」；程式名稱沿用 Today。不用登入就看得到，登入才能安排工作。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(DateOnly? date)` | `/`、`/Today?date=2026-12-04` | 查這一天每個人的出勤，分成「上班」和「沒上班」兩群。上班的人依「班組＋班別時段」分組（A 班 日班），照上班時間排序；沒上班的依出勤狀態分組（輪休、國定假日、請假）。另外用 `TasksController.BuildBoard` 組出這天的工作分配表（和沒顯示在表上的工作），並讀每日備註、第一次使用的進度。這頁就是工作分配：沒登入只能看，登入才能安排（新增、修改的動作在 [TasksController](#c-tasks)）。沒給日期就用今天。 | [Views/Today/Index.cshtml](#v-today) |

同一個檔案裡的資料類別：`TodayGroup`、`TodayViewModel`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-schedule"></a>
### [ScheduleController.cs](../src/Schedule.Web/Controllers/ScheduleController.cs)

月班表。不用登入。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(int? year, int? month)` | `/Schedule?year=2026&month=12` | 1. 查這個月所有人的出勤，以及每人每天登記的加班時數合計。<br>2. 每個人依「目前」的「班組＋班別」分組（A 班 日班、A 班 夜班…），組內照工號排序。本月看今天所屬的班組，其他月份看當月最後一天的班組，所以月中調班組的人會排在新班組。<br>3. 用 `RotationCalculator` 算出每天輪休的是哪個班組，對應紙本班表的「班別」那一列。<br>4. 讀取出勤狀態的顏色、班別時段、第一次使用的進度。<br>5. 查這個月的工作分配，整理成每人每天一串「時間 產線・機台・工作項目（說明）」（整個班的排最前面），格子的說明框用。<br>沒給年月就用這個月。 | [Views/Schedule/Index.cshtml](#v-schedule) |

同一個檔案裡的資料類別：`MonthRow`、`MonthGroup`、`MonthViewModel`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-overtime"></a>
### [OvertimeController.cs](../src/Schedule.Web/Controllers/OvertimeController.cs)

加班請假 › 加班。清單（`Index`，`[AllowAnonymous]`）不用登入，沒登入時不顯示新增、編輯、刪除按鈕；其他都要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(int? year, int? month, string? emp)` | `/Overtime?year=2026&month=12&emp=E001` | 這個月的加班清單（可篩選人員）和每人本月累計；上方「＋ 新增加班」 | [Overtime/Index.cshtml](#v-overtime-index) |
| `Create(DateOnly? date)` GET | `/Overtime/Create?date=2026-12-05` | 新增加班的表單頁，日期預設帶過來的 date（列表頁看本月時是今天，看其他月份是那個月 1 號） | [Overtime/Create.cshtml](#v-overtime-create) |
| `DayInfo(DateOnly date)` | `/Overtime/DayInfo?date=2026-12-05` | 回傳 JSON：所有在職人員，以及每人在這天的狀態（班別名稱、顏色、是否上班；沒有班表時 `hasSchedule` 為 false）、當天下班時間、當天已有工時與每日上限、本月加班累計與每月上限。沒給日期就用今天。表單用來列出人員、帶入開始時間、即時提醒 | JSON |
| `Create(OvertimeInput)` POST | `/Overtime/Create` | 一次登記多人。檢查：至少一人、時間是 15 分鐘的倍數、開始≠結束、這天要有班表、不能和同一天已有的加班重疊。休息日（輪休、國定假日）來加班時，那天改成「休息日加班」並標成手動。存檔後檢查上限並提醒 | 回清單；有錯就重新顯示新增頁 |
| `Edit(int id)` GET／POST | `/Overtime/Edit/{id}` | 改時間和備註（日期、人員不能改，要改就刪掉重登）。同樣檢查 15 分鐘、重疊與上限 | [Overtime/Edit.cshtml](#v-overtime-edit) |
| `Delete(int id)` POST | `/Overtime/Delete/{id}` | 刪除一筆。如果是休息日加班的最後一筆，那天還原成輪休、取消手動標記，再用 `ScheduleGenerator` 重算這一天 | 回清單 |

- **上限提醒只提醒不擋**：`WarnOverCap` 在存檔後檢查「當天工時 > 每日工時上限」和「本月加班 > 每月加班上限」，有的話放進 `TempData["Warning"]`（黃色訊息）。上限都在[班別時段](#c-shifts)設定，計算方式見 [OvertimeCalculator](#s-overtime)。
- `CheckQuarter`：開始、結束的分鐘只能是 00、15、30、45。
- 當天工時會扣掉當天的請假時數（見 [OvertimeCalculator.DayHours](#s-overtime)）。

同一個檔案裡的資料類別：`OvertimeInput`、`OvertimeRow`、`OvertimeTotalRow`、`OvertimePageModel`、`QuarterTimeModel`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-leave"></a>
### [LeaveController.cs](../src/Schedule.Web/Controllers/LeaveController.cs)

加班請假 › 請假。清單（`Index`，`[AllowAnonymous]`）不用登入，沒登入時不顯示新增、編輯、刪除按鈕；其他都要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(int? year, int? month, string? emp)` | `/Leave?year=2026&month=12&emp=E001` | 這個月的請假清單（可篩選人員）和每人每種假別的時數；上方「＋ 新增請假」 | [Leave/Index.cshtml](#v-leave-index) |
| `Create(DateOnly? date)` GET | `/Leave/Create?date=2026-12-05` | 新增請假的表單頁，開始和結束日期預設帶過來的 date | [Leave/Create.cshtml](#v-leave-create) |
| `DayInfo(DateOnly date)` | `/Leave/DayInfo?date=2026-12-05` | 回傳 JSON：所有在職人員在這天的班別（名稱、顏色）、能不能請假（上班日才能）、到班與離班時間、休息時間、這天已請的假。表單用來列人員、算時數、給「上半天／下半天／整個班」按鈕 | JSON |
| `Create(LeaveInput)` POST | `/Leave/Create` | 一次登記多人。輸入是一段連續的時間「開始日期＋時間 ～ 結束日期＋時間」（15 分鐘為單位，最多 62 天）。每個人用 [LeaveCalculator.Split](#s-leave) 和他每個上班日的班取交集，切成每天一筆；休息日、整天已請假的日子、班以外的時間不算。從開始日期的前一天找起，因為前一天的夜班可能跨進來。檢查：要選假別、結束晚於開始、這段時間要碰到至少一個班、不能和同一天已有的請假重疊 | 回清單；有錯就重新顯示新增頁 |
| `Edit(int id)` GET／POST | `/Leave/Edit/{id}` | 改假別、時間、備註（日期、人員不能改）。同樣檢查範圍和重疊 | [Leave/Edit.cshtml](#v-leave-edit) |
| `Delete(int id)` POST | `/Leave/Delete/{id}` | 刪除一筆 | 回清單 |

- **整天請假的出勤狀態**：`SyncFullDay` 在新增、修改、刪除後檢查，當天請假時數 ≥ 班別上班時數（扣休息）時，出勤狀態改成「請假」並標成手動（重新產生班表不會蓋掉）；不再請滿時改回「上班」、取消手動。班別時段一直保留，月班表才知道要畫哪個班。整天請假的日子不算班別固定加班。
- `Overlaps`：在班別的時間軸上比較兩段請假是否重疊，跨夜班也正確。

同一個檔案裡的資料類別：`LeaveInput`、`LeaveRow`、`LeaveTotalRow`、`LeavePageModel`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-tasks"></a>
### [TasksController.cs](../src/Schedule.Web/Controllers/TasksController.cs)

工作分配的新增、修改、拖曳、複製、刪除和每日備註。要登入。分配表本身顯示在[工作分配](#c-today)首頁（不用登入就看得到，登入才能操作）：當天上班的人每人一直行、每小時一橫列，工作畫成色塊。存檔後都回到工作分配首頁那一天（`BackToDay`）。一筆工作可以派給好幾個人，資料在 `tasks` 和 `task_assignees`。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(DateOnly? date)` | `/Tasks?date=2026-12-05` | 舊網址：工作分配已合併到首頁，轉到 `/?date=2026-12-05`。`[AllowAnonymous]`（沒登入也直接轉）。 | 轉到[工作分配首頁](#c-today) |
| `Create(DateOnly? date, string? emp, TimeOnly? start, TimeOnly? end, int? copy)` GET | `/Tasks/Create?date=2026-12-05&emp=E001&start=08:30&end=10:15` | 新增表單。在分配表上拖一段會帶那個人和拖過的格子（整格，一格一小時）；點兩下空白格子帶那一列的開始時間（預設一小時）；沒帶 start 時預設「整個班」。帶 `copy={id}`（修改頁的「複製成新工作」）時帶入那筆的時間、產線、機台、工作項目、說明，人要重新選，日期可以換 | [Tasks/Form.cshtml](#v-worktasks-form) |
| `Create(TaskInput)` POST | `/Tasks/Create` | 檢查後新增，存檔後提醒重疊和超出班的時間（加班時間算在班內） | 回時間軸；有錯就重新顯示表單 |
| `Edit(int id)` GET／POST | `/Tasks/Edit/{id}` | 修改時間、產線、機台、工作項目、說明、人員。日期不能改（要換天請刪掉重排）。原本派的人就算這天後來沒上班，也可以留著 | [Tasks/Form.cshtml](#v-worktasks-form) |
| `Resize(int id, TimeOnly start, TimeOnly end, string? emp, bool overtime)` POST | `/Tasks/Resize` | 在分配表上拖色塊右上角、右下角時由 JavaScript 呼叫：直接改開始、結束時間（5 分鐘為單位、開始≠結束，不對回 400）。派給好幾個人的工作所有人一起改。`overtime` 時超出 `emp`（拖的那一直行）的班的部分幫他報加班（見下方「拖到班外報加班」）。存檔後一樣用 `Report` 放提醒 | 200（畫面自己重新載入） |
| `Move(int id, string from, string to, TimeOnly? start, bool overtime)` POST | `/Tasks/Move` | 在分配表上按住色塊拖到任意一格時由 JavaScript 呼叫：有 `start` 時開始時間改成 start、長度不變（派給好幾個人時所有人一起改）；`to` 和 `from` 不同時把這筆從 from 轉給 to（其他一起做的人不變）。整個班的工作只能換人。to 這天沒上班、from 原本沒派、時間不是 5 分鐘為單位回 400。`overtime` 時超出 to 的班的部分幫他報加班。存檔後用 `Report` 放提醒（「已移動」或「已轉派」） | 200（畫面自己重新載入） |
| `Copy(int id, string emp, TimeOnly? start, bool overtime)` POST | `/Tasks/Copy` | 在分配表上從色塊「⋯ → 複製」再點一格時由 JavaScript 呼叫：複製一筆新的工作（同一天、同樣的內容），只派給 `emp`；有 `start` 時從那裡開始、長度不變，整個班的照樣整個班。這人這天沒上班或時間不是 5 分鐘為單位回 400。`overtime` 時超出 emp 的班的部分幫他報加班。存檔後用 `Report` 放提醒 | 200（畫面自己重新載入） |
| `Delete(int id)` POST | `/Tasks/Delete/{id}` | 刪除一筆，指派的人一起刪（cascade） | 回時間軸 |
| `SaveNote(DateOnly date, string? content)` POST | `/Tasks/SaveNote` | 每日備註：一天一段文字（最多 2000 字），清空就刪掉。存在 `daily_notes` | 回時間軸 |

- **檢查（擋下）**：要選工作項目（停用的不行，除非是這筆原本的）；機台要屬於所選的產線；選了機台時，工作項目要能用在這台的機台類型（[TaskTimeline.Fits](#s-tasktimeline)）；至少一個人，而且這天要有上班；不是整個班時要填開始、結束，5 分鐘為單位，開始≠結束。
- **提醒（照樣存）**：`Report` 存檔後檢查每個被派的人：時間超出他的班、和他同時段的其他工作重疊，放進 `TempData["Warning"]`（黃色訊息）。
- `BuildBoard(db, day)`（static，工作分配首頁也用）：1. 找這天上班的人（有班別、出勤狀態算上班；整天請假、休息的不列）。2. 依班別時段分組（不分班組，同一張表裡並排，照班組、工號排），照到班時間排序；每組從到班時間開始每小時一列（[TaskTimeline.Hours](#s-tasktimeline)）；組裡有人這天登記了加班（`Attendance.Overtimes`），時間範圍用 [TaskTimeline.Window](#s-tasktimeline) 往前、往後延長，延長出來的部分是 `Off`（灰底），加班的人那段是 `Overtimes`（半透明綠色斜紋，蓋在工作色塊上），標題加註「加班從／到 HH:mm」。3. 每個人的工作用 [TaskTimeline](#s-tasktimeline) 算出上下位置、車道（重疊的左右並排）、是否重疊、是否超出班（[Covered](#s-tasktimeline)：班加上這個人的加班時段都算在內）；也標出休息時間和請假的時段。4. 另外回傳派的人這天已經沒上班的工作（例如後來改成請假）。
- `Label(task)`：色塊上的字「產線・機台・工作項目」，有填的才寫（只選產線就是「產線・工作項目」，都沒選就只有工作項目）。
- `WorkingAttendances(day)`：這天上班的人；時間軸、人員勾選、檢查共用。

**拖到班外報加班**：`PlanOvertime(day, start, end, emp)` 算出工作超出這個人的班和既有加班的時段（[TaskTimeline.Uncovered](#s-tasktimeline)，15 分鐘為單位往外取整），並用 `OvertimeRooms` 檢查報了之後會不會超過每日工時上限（[OvertimeCalculator.DayHours](#s-overtime)）或每月加班上限（[OvertimeCalculator.MonthTotals](#s-overtime)）；**超過只提醒、照樣存**（和[登記加班](#c-overtime)同一套規則）：提醒文字放在 `OvertimePlan.Warning`，Resize／Move／Copy 傳給 `Report(…, capWarning)`，新增、修改表單（勾了 `TaskInput.Overtime`）用 `CapWarnings(plans)` 把每個人的提醒接起來，都出現在黃色訊息裡。存檔時開一個交易（`BeginTransactionAsync`），先存工作，再 `ApplyOvertime`，最後 `CommitAsync`，加班存失敗時工作也不會存進去。`ApplyOvertime`：和既有加班相接（前一筆的結束＝這段的開始，或反過來）就延長那一筆，不然新增一筆（備註「工作分配時登記」）；`Report` 的訊息後面加「已登記 小明 加班 19:30–20:30」。`OvertimeRooms(db, day, attendances, shifts)`（static，`BuildBoard` 也用）回傳每個人還能加班幾分鐘（`OvertimeRoom` 的 Day、Month，可能是負的）。新增頁 GET 帶 `overtime=true` 時「超出班的部分幫他報加班」預設勾起來。

同一個檔案裡的資料類別：`OvertimeRoom`、`TaskInput`、`TaskBar`、`TimeMark`、`TaskPersonColumn`、`TaskShiftGroup`、`TaskBoardModel`、`TaskPerson`、`TaskPeopleGroup`、`TaskFormModel`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-account"></a>
### [AccountController.cs](../src/Schedule.Web/Controllers/AccountController.cs)

登入相關。密碼用 ASP.NET Core 的 `PasswordHasher` 雜湊後存進資料庫，不存明碼。

| 方法 | 網址 | 做什麼 | 顯示的 View／去向 |
|---|---|---|---|
| `Login(string? returnUrl)` GET | `/Account/Login` | 還沒有任何帳號 → 轉到 `Setup`；否則顯示登入表單，並記住登入後要回哪一頁 | [Login.cshtml](#v-login) |
| `Login(LoginInput)` POST | `/Account/Login` | 檢查帳號是否存在、啟用、密碼正確。成功：記錄最後登入時間、發登入 Cookie，回到 `returnUrl`（沒有就回工作分配首頁）。失敗：表單顯示「帳號或密碼錯誤」。 | 成功轉址／失敗回 [Login.cshtml](#v-login) |
| `Logout()` POST | `/Account/Logout` | 清除登入 Cookie | 轉到首頁（工作分配） |
| `Setup()` GET | `/Account/Setup` | 已經有帳號 → 轉到 `Login`；否則顯示建立管理員表單 | [Setup.cshtml](#v-setup) |
| `Setup(SetupInput)` POST | `/Account/Setup` | 再確認一次沒有帳號，檢查欄位（密碼至少 8 字、兩次相同），建立帳號（**超級管理者**）並直接登入 | 轉到人員清單 |
| `SignInAsync(User)` | （內部用） | 發登入 Cookie，裡面存帳號和顯示名稱 | — |
| `ChangePassword()` GET | `/Account/ChangePassword` | 要登入。改自己的密碼的表單 | [ChangePassword.cshtml](#v-changepw) |
| `ChangePassword(ChangePasswordInput)` POST | 同上 | 要登入。檢查目前的密碼對、新密碼至少 8 字、兩次相同、不能和目前的一樣，通過就換成新的雜湊（`PasswordHasher`）。已登入的其他瀏覽器不會被登出 | 成功轉回同一頁並顯示「密碼已更新」；失敗回表單（密碼欄清空） |

同一個檔案裡的資料類別：`LoginInput`、`SetupInput`、`ChangePasswordInput`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-home"></a>
### [HomeController.cs](../src/Schedule.Web/Controllers/HomeController.cs)

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index()` | `/Home` | 轉到首頁（工作分配）（相容舊網址） | — |
| `Error()` | `/Home/Error` | 正式環境發生錯誤時顯示，帶上請求編號方便查記錄 | [Error.cshtml](#v-error) |

<a id="c-stats"></a>
### [StatsController.cs](../src/Schedule.Web/Controllers/StatsController.cs)

統計。只看不改，**不用登入**。數字用 [OvertimeCalculator.MonthTotals](#s-overtime) 算，和加班頁的「本月累計」一樣。

| 方法 | 網址 | 做什麼 | 回傳 |
|---|---|---|---|
| `Index(int? year, int? month)` | `/Stats?year=2026&month=12` | 這個月有班表的每個人一列（含 0 小時），照工號排。沒給年月用這個月 | [Stats/Index.cshtml](#v-stats-index) |
| `Csv(int? year, int? month)` | `/Stats/Csv?year=2026&month=12` | 同樣的資料匯出成 CSV，UTF-8 加 BOM（Excel 直接開不會亂碼），檔名 `加班統計_2026-12.csv` | 檔案 |
| `ToCsv(rows)`（static） | — | CSV 內容：表頭「工號,姓名,固定加班,登記加班,國定假日,合計,上限,超過上限」，時數最多兩位小數（不受語系影響），有逗號、引號的欄位加引號，換行用 CRLF | 字串 |

資料類別：`StatsRow`（工號、姓名、`MonthOvertime`）、`StatsPageModel`（月份第一天、各列）。

<a id="c-employees"></a>
### [Areas/Admin/Controllers/EmployeesController.cs](../src/Schedule.Web/Areas/Admin/Controllers/EmployeesController.cs)

人員管理。要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View／去向 |
|---|---|---|---|
| `Index(bool showInactive)` | `/Admin/Employees` | 列出人員和他們的班組期間。預設只列在職，`showInactive=true` 連離職的也列 | [Employees/Index.cshtml](#v-emp-index) |
| `Create()` GET | `/Admin/Employees/Create` | 顯示新增表單，開始日預設今天 | [Employees/Create.cshtml](#v-emp-create) |
| `Create(EmployeeInput)` POST | 同上 | 檢查工號沒重複、班組、班別、開始日都有填。建立人員＋第一段班組期間；如果這段期間已經產生過班表，就替他補上 | 成功轉到人員清單／失敗回表單 |
| `Edit(string id)` GET | `/Admin/Employees/Edit/{工號}` | 顯示基本資料、調班組表單、班組期間歷史 | [Employees/Edit.cshtml](#v-emp-edit) |
| `Edit(string id, EmployeeInput)` POST | 同上 | 儲存姓名、人員類別、在職、備註。工號不能改 | 轉回編輯頁 |
| `ChangeCrew(CrewChangeInput)` POST | `/Admin/Employees/ChangeCrew` | 調班組／換班別：<br>• 生效日之後已有其他期間 → 拒絕<br>• 生效日剛好是目前期間的開始日 → 直接改這一段<br>• 否則目前期間結束在生效日前一天，從生效日起新增一段<br>之後從生效日起重算這個人的班表 | 轉回編輯頁 |
| `UpdatePeriod(id, start, newStart, crewCode, shiftCode, note)` POST | `/Admin/Employees/UpdatePeriod/{工號}` | 修改一段歷史期間（改錯時用），`start` 是原本的開始日。檢查班組、班別存在、備註 200 字內、新開始日在上一段和下一段的開始日之間（[CrewPeriodChain.CheckNewStart](#s-crewperiodchain)）。開始日沒變就直接改；有變時上一段的結束日跟著移（`MoveStart`），開始日是主鍵所以刪掉再新增（同一個交易）。之後從新舊開始日較早的那天起重算這個人的班表，**今天以前也算** | 轉回編輯頁，錯誤放 `TempData["Error"]` |
| `DeletePeriod(id, start)` POST | `/Admin/Employees/DeletePeriod/{工號}` | 刪除一段歷史期間（調班調錯時用）。只剩一段時拒絕。上一段原本接在它前面的話延長到它的結束日（`ExtendPreviousOver`，等於復原那次調班）。之後從這段的開始日起重算這個人的班表，今天以前也算 | 轉回編輯頁 |
| `RegenerateIfScheduled(empNo, from, includePast)` | （內部用） | 如果班表已經產生到 `from` 之後，就呼叫 `ScheduleGenerator` 替這個人從 `from`（早於第一天已產生的班表時從那天開始，不補很久以前的日子）重算到最後一天；手動改過的日子不動。`includePast` 為 true 時今天以前也重算（修改、刪除歷史期間時） | — |
| `CurrentPeriod(Employee)` | （內部用） | 找出今天有效的班組期間；沒有就取最新的一段 | — |
| `FillOptions()` | （內部用） | 準備下拉選單：班組、班別時段、人員類別 | — |

同一個檔案裡的資料類別：`EmployeeInput`、`CrewChangeInput`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-generate"></a>
### [Areas/Admin/Controllers/GenerateController.cs](../src/Schedule.Web/Areas/Admin/Controllers/GenerateController.cs)

產生班表。要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View／去向 |
|---|---|---|---|
| `Index()` | `/Admin/Generate` | 顯示月份選擇，以及目前狀態：在職人數、班表已產生到哪一天、有幾位人員沒有班組期間 | [Generate/Index.cshtml](#v-generate) |
| `Run(string month)` POST | `/Admin/Generate/Run` | 從選的月份 1 號起產生兩個月（呼叫 `ScheduleGenerator.GenerateMonthsAsync`），顯示新增、更新、刪除幾天 | 轉到該月的月班表 |

<a id="c-users"></a>
### [Areas/Admin/Controllers/UsersController.cs](../src/Schedule.Web/Areas/Admin/Controllers/UsersController.cs)

帳號管理。要登入；新增、重設密碼只有**超級管理者**（`User.Role == Roles.Super`）能做，每次從資料庫查（`IsSuperAsync`），不靠登入 Cookie，所以權限改了馬上生效。次級管理者除了這裡以外什麼都能做。

| 方法 | 網址 | 做什麼 | 回傳 |
|---|---|---|---|
| `Index()` | `/Admin/Users` | 超級管理者：所有帳號（超級管理者排最前）＋新增表單；次級管理者：只顯示「只有超級管理者能管理帳號」 | [Users/Index.cshtml](#v-users) |
| `Create(NewUserInput)` POST | `/Admin/Users/Create` | 新增次級管理者：帳號不能重複（不分大小寫）、密碼至少 8 字、兩次相同 | 回帳號管理並提醒把初始密碼告訴對方；失敗回表單 |
| `ResetPassword(id, newPassword)` POST | `/Admin/Users/ResetPassword/{帳號}` | 幫次級管理者設新密碼（至少 8 字）。不能重設超級管理者的（自己的用改密碼） | 回帳號管理 |

非超級管理者送 POST 回 403。密碼雜湊共用 `AccountController.Hasher`。資料類別：`NewUserInput`（帳號、顯示名稱、初始密碼、再輸入一次）、`UsersPageModel`（是否超級管理者、帳號清單、表單）。

<a id="c-settings"></a>
### [Areas/Admin/Controllers/SettingsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/SettingsController.cs)

舊網址轉址。要登入。設定的各項目各有自己的 Controller（人員、班組、班別、假別、國定假日、工作項目、產線與機台；改密碼在 [AccountController](#c-account)、帳號管理在 [UsersController](#c-users)）。

| 方法 | 網址 | 顯示的 View |
|---|---|---|
| `Index()` | `/Admin/Settings` | 轉到人員（設定的第一項） |
| `Holidays()` | `/Admin/Settings/Holidays` | 舊網址，轉到 [國定假日](#c-holidays) |
| `Users()` | `/Admin/Settings/Users` | 舊網址（原本的「管理員帳號」開發中頁面），轉到[帳號管理](#c-users) |

### 設定頁的共同規則

班組、班別、工作類別、工作項目、產線、機台都照同一套做法：

- **代碼**由使用者自己取，只能用英文字母、數字、`-`、`_`（`SettingsRules.CodePattern`，寫在 CrewsController.cs）。代碼是主鍵，其他資料表用它來關聯，所以**建立後不能改**，名稱可以改。
- **新增和編輯共用同一個 View**，Model 的 `IsNew` 決定是新增還是編輯：新增時代碼可以輸入，編輯時代碼反灰。
- **刪除**：只有還沒被用過的才能刪；被用過的會顯示錯誤，請使用者改成「停用」，舊班表和舊紀錄才查得到。
- 驗證不過時回到同一頁，上方列出所有錯誤（`asp-validation-summary="All"`）。

<a id="c-crews"></a>
### [Areas/Admin/Controllers/CrewsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/CrewsController.cs)

設定 › 班組與輪班。要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index()` | `/Admin/Crews` | 列出所有班組，並算出每個班組今天有幾位在職人員 | [Crews/Index.cshtml](#v-crews-index) |
| `Create()` GET | `/Admin/Crews/Create` | 空白表單，預設週期輪班、上 4 休 2、起算日今天 | [Crews/Edit.cshtml](#v-crews-edit) |
| `Create(CrewInput)` POST | 同上 | 檢查代碼沒重複、規則正確，新增班組和各段 | 成功回清單／失敗回表單 |
| `Edit(string id)` GET | `/Admin/Crews/Edit/{代碼}` | 讀出班組和各段 | [Crews/Edit.cshtml](#v-crews-edit) |
| `Edit(string id, CrewInput)` POST | 同上 | 更新班組，各段整批換掉（同一個交易裡先刪再加）。**規則有變**（週期、起算日）時，已產生的班表從今天起自動重算，過去和手動改過的不動 | 成功回清單／失敗回表單 |
| `Delete(string id)` POST | `/Admin/Crews/Delete/{代碼}` | 沒有人員期間、也沒有班表用過才刪除 | 回清單／回編輯頁顯示錯誤 |

規則檢查（`Validate`）：

- 至少一段，而且至少一段是上班；每段 1～60 天。
- 週期輪班一定要有起算日。
- 照星期排：從星期一算起，各段加起來剛好 7 天。

同一個檔案裡的資料類別：`CrewInput`、`SegmentInput`、`SettingsRules`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-shifts"></a>
### [Areas/Admin/Controllers/ShiftsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/ShiftsController.cs)

設定 › 班別時段。要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index()` | `/Admin/Shifts` | 列出所有班別，依到班時間排序 | [Shifts/Index.cshtml](#v-shifts-index) |
| `Create()` GET／POST | `/Admin/Shifts/Create` | 新增班別 | [Shifts/Edit.cshtml](#v-shifts-edit) |
| `Edit(string id)` GET／POST | `/Admin/Shifts/Edit/{代碼}` | 編輯班別 | [Shifts/Edit.cshtml](#v-shifts-edit) |
| `Delete(string id)` POST | `/Admin/Shifts/Delete/{代碼}` | 沒有人員期間、也沒有班表用過才刪除 | 回清單／回編輯頁顯示錯誤 |

時間檢查：到班～離班、正常工時必填；固定加班、休息 1、休息 2 選填，但開始和結束要一起填；開始不能等於結束。結束比開始早表示跨午夜。要填休息 2 必須先有休息 1。

其他欄位：「格子顯示字」最多 2 個字，空白時月班表用名稱第一個字；「每月加班上限」0～999 小時；「每日工時上限」1～24 小時，用在[登記加班](#c-overtime)的提醒；「國定假日要出勤」不勾＝國定假日那天放假（例如常日班），勾＝照常上班、整班算加班。**改了「國定假日要出勤」時**，用 [ScheduleGenerator.RegenerateDaysAsync](#s-generator) 重算所有國定假日已產生的班表（今天以前也算，手動改過的不動）。

同一個檔案裡的資料類別：`ShiftInput`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-leavetypes"></a>
### [Areas/Admin/Controllers/LeaveTypesController.cs](../src/Schedule.Web/Areas/Admin/Controllers/LeaveTypesController.cs)

設定 › 假別。要登入。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index()` | `/Admin/LeaveTypes` | 列出所有假別和各有幾筆請假紀錄（「其他假」排最後） | [LeaveTypes/Index.cshtml](#v-leavetypes) |
| `Create()` GET／POST | `/Admin/LeaveTypes/Create` | 新增假別，代碼轉大寫 | [LeaveTypes/Edit.cshtml](#v-leavetypes) |
| `Edit(string id)` GET／POST | `/Admin/LeaveTypes/Edit/{代碼}` | 改名稱、格子顯示字、顏色、使用中 | [LeaveTypes/Edit.cshtml](#v-leavetypes) |
| `Delete(string id)` POST | `/Admin/LeaveTypes/Delete/{代碼}` | 沒有請假紀錄才刪除；有的話請改成停用 | 回清單／回編輯頁顯示錯誤 |

同一個檔案裡的資料類別：`LeaveTypeInput`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-holidays"></a>
### [Areas/Admin/Controllers/HolidaysController.cs](../src/Schedule.Web/Areas/Admin/Controllers/HolidaysController.cs)

設定 › 國定假日。要登入。資料在 `holidays`（日期是主鍵、名稱）。**國定假日是絕對的**：那天上不上班由班別的「國定假日要出勤」決定（[SchedulePlanner.Plan](#s-planner)），新增、刪除後那天已產生的班表馬上重算，今天以前也算（手動改過的不動、工作分配不動）。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(int? year)` | `/Admin/Holidays?year=2027` | 這一年的國定假日（照日期排）、新增表單、國定假日放假的班別名稱（`OffShifts`）。沒給年份用今年 | [Holidays/Index.cshtml](#v-holidays) |
| `Create(HolidayInput)` POST | `/Admin/Holidays/Create` | 檢查：要有日期和名稱、這天還沒設定過。新增後呼叫 `Regenerate` | 回那一年的清單；有錯就重新顯示清單頁 |
| `Delete(DateOnly id)` POST | `/Admin/Holidays/Delete/2027-01-01` | 刪除一天，再呼叫 `Regenerate` | 回那一年的清單 |
| `Regenerate(date)` | （內部用） | 用 [ScheduleGenerator.RegenerateDaysAsync](#s-generator) 重算那一天（今天以前也算，手動改過的不動），訊息寫出幾人有變動 | — |

沒有修改功能：名稱打錯時刪掉再新增。

同一個檔案裡的資料類別：`HolidayInput`、`HolidayPageModel`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-taskitems"></a>
### [Areas/Admin/Controllers/TaskItemsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/TaskItemsController.cs)

設定 › 工作項目。要登入。類別和項目在同一個 Controller。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(string? cat)` | `/Admin/TaskItems?cat={類別代碼}` | 左邊列出所有類別，右邊列出選到的類別底下的項目；沒選就選第一個 | [TaskItems/Index.cshtml](#v-tasks-index) |
| `CreateCategory()` GET／POST | `/Admin/TaskItems/CreateCategory` | 新增類別 | [TaskItems/Category.cshtml](#v-tasks-category) |
| `EditCategory(string id)` GET／POST | `/Admin/TaskItems/EditCategory/{代碼}` | 編輯類別 | [TaskItems/Category.cshtml](#v-tasks-category) |
| `DeleteCategory(string id)` POST | `/Admin/TaskItems/DeleteCategory/{代碼}` | 類別底下沒有項目才刪除 | 回清單／回編輯頁顯示錯誤 |
| `CreateItem(string? cat)` GET／POST | `/Admin/TaskItems/CreateItem?cat=...` | 新增項目，類別預設為目前選的類別 | [TaskItems/Item.cshtml](#v-tasks-item) |
| `EditItem(string id)` GET／POST | `/Admin/TaskItems/EditItem/{代碼}` | 編輯項目，可以換類別 | [TaskItems/Item.cshtml](#v-tasks-item) |
| `DeleteItem(string id)` POST | `/Admin/TaskItems/DeleteItem/{代碼}` | 還沒排過工作的項目才刪除 | 回清單／回編輯頁顯示錯誤 |
| `ParseEquipTypes(string?)` | （內部用） | 把「適用機台類型」的文字用逗號（`,`、`，`、`、`）拆開，去空白、去重複 | — |

適用機台類型存在 `task_item_equip_types`，一個項目可以有多筆；一筆都沒有表示不限。

同一個檔案裡的資料類別：`TaskCategoryInput`、`TaskItemInput`，見[畫面用的 Model](#m-viewmodels)。

<a id="c-lines"></a>
### [Areas/Admin/Controllers/LinesController.cs](../src/Schedule.Web/Areas/Admin/Controllers/LinesController.cs)

設定 › 產線與機台。要登入。產線和機台在同一個 Controller，做法和工作項目一樣。

| 方法 | 網址 | 做什麼 | 顯示的 View |
|---|---|---|---|
| `Index(string? line)` | `/Admin/Lines?line={產線代碼}` | 左邊列出所有產線，右邊列出選到的產線底下的機台；沒選就選第一條 | [Lines/Index.cshtml](#v-lines-index) |
| `CreateLine()` GET／POST | `/Admin/Lines/CreateLine` | 新增產線 | [Lines/Line.cshtml](#v-lines-line) |
| `EditLine(string id)` GET／POST | `/Admin/Lines/EditLine/{代碼}` | 編輯產線（名稱、區域、使用中） | [Lines/Line.cshtml](#v-lines-line) |
| `DeleteLine(string id)` POST | `/Admin/Lines/DeleteLine/{代碼}` | 底下沒有機台、也沒排過工作才刪除 | 回清單／回編輯頁顯示錯誤 |
| `CreateEquipment(string? line)` GET／POST | `/Admin/Lines/CreateEquipment?line=...` | 新增機台，產線預設為目前選的產線。機台代碼在所有產線之間不能重複 | [Lines/Equipment.cshtml](#v-lines-equipment) |
| `EditEquipment(string id)` GET／POST | `/Admin/Lines/EditEquipment/{代碼}` | 編輯機台（名稱、機台類型、使用中）。**產線建立後不能改**：`equipments` 的 (line_code, code) 是 `tasks` 複合外鍵參照的鍵 | [Lines/Equipment.cshtml](#v-lines-equipment) |
| `DeleteEquipment(string id)` POST | `/Admin/Lines/DeleteEquipment/{代碼}` | 還沒排過工作的機台才刪除 | 回清單／回編輯頁顯示錯誤 |
| `FillChoices()` | （內部用） | 產線下拉，以及機台類型的建議清單（機台上已用過的＋工作項目設定的適用機台類型） | — |

機台類型是文字，要和工作項目的「適用機台類型」寫法一樣（不分大小寫），工作分配時才篩得出能做的項目。

同一個檔案裡的資料類別：`LineInput`、`EquipmentInput`，見[畫面用的 Model](#m-viewmodels)。

---

## 四、Views

<a id="v-layout"></a>
### [Views/Shared/_Layout.cshtml](../src/Schedule.Web/Views/Shared/_Layout.cshtml)

每一頁的共用外框，各頁的內容放在中間 `@RenderBody()` 的位置。

- **上方功能列**：依 [NavMenu](#n-navmenu) 畫出 班表、工作分配、加班請假、統計、設定（原本的「今日」已併進工作分配）。
  - 目前所在的功能反白。
  - 沒登入時，需要登入的功能旁邊會顯示 🔒。
  - 畫面窄（手機）時收成漢堡選單。
- **子選單**：主功能底下有兩個以上項目時（班表、加班請假、設定），功能列下方多一排子選單。
- **右上角**：沒登入顯示「管理登入」，並記住目前頁面，登入後回來；已登入顯示「登出（帳號）」。
- **訊息列**：Controller 放在 `TempData["Message"]`（綠色）、`TempData["Warning"]`（黃色，例如超過加班上限）或 `TempData["Error"]`（紅色）的訊息，會顯示在內容上方，可以關閉。
- 載入 Bootstrap（版面樣式）、jQuery、site.css、site.js。

<a id="v-gettingstarted"></a>
### [Views/Shared/_GettingStarted.cshtml](../src/Schedule.Web/Views/Shared/_GettingStarted.cshtml)

第一次使用的步驟引導，放在工作分配首頁和月班表頁裡（partial view）。Model 是 [SetupStatus](#s-setupstatus)。

- 五個步驟：① 建立管理員帳號 ② 設定班別時段 ③ 設定班組與輪班 ④ 新增人員 ⑤ 產生班表
- 已完成的打勾並標示「已完成」；下一步反藍，並有按鈕直接前往該功能
- 全部完成後就不再顯示

<a id="v-error"></a>
### [Views/Shared/Error.cshtml](../src/Schedule.Web/Views/Shared/Error.cshtml)

範本內建的錯誤頁，顯示請求編號（Request ID）。目前是英文。

<a id="v-validation"></a>
### [Views/Shared/_ValidationScriptsPartial.cshtml](../src/Schedule.Web/Views/Shared/_ValidationScriptsPartial.cshtml)

載入 jQuery Validation。表單在送出前就能先在瀏覽器檢查必填欄位等錯誤。

<a id="v-today"></a>
### [Views/Today/Index.cshtml](../src/Schedule.Web/Views/Today/Index.cshtml)

工作分配首頁。Model 是 `TodayViewModel`。

- **日期切換**：‹ 前一天、› 後一天、「回到今天」，右側可以直接選日期。
- **步驟引導**：還沒完成第一次設定時顯示 [_GettingStarted](#v-gettingstarted)。
- **這天沒有班表**：顯示提示和「產生班表」按鈕。
- **右上「＋ 新增工作」**：登入才有，預設整個班。
- **每日備註**：登入時是文字框＋「儲存備註」（顯示最後修改時間，送到 `Tasks/SaveNote`）；沒登入時有寫才顯示（保留換行）。
- **上班的人**：當天的工作分配表（[_TaskBoard](#v-taskboard)）：同一個班別時段一張表（不分班組並排），每人一直行、每小時一橫列，色塊上寫著那段時間做什麼。登入時可以點、拖曳（`Editable` = 有登入）；沒登入只能看。
- **沒有顯示在上面的工作**（登入才顯示）：派的人這天已經沒上班的工作，點了可以修改或刪除。
- **說明和圖例**：登入時是操作說明，沒登入是簡短說明；都有休息、請假、加班、不在班內、重疊、超出班的圖例。
- **沒有上班**：輪休、國定假日、請假各一個區塊，列出姓名和所屬班組。
- 登入時如果這天還沒分配工作，頁尾有連到工作分配的提示。

<a id="v-schedule"></a>
### [Views/Schedule/Index.cshtml](../src/Schedule.Web/Views/Schedule/Index.cshtml)

月班表。Model 是 `MonthViewModel`。

- **月份切換**：‹ 上個月、› 下個月、「本月」。
- **顏色對照表**：平常收起來，右上角只有一個小按鈕「班別顏色對照」（前面是前四個顏色排成 2×2 的色點）。點一下展開下拉（Bootstrap dropdown），直式列出使用中的班別時段、輪休、國定假日、休息日加班、使用中的假別的顏色，最後是「+2 加班時數」「-4 請假時數」；再點一下或點旁邊就收起來。
- **步驟引導／這個月沒有班表**：同工作分配首頁。
- **班表**（表格）：
  - 第一列：日期和星期，週末紅字，國定假日紅底白字（滑鼠移上去顯示名稱），今天加藍框。
  - 第二列「輪休班組」：每天輪休的是哪個班組，例如 A、B、C。
  - 依「班組＋班別」分組，每組一個標題列，例如「A 班 日班（1 人）」。
  - 每人一列，每天一格。字和底色由 [DayLook](#s-daylook) 決定：上班日用班別時段的「格子顯示字」（沒填就用名稱第一個字）和班別顏色；休／國／加（休息日加班）／假用出勤狀態的顏色。
  - 有登記加班的格子，字下面多一行紅字 `+時數`（例如 `+2`）。
  - **請假**：格子從左到右代表那天的班（到班～離班），請假的時段塗上假別顏色，例如日班請上半天，左半邊變特休的橘色，字下面多一行咖啡色 `-時數`（扣掉休息後的時數）。整天請假整格塗滿假別顏色，字改成假別的格子顯示字（特、病…），不寫時數。上色用 [LeaveCalculator](#s-leave) 的 `Bands`、`Background` 算出 CSS 漸層。
  - 滑鼠移到格子上馬上顯示說明框：姓名、日期、狀態、班別時間、請假（假別和時間）、加班時數、是否手動改過，以及**當天的工作分配**（依時間一筆一行：時間、產線・機台・工作項目、說明）。有分配工作的格子右上角有一個藍點。說明框由 [site.js](#w-js) 畫（把 `title` 搬到 `data-tip`，`aria-label` 保留給螢幕閱讀器）。
  - 點兩下有班的格子（不用登入），跳到那天的[工作分配](#c-today)首頁（表格的 `data-tasks` 放首頁網址；格子的 `data-date` 是日期）。
  - 沒有資料的格子用斜線底，代表這天不屬於任何班組，例如還沒到職。
  - 左邊姓名欄和上方日期列捲動時固定不動。

<a id="v-overtime-index"></a>
### [Views/Overtime/Index.cshtml](../src/Schedule.Web/Views/Overtime/Index.cshtml)

加班列表頁（點選單「加班」進來的第一個畫面）。Model 是 `OvertimePageModel`。

- 標題旁「＋ 新增加班」按鈕：到 [新增加班](#v-overtime-create)，帶入預設日期 `NewDate`。
- **當月清單**：‹ › 切換月份、人員篩選；每列日期、人員、當天班別（色塊）、時間、時數、備註、編輯、刪除（刪除前跳確認視窗，寫出是誰、哪天、幾點）。窄畫面時表格自己左右捲動。
- **本月累計**：每人一條進度條（固定加班＋登記加班 / 每月上限），超過變紅；滑鼠停著顯示固定和登記各幾小時。

<a id="v-stats-index"></a>
### [Views/Stats/Index.cshtml](../src/Schedule.Web/Views/Stats/Index.cshtml)

統計頁。Model 是 `StatsPageModel`。

- ‹ › 切換月份；右邊「匯出 CSV」（這個月沒資料時按不了）。
- 說明合計怎麼算；有人超過上限時紅字寫「有 N 人超過上限」。
- **表格**：人員（姓名＋工號）、固定加班、登記加班、國定假日、合計、上限。超過上限的列紅底（`table-danger`），合計紅字並寫「超過 X」。

<a id="v-overtime-create"></a>
### [Views/Overtime/Create.cshtml](../src/Schedule.Web/Views/Overtime/Create.cshtml)

新增加班頁。Model 是 `OvertimePageModel`（用到 `Input`）。左上「‹ 回加班列表」。

- **登記加班**（表單），照「先選人、再選時間」的順序分三步：
  1. 誰要加班：JavaScript 呼叫 `DayInfo` 列出所有在職人員（照工號排），可複選、可用姓名或工號搜尋。每人右邊的色塊是他在所選日期的班別，換日期會跟著更新，已勾選的人保持勾選。那天沒有班表的顯示紅框「這天沒有班表」。
  2. 哪一天、幾點到幾點：日期、開始、結束（用 [_QuarterTime](#v-quartertime)，15 分鐘為單位）、自動算出的時數。
  3. 備註（選填）。
  - 勾選人員後，開始時間自動帶入他當天的下班時間（進位到 15 分鐘）。勾選的人下班時間不同時不自動填，改在開始欄下面列出「從下班 20:00 開始」按鈕；自己改過開始時間後就不再自動覆蓋。
  - 黃色提醒：勾選的人這天沒有班表（無法登記）；這次的時數加上去後，會超過每日工時上限或每月加班上限的人（仍可登記）。
- 送出有錯時停在這頁並列出錯誤；成功回加班列表。

<a id="v-overtime-edit"></a>
### [Views/Overtime/Edit.cshtml](../src/Schedule.Web/Views/Overtime/Edit.cshtml)

編輯一筆加班。Model 是 `OvertimeInput`。上方顯示人員和日期（不能改），可以改開始、結束、備註，時數即時計算；下方有「刪除這筆加班」。

<a id="v-leave-index"></a>
### [Views/Leave/Index.cshtml](../src/Schedule.Web/Views/Leave/Index.cshtml)

請假列表頁（點選單「請假」進來的第一個畫面）。Model 是 `LeavePageModel`。

- 標題旁「＋ 新增請假」按鈕：到 [新增請假](#v-leave-create)，帶入預設日期 `NewDate`。
- **當月清單**：‹ › 切換月份、人員篩選；每列日期、人員、假別（色塊）、時間（整天會註明）與班別、時數、備註、編輯、刪除（刪除前跳確認視窗，寫出是誰、哪天、幾點、什麼假）。窄畫面時表格自己左右捲動。
- **本月請假時數**：每人一列，每種假別一欄，最後是合計。

<a id="v-leave-create"></a>
### [Views/Leave/Create.cshtml](../src/Schedule.Web/Views/Leave/Create.cshtml)

新增請假頁。Model 是 `LeavePageModel`（用到 `Input`、`Types`）。左上「‹ 回請假列表」。

- **登記請假**（表單），分四步：
  1. 誰要請假：和加班頁一樣，JavaScript 呼叫 `DayInfo` 列出所有在職人員，可複選、可搜尋；右邊色塊是所選（第一天）日期的班別。
  2. 假別：每種假別一個彩色按鈕，選中的加粗框。
  3. 什麼時候：開始日期、開始時間、結束日期、結束時間（[_QuarterTime](#v-quartertime)）。第一次勾人時自動帶入他那天的整個班；勾選的人班別相同時，有「上半天（到班～第一段休息開始）」「下半天（第一段休息結束～離班）」「整個班」按鈕，夜班落在隔天的時間會自動把日期調成隔天。旁邊即時顯示扣掉休息後的時數；超過一個班時改成提示「登記時依每天的班切開計算」。改開始日期時，結束日期跟著移動同樣天數。
  4. 備註（選填）。
  - 黃色提醒：開始那天沒有班表、不是上班日、已經有請假；結束早於開始。
- 送出有錯時停在這頁並列出錯誤；成功回請假列表。

<a id="v-leave-edit"></a>
### [Views/Leave/Edit.cshtml](../src/Schedule.Web/Views/Leave/Edit.cshtml)

編輯一筆請假。Model 是 `LeaveInput`。上方顯示人員、日期、當天班別（不能改）；可以改假別、開始、結束、備註，有上半天／下半天／整個班按鈕，時數即時計算（扣休息）；下方有「刪除這筆請假」。

<a id="v-taskboard"></a>
### [Views/Shared/_TaskBoard.cshtml](../src/Schedule.Web/Views/Shared/_TaskBoard.cshtml)

工作分配表，顯示在工作分配首頁（partial view）。Model 是 `TaskBoardModel`（日期、分組、能不能點）。

- 同一個班別時段一張表（例如日班一張、夜班一張），不分班組，所有人並排；標題是班別名稱、時段、人數，能點時另有「未分配 N 人」。姓名下方小字是班組和工號。
- **每人一直行**（上方是姓名，捲動時固定在上面）、**每小時一橫列**（左邊是時間，從到班時間起，每列 40px）。
- 工作是色塊，從開始時間畫到結束時間，底色是工作類別的顏色，上面直接寫時間、「產線・機台・工作項目」（有填的才寫）和說明；滑過另外顯示一起做的人和提醒。同一個人時間重疊的工作在他那一直行裡左右並排，加紅框和 ⚠；超出班的時間用虛線框。
- 休息時間是灰色斜線，請假的時段塗上假別顏色（半透明）。
- 能點時（`Editable`）：
  - 在某個人的直行空白處**按住往下拖一段**，放開後到新增頁，帶入這個人和拖過的格子：以一格（一小時的列）為單位，不用對準分鐘，精確時間等色塊出來再拖上下緣調整（拖的時候顯示藍色虛線框和時間）；點兩下空白格子帶那一列起一小時（點一下不動作）。
  - **拖色塊上緣、下緣**（右上角、右下角滑過時出現深色小把手）改開始、結束時間，放開就存檔並重新載入。
  - **按住色塊中間拖到任意一格**：移動整塊工作。上下拖改時間（長度不變），拖到別人的直行就轉給他（可以跨班別的表）；拖的時候顯示半透明虛線色塊和新的時間，放開就存檔並重新載入。拖到表格外面放開 = 取消。
  - **色塊右上角「⋯」**（滑過才出現）打開選單：修改、複製、刪除。按「複製」後畫面上方出現提示，滑鼠移動時有半透明色塊跟著，點任意一個人的任意一格就複製一份給他、從那裡開始；Esc 或點表格外面取消。刪除一樣跳確認視窗。
  - **點兩下色塊**到修改頁；只點一下不動作（避免拖曳或點選時誤進修改頁）。鍵盤 Tab 到色塊按 Enter 照常進去。
  - 都以 5 分鐘為單位，拖曳寫在 [site.js](#w-js)；需要的資料放在 `.tv` 的 `data-start`（到班時間，分鐘）、`data-total`（總分鐘）、`data-date`、`data-create`、`data-resize`、`data-move`、`data-copy`、`data-delete`，`.tv-col` 的 `data-emp`，色塊的 `data-id`、`data-whole`（整個班）；防偽 token 放在隱藏的 `#tv-token` 表單。
- 不能點時（沒登入）只能看：沒有連結、把手和「⋯」，`data-editable="0"`，拖曳程式不會啟用。
- 人多時表格可以左右捲動（每人至少 120px），太長時上下捲動（最高 75% 螢幕）。

<a id="v-worktasks-form"></a>
### [Views/Tasks/Form.cshtml](../src/Schedule.Web/Views/Tasks/Form.cshtml)

新增和修改工作共用。Model 是 `TaskFormModel`；`Id` 是空的表示新增。修改頁在「儲存」旁有「複製成新工作」（到 `/Tasks/Create?copy={id}`）；`CopyFrom` 有值時標題旁顯示「複製來的」，換日期時保留 copy。

1. **哪一天、什麼時候**：日期（新增時換日期會重新載入這頁，列出那天上班的人；修改時反灰）、「整個班」勾選（勾了時間下拉反灰）、開始和結束時間（[_QuarterTime](#v-quartertime)）。改了開始時間而結束還沒填或比較早，結束自動帶一小時後。
2. **做什麼**：產線 → 機台（只列出這條產線的，沒選產線時反灰）→ 工作項目（依類別分組；選了機台時只列出這台機台類型能做的）。說明選填。機台和項目的清單以 JSON 放在 `data-list`，由頁面上的 JavaScript 篩選。
3. **派給誰**：這天上班的人依「班組＋班別」分組勾選，可搜尋姓名或工號；右邊小字是這個人當天的請假和已有幾筆工作。修改時，原本派的人這天已經沒上班的，另外列在「這天沒上班（原本有派）」可以取消。

修改時下方有「刪除這筆工作」（跳出確認視窗）。

<a id="v-quartertime"></a>
### [Views/Shared/_QuarterTime.cshtml](../src/Schedule.Web/Views/Shared/_QuarterTime.cshtml)

時間選擇的部分檢視，Model 是 `QuarterTimeModel`（欄位名稱、id、目前的值、分鐘單位 `Step`，預設 15）。畫出「小時（00～23）」和「分鐘（依 Step：15 → 00、15、30、45；工作分配用 5 → 00、05…55）」兩個下拉，實際送出的是一個隱藏欄位 `HH:mm`。兩個下拉和隱藏欄位的同步寫在 [site.js](#w-js)。

<a id="v-login"></a>
### [Views/Account/Login.cshtml](../src/Schedule.Web/Views/Account/Login.cshtml)

管理登入表單：帳號、密碼、登入按鈕。從其他頁面被導過來時，會說明「新增人員、產生班表、設定等功能需要登入，登入後會回到剛剛的畫面」。錯誤訊息顯示在欄位下方。

<a id="v-setup"></a>
### [Views/Account/Setup.cshtml](../src/Schedule.Web/Views/Account/Setup.cshtml)

建立第一組管理員：帳號、顯示名稱、密碼、再輸入一次密碼。只有系統裡還沒有任何帳號時才會出現。

<a id="v-changepw"></a>
### [Views/Account/ChangePassword.cshtml](../src/Schedule.Web/Views/Account/ChangePassword.cshtml)

改密碼：顯示目前帳號，欄位是目前的密碼、新密碼、再輸入一次新密碼（瀏覽器的密碼管理員會認得 `current-password`、`new-password`），更新密碼按鈕。錯誤顯示在欄位下方。

<a id="v-users"></a>
### [Areas/Admin/Views/Users/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Users/Index.cshtml)

帳號管理。Model 是 `UsersPageModel`。次級管理者只看到說明和改密碼連結。超級管理者看到：

- **新增次級管理者**：帳號、顯示名稱、初始密碼、再輸入一次、新增帳號。
- **帳號清單**：帳號、顯示名稱、權限（超級／次級管理者）、最後登入。次級管理者那列有「重設密碼」，展開新密碼欄位（Bootstrap collapse），送出前跳確認視窗。

<a id="v-emp-index"></a>
### [Areas/Admin/Views/Employees/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Employees/Index.cshtml)

人員清單。Model 是 `List<Employee>`。

- 「新增人員」按鈕；右側切換「也顯示離職人員」或「只看在職」。
- 表格欄位：工號、姓名、人員類別、目前班組、班別時段、期間（開始～結束或至今）、在職或離職。
- 每列有「編輯／調班組」按鈕。
- 沒有人員時提示「請按新增人員」。

<a id="v-emp-create"></a>
### [Areas/Admin/Views/Employees/Create.cshtml](../src/Schedule.Web/Areas/Admin/Views/Employees/Create.cshtml)

新增人員表單。Model 是 `EmployeeInput`。

- 基本資料：工號、姓名、人員類別（DL／IDL／A-TEAM）。
- 第一段班組期間：班組（下拉）、班別時段（下拉）、開始日。
- 還沒有任何班組或班別時段時，上方顯示黃色提醒，連到這兩個設定頁。
- 備註。
- 新增、取消按鈕。

<a id="v-emp-edit"></a>
### [Areas/Admin/Views/Employees/Edit.cshtml](../src/Schedule.Web/Areas/Admin/Views/Employees/Edit.cshtml)

編輯人員，分成三塊。

- **基本資料**（左）：姓名、人員類別、備註、在職勾選，儲存。
- **調班組／換班別**（右上）：新班組、新班別時段、生效日、異動原因，套用。說明舊期間會自動結束、班表會從生效日重算。
- **班組期間歷史**（右下）：每段的開始日、結束日、班組、班別時段、備註，新的在上面。上方說明改錯怎麼處理。每列有：
  - 「修改」：展開下一列的表單（Bootstrap collapse）：開始日、班組、班別時段、備註、儲存，送出前跳確認視窗。送到 `UpdatePeriod`。
  - 「刪除」（只剩一段時不顯示）：跳確認視窗，說明上一段會延長補上、班表會重算。送到 `DeletePeriod`。

<a id="v-generate"></a>
### [Areas/Admin/Views/Generate/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Generate/Index.cshtml)

產生班表。Model 是本月 1 號（`DateOnly`）。

- **左**：選起始月份（一次產生兩個月），產生按鈕。
- **右上「目前狀態」**：在職人數、班表已產生到哪天；有人員沒有班組期間時，用紅字提醒。
- **右下「重新產生時的規則」**：沒資料的日子補上；今天以前不改；手動改過的不改；其餘依目前設定重算。

<a id="v-crews-index"></a>
### [Areas/Admin/Views/Crews/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Crews/Index.cshtml)

班組清單。Model 是 `List<Crew>`，`ViewBag.Members` 是各班組今天的在職人數。

- 每列：代碼、名稱、規則（週期輪班／照星期排）、週期摘要（例如「上4 休2」）、起算日、目前人數、狀態、編輯按鈕。
- 停用的班組整列變灰。上方有「新增班組」。

<a id="v-crews-edit"></a>
### [Areas/Admin/Views/Crews/Edit.cshtml](../src/Schedule.Web/Areas/Admin/Views/Crews/Edit.cshtml)

新增和編輯班組共用。Model 是 `CrewInput`。

- **基本**：代碼（新增時才能輸入）、名稱、規則下拉選單。
- **週期**：每段一列（上班／休息、天數），可以「加一段」或「移除」；旁邊即時顯示一輪共幾天，照星期排不是 7 天時變紅字。
- **起算日**（週期輪班才顯示）。國定假日上不上班改由班別決定，班組這裡不設定。
- **預覽**：從這週一起 4 週的月曆，每格標示上或休，今天加藍框。改任何設定都會立刻重畫（頁面底部的 JavaScript，邏輯和 [RotationCalculator](#s-rotation) 相同；照星期排的預覽不含國定假日）。
- **使用中**勾選、儲存。編輯時另有「刪除班組」（會先跳確認）。
- 加段、刪段後，JavaScript 會把欄位名稱重新編號成 `Segments[0]`、`Segments[1]`…，送出時 ASP.NET 才對得上。

<a id="v-shifts-index"></a>
### [Areas/Admin/Views/Shifts/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Shifts/Index.cshtml)

班別時段清單。Model 是 `List<ShiftType>`。每列：顏色方塊＋代碼、名稱＋月班表格子的樣子、到班～離班、正常工時、固定加班、休息（兩段分兩行）、月加班上限、每日工時上限、國定假日（出勤／放假）、狀態、編輯按鈕。沒填的時段顯示「—」。

<a id="v-shifts-edit"></a>
### [Areas/Admin/Views/Shifts/Edit.cshtml](../src/Schedule.Web/Areas/Admin/Views/Shifts/Edit.cshtml)

新增和編輯班別共用。Model 是 `ShiftInput`。

- 代碼、名稱、格子顯示字（空白 = 名稱第一個字）、顏色（取色器）。
- 時間表格：到班～離班、正常工時、固定加班、休息 1、休息 2，每列「開始」「結束」兩個時間欄，右邊寫必填或選填。
- 每月加班上限（小時）、每日工時上限（小時）、國定假日要出勤（勾選框）、使用中。編輯時另有「刪除班別」。

<a id="v-leavetypes"></a>
### [Areas/Admin/Views/LeaveTypes/Index.cshtml、Edit.cshtml](../src/Schedule.Web/Areas/Admin/Views/LeaveTypes/)

假別清單（Model 是 `List<LeaveType>`）：顏色方塊＋代碼、名稱、整天請假時格子的樣子、請假紀錄筆數、狀態、編輯按鈕。編輯頁（Model 是 `LeaveTypeInput`）：代碼（新增後不能改）、名稱、格子顯示字（空白 = 名稱第一個字）、顏色、使用中，另有「刪除假別」。

<a id="v-holidays"></a>
### [Areas/Admin/Views/Holidays/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Holidays/Index.cshtml)

國定假日。Model 是 `HolidayPageModel`。

- 標題旁 ‹ 年份 › 切換年份。
- 說明國定假日的規則；列出國定假日放假的班別（連到班別時段），沒有的話紅字提醒「所有班別國定假日都照常上班」。
- **新增表單**：日期、名稱、新增。
- **清單**：日期、星期、名稱、刪除（跳確認視窗）。

<a id="v-tasks-index"></a>
### [Areas/Admin/Views/TaskItems/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/TaskItems/Index.cshtml)

工作類別與項目。Model 是 `List<TaskCategory>`（含項目和適用機台類型），`ViewBag.Selected` 是目前選的類別。

- **左**：類別清單（顏色方塊、名稱、項目數），點了右邊就換成那個類別。「新增類別」在上方。
- **右**：選到的類別底下的項目表（代碼、名稱、適用機台類型、狀態、編輯），標題旁有「編輯類別」和「新增項目」。

<a id="v-tasks-category"></a>
### [Areas/Admin/Views/TaskItems/Category.cshtml](../src/Schedule.Web/Areas/Admin/Views/TaskItems/Category.cshtml)

新增和編輯工作類別共用。Model 是 `TaskCategoryInput`。代碼、名稱、顏色、使用中；編輯時另有「刪除類別」。

<a id="v-tasks-item"></a>
### [Areas/Admin/Views/TaskItems/Item.cshtml](../src/Schedule.Web/Areas/Admin/Views/TaskItems/Item.cshtml)

新增和編輯工作項目共用。Model 是 `TaskItemInput`。代碼、類別（下拉選單）、名稱、適用機台類型（逗號分開，留空 = 不限）、使用中；編輯時另有「刪除項目」。

<a id="v-lines-index"></a>
### [Areas/Admin/Views/Lines/Index.cshtml](../src/Schedule.Web/Areas/Admin/Views/Lines/Index.cshtml)

產線與機台。Model 是 `List<Line>`（含機台），`ViewBag.Selected` 是目前選的產線。

- **左**：產線清單（名稱、區域、機台數），點了右邊就換成那條產線。「新增產線」在上方。
- **右**：選到的產線底下的機台表（代碼、名稱、機台類型、狀態、編輯），標題旁有「編輯產線」和「新增機台」。

<a id="v-lines-line"></a>
### [Areas/Admin/Views/Lines/Line.cshtml](../src/Schedule.Web/Areas/Admin/Views/Lines/Line.cshtml)

新增和編輯產線共用。Model 是 `LineInput`。代碼、名稱、區域（選填）、使用中；編輯時另有「刪除產線」。

<a id="v-lines-equipment"></a>
### [Areas/Admin/Views/Lines/Equipment.cshtml](../src/Schedule.Web/Areas/Admin/Views/Lines/Equipment.cshtml)

新增和編輯機台共用。Model 是 `EquipmentInput`。代碼、產線（建立後不能改）、名稱、機台類型（輸入時會建議已用過的類型）、使用中；編輯時另有「刪除機台」。

<a id="v-imports"></a>
### _ViewImports.cshtml、_ViewStart.cshtml

- `_ViewImports`：所有 View 共用的 `@using`（`Schedule.Web`、`Models`、`Navigation`），並啟用 Tag Helper（`asp-action`、`asp-for` 這類寫法）。
- `_ViewStart`：指定所有 View 都套用 `_Layout` 外框。
- Admin 區有自己的一份，內容相同。

---

## 五、Models

### 資料表（Entities）

類別名稱用 PascalCase，資料庫裡自動轉成 snake_case，例如 `EmployeeCrew` → `employee_crews`、`EmpNo` → `emp_no`。共 22 張表。

<a id="m-scheduling"></a>
#### [Data/Entities/Scheduling.cs](../src/Schedule.Web/Data/Entities/Scheduling.cs)：排班設定

| 類別 → 資料表 | 代表什麼 | 主要欄位 |
|---|---|---|
| `ShiftType` → `shift_types` | 班別時段（例如日班、夜班） | `Code` 代碼、`Name` 名稱、`NameEn` 英文名稱（可空）、`ShortName` 月班表格子顯示的字（1～2 字，可空）；`AttendStart/End` 上下班時間；`RegularStart/End` 正常工時；`FixedOtStart/End` 固定加班；`Break1/2Start/End` 兩段休息；`MonthlyOtCap` 每月加班上限（預設 46）；`DailyHourCap` 每日工時上限（預設 12）；`WorksOnHolidays` 國定假日要不要出勤（預設要；不要＝那天改成國定假日，要＝照常上班、整班算加班）；`Color` 顏色；`IsActive` 啟用 |
| `Crew` → `crews` | 班組，一起上班、一起休息的一群人，排法也寫在這裡 | `Code`、`Name`；`RuleType` 排法：CYCLE 循環或 WEEKLY 跟星期；`AnchorDate` 起算日（循環的第 1 天）；`Segments` 分段 |
| `CrewSegment` → `crew_segments` | 班組的一段：上班或休息幾天 | `CrewCode`、`Seq` 順序、`Kind`（WORK／OFF）、`Days` 天數。例如做四休二 = 「WORK 4 → OFF 2」 |
| `Holiday` → `holidays` | 國定假日 | `HolidayDate`、`Name`。那天上不上班看班別的 `WorksOnHolidays` |
| `Employee` → `employees` | 人員 | `EmpNo` 工號（主鍵）、`Name`、`EmpType`（DL／IDL／A-TEAM）、`IsActive` 在職、`Note`、`CrewPeriods` 班組期間 |
| `EmployeeCrew` → `employee_crews` | 人員班組期間：某人從哪天到哪天屬於哪個班組、上哪個班別 | `EmpNo`、`StartDate`、`EndDate`（空 = 至今）、`CrewCode`、`ShiftCode`、`Note`。方法 `Covers(date)` 判斷某天是否在這段期間內。同一人的期間不能重疊（資料庫強制） |

<a id="m-daily"></a>
#### [Data/Entities/Daily.cs](../src/Schedule.Web/Data/Entities/Daily.cs)：每日資料

| 類別 → 資料表 | 代表什麼 | 主要欄位 |
|---|---|---|
| `Attendance` → `attendances` | 個人出勤，每人每天一筆，月班表的每一格 | `EmpNo`＋`WorkDate`（主鍵）；`CrewCode` 當天所屬班組；`ShiftCode` 班別（休息日為空）；`AttendanceCode` 出勤狀態；`IsManual` 手動改過（重算時不覆蓋）；`Note` |
| `Overtime` → `overtimes` | 加班紀錄，一天可以有多段 | `Id`、`EmpNo`、`WorkDate`、`StartTime`、`EndTime`（結束早於開始 = 跨夜）、`BreakMinutes` 區間裡的休息分鐘（加班時數＝區間－休息；舊資料和工作分配自動報的是 0）、`Note` |
| `Leave` → `leaves` | 請假紀錄 | `Id`、`EmpNo`、`WorkDate`、`LeaveCode` 假別、`StartTime`、`EndTime`、`Note` |
| `WorkTask` → `tasks` | 工作安排：某天某時段做某工作 | `Id`、`WorkDate`、`StartTime/EndTime`（都空 = 整個班）、`ItemCode` 工作項目、`LineCode` 產線、`EquipmentCode` 機台（必須屬於那條產線）、`Description`、`Assignees` 指派的人 |
| `TaskAssignee` → `task_assignees` | 工作指派給誰，一個工作可以多人 | `TaskId`、`EmpNo` |
| `DailyNote` → `daily_notes` | 每日備註 | `WorkDate`、`Content` |
| `DailyBreak` → `daily_breaks` | 每日休息：某人某天的一段休息時間（同一人不可重疊、最長 4 小時、結束早於開始 = 跨夜；刪出勤會被擋） | `Id`、`EmpNo`、`WorkDate`、`StartTime`、`EndTime` |
| `AuditLog` → `audit_logs` | 修改歷史：誰在何時對哪筆資料做了什麼 | `Id`、`At`、`Username`（沒有登入者記 system）、`TableName`、`RecordKey`、`Action`（C 新增、U 修改、D 刪除）、`Display` 一句話、`Before`、`After`（jsonb） |
| `IAudited`（標記介面） | 實作它的實體才會被記進修改歷史（白名單）：`Attendance`、`Overtime`、`Leave`、`WorkTask`、`TaskAssignee`、`DailyNote`、`DailyBreak` | 沒有欄位 |

<a id="m-masters"></a>
#### [Data/Entities/Masters.cs](../src/Schedule.Web/Data/Entities/Masters.cs)：基本資料

| 類別 → 資料表 | 代表什麼 | 主要欄位 |
|---|---|---|
| `User` → `users` | 管理員帳號 | `Username`、`PasswordHash` 密碼雜湊、`DisplayName`、`LastLoginAt`、`Role` 帳號等級（`Roles.Super` 1 超級管理者、`Admin` 2 管理者、`Editor` 3 編輯者；第一組管理員是 Super，新增帳號先一律給 Admin）、`IsActive` |
| `AttendanceType` → `attendance_types` | 出勤狀態（上班、輪休、國定假日、休息日加班、請假，可再新增） | `Code`、`Name`、`NameEn` 英文名稱（可空）、`IsWorking` 算不算上班、`Color` 月班表底色 |
| `LeaveType` → `leave_types` | 假別（特休、事假、病假、公假、其他假，可在「設定 → 假別」維護） | `Code`、`Name`、`NameEn` 英文名稱（可空）、`ShortName` 整天請假時格子顯示的字、`Color`、`IsActive` |
| `TaskCategory` → `task_categories` | 工作類別（教育訓練、清機、保養、支援） | `Code`、`Name`、`NameEn` 英文名稱（可空）、`Color`、`Items` |
| `TaskItem` → `task_items` | 工作項目（隸屬某個工作類別） | `Code`、`CategoryCode`、`Name`、`NameEn` 英文名稱（可空）、`EquipTypes`（可在哪些機台類型做；沒有 = 通用） |
| `TaskItemEquipType` → `task_item_equip_types` | 工作項目 ↔ 機台類型（多對多） | `ItemCode`、`EquipType`（文字，例如洗車機） |
| `Line` → `lines` | 產線 | `Code`、`Name`、`NameEn` 英文名稱（可空）、`Area`、`Equipments` |
| `Equipment` → `equipments` | 機台，隸屬一條產線 | `Code`、`Name`、`NameEn` 英文名稱（可空）、`LineCode`、`EquipType` 機台類型 |

<a id="m-codes"></a>
#### [Data/Entities/Codes.cs](../src/Schedule.Web/Data/Entities/Codes.cs)

程式裡用到的固定代碼，集中在這裡，避免到處寫字串。

| 類別 | 值 |
|---|---|
| `RuleType` | `CYCLE` 循環、`WEEKLY` 跟隨星期 |
| `SegmentKind` | `WORK`、`OFF` |
| `Attendance` | `WORK`、`OFF`、`HOLIDAY`、`OT`、`LEAVE` |
| `EmpType` | `DL`、`IDL`、`A-TEAM` |

<a id="m-dbcontext"></a>
#### [Data/AppDbContext.cs](../src/Schedule.Web/Data/AppDbContext.cs)

EF Core 和資料庫之間的橋樑。

- **DbSet**：每張表一個，例如 `db.Employees`、`db.Attendances`，Controller 和 Service 透過它們查詢、寫入。
- `HolidayDatesAsync(from, to)`：這段期間的國定假日日期，排班、加班合計、月班表共用。
- **OnModelCreating**：設定每張表的
  - 主鍵：例如 `attendances` 是（工號＋日期）
  - 外鍵：例如出勤的班組必須存在於 `crews`
  - 檢查條件：例如 CYCLE 班組一定要有起算日、顏色必須是 `#RRGGBB`、加班開始和結束不能相同、有機台就一定要有產線
  - 索引：加快依日期、依人查詢
  - `btree_gist` 擴充功能：搭配 migration 裡的 EXCLUDE 條件，防止同一人的班組期間重疊
  - 工作的（產線, 機台）用複合外鍵對到機台的（產線, 代碼），確保機台屬於那條產線
- **刪除規則**：只有三種會連帶刪除：班組 → 分段、工作項目 → 機台類型對應、工作 → 指派。其他一律禁止刪除被引用的資料，例如有出勤紀錄的人員不能直接刪。
- 最後呼叫 `SeedData.Apply` 放入初始資料。

<a id="m-seed"></a>
#### [Data/SeedData.cs](../src/Schedule.Web/Data/SeedData.cs)

建立資料表時一起寫入的初始資料，只放系統本身需要的通用分類。

| 資料 | 內容 |
|---|---|
| 出勤狀態 | 上班（白）、輪休（灰）、國定假日（灰）、休息日加班（綠，代碼 OT）、請假（橘）。排班程式會用到這五種，所以一定要有 |
| 假別 | 特休（橘）、事假（淺紅）、病假（粉紅）、公假（淺咖啡）、其他假（灰咖啡，代碼 LEAVE，格子顯示「假」）。都是勞基法的通用分類；顏色避開班別常用的黃、紫、藍和休息的灰、休息日加班的綠。管理員可以在「設定 → 假別」改名稱、顏色或新增 |

**不放在這裡的**：
- 班別時段、班組與輪班規則、工作類別與項目：這些是各單位自己的資料，由管理員在「設定」畫面輸入，不寫在程式碼裡。要一次匯入很多筆時，可以用本機的 `docs/company-seed.local.sql`（不進 Git，見 README 步驟 4-1）。
- 人員：有真實姓名，由「人員」畫面輸入。

<a id="m-migrations"></a>
#### [Data/Migrations/](../src/Schedule.Web/Data/Migrations/)

`dotnet ef migrations add` 自動產生，記錄資料表結構的每一次變更。`dotnet ef database update` 依序執行。

| 檔案 | 內容 |
|---|---|
| `20261202075227_InitialCreate.cs` | 第一版：建立 20 張表、初始資料，另外手動加了「班組期間不可重疊」的 EXCLUDE 條件 |
| `20261202075227_InitialCreate.Designer.cs` | 自動產生的中繼資料，不用手動改 |
| `*_RestDayOvertimeColor.cs` | 出勤狀態 OT 改名「休息日加班」、顏色改綠 |
| `*_ShiftShortName.cs` | `shift_types` 加 `short_name`（格子顯示字） |
| `*_ShiftDailyHourCap.cs` | `shift_types` 加 `daily_hour_cap`（每日工時上限，預設 12） |
| `*_LeaveTypes.cs` | `leave_types` 加 `short_name`（格子顯示字）；新增特休、事假、病假、公假，原本的「請假」改名「其他假」 |
| `*_HolidayByShift.cs` | `shift_types` 加 `works_on_holidays`；拿掉 `crews.follows_holidays`、`holidays.kind`（補班刪掉）。原本用在跟國定假日班組的班別自動設成國定假日放假 |
| `*_SuperAdmin.cs` | `users` 加 `is_super_admin`；最早建立的帳號設成超級管理者（已被 `Wave0Schema` 換成 `role`） |
| `*_OvertimeBreak.cs` | `overtimes` 加 `break_minutes`（預設 0、不能是負的） |
| `*_Wave0Schema.cs` | 第 0 波：`users.is_super_admin` 換成 `role`（手寫 SQL 保留原本的超級管理者）；新增 `audit_logs`、`daily_breaks`；七張主檔加 `name_en`；`overtimes`、`leaves`、`daily_breaks` 加「同一人時段不可重疊」的 EXCLUDE 條件（用到 btree_gist，InitialCreate 已啟用） |
| `AppDbContextModelSnapshot.cs` | 目前資料表結構的快照，下次產生 migration 時用來比對差異 |

拉到有新 migration 的版本後，要再跑一次 `dotnet ef database update`（見 README「拉到新版程式之後」）。

<a id="m-error"></a>
#### [Models/ErrorViewModel.cs](../src/Schedule.Web/Models/ErrorViewModel.cs)

錯誤頁用：`RequestId` 請求編號、`ShowRequestId` 是否顯示。

<a id="m-viewmodels"></a>
### 畫面用的 Model

不是資料表，只用來在 Controller 和 View 之間傳資料，或接收表單輸入。寫在各自的 Controller 檔案裡。

| 類別 | 所在檔案 | 用在 | 內容 |
|---|---|---|---|
| `TodayGroup` | [TodayController.cs](../src/Schedule.Web/Controllers/TodayController.cs) | 工作分配 | 一組人：標題、時段、出勤清單 |
| `TodayViewModel` | 同上 | 工作分配 | 日期、今天、上班的組、沒上班的組、第一次使用進度、這天的分配表 `Board`、有沒有工作 `HasTasks`、每日備註 `Note` 與修改時間 `NoteUpdatedAt`、沒顯示在表上的工作 `Orphans` |
| `MonthRow` | [ScheduleController.cs](../src/Schedule.Web/Controllers/ScheduleController.cs) | 月班表 | 一個人＋他每天的出勤 |
| `MonthGroup` | 同上 | 月班表 | 一組（A 班 日班）的標題和人員列 |
| `MonthViewModel` | 同上 | 月班表 | 月初、月底、今天、分組、出勤狀態、班別、每天輪休班組、每人每天加班時數 `OtHours`、每人每天請假 `Leaves`、假別 `LeaveTypes`、每人每天的工作分配 `Tasks`、國定假日 `Holidays`（日期 → 名稱）、第一次使用進度、日期清單 |
| `OvertimeInput` | [OvertimeController.cs](../src/Schedule.Web/Controllers/OvertimeController.cs) | 登記、編輯加班 | 日期、人員（多選）、開始、結束、備註 |
| `OvertimeRow` | 同上 | 加班清單 | 一筆加班、姓名、當天樣子（`DayLook`）、時數 |
| `OvertimeTotalRow` | 同上 | 本月累計 | 工號、姓名、`MonthOvertime` |
| `OvertimePageModel` | 同上 | 加班頁 | 月份、人員篩選、表單內容、清單、累計、篩選用人員清單 |
| `QuarterTimeModel` | 同上 | [_QuarterTime](#v-quartertime) | 欄位名稱、id、目前的值、分鐘單位（預設 15） |
| `LeaveInput` | [LeaveController.cs](../src/Schedule.Web/Controllers/LeaveController.cs) | 登記、編輯請假 | 人員（多選）、假別、開始日期、開始時間、結束日期、結束時間、備註 |
| `LeaveRow` | 同上 | 請假清單 | 一筆請假、姓名、假別、班別名稱、時數、是否整天 |
| `LeaveTotalRow` | 同上 | 本月請假時數 | 工號、姓名、每種假別的時數；`Total` 合計 |
| `LeavePageModel` | 同上 | 請假頁 | 月份、人員篩選、表單內容、使用中假別、清單、時數、篩選用人員清單 |
| `TaskInput` | [TasksController.cs](../src/Schedule.Web/Controllers/TasksController.cs) | 新增、修改工作 | 日期、整個班、開始、結束、產線、機台、工作項目、說明、人員（多選）、`Overtime`（超出班的部分幫他報加班） |
| `TaskBar` | 同上 | 分配表 | 一塊工作：id、上緣與高度（%）、車道、是否重疊、是否超出班、顏色、時間文字、字、說明、滑過說明 |
| `TimeMark` | 同上 | 分配表 | 休息、請假、加班、不在班內的底色區塊：上緣與高度（%）、顏色、說明 |
| `TaskPersonColumn` | 同上 | 分配表 | 一個人一直行：工號、姓名、班組、工作色塊、車道數、請假區塊、加班區塊 |
| `TaskBoardModel` | 同上 | [_TaskBoard](#v-taskboard) | 日期、分組、能不能點 |
| `TaskShiftGroup` | 同上 | 分配表 | 一個班別時段一張表：標題、時段、每格開始時間、休息區塊、延長出來不在班內的區塊（`Off`）、人員行；`Unassigned` 沒工作的人數 |
| `TaskPerson`、`TaskPeopleGroup` | 同上 | 工作表單 | 可勾選的人（工號、姓名、是否上班、當天請假與已有工作）和分組 |
| `TaskFormModel` | 同上 | 工作表單 | 工作 id（空 = 新增）、從哪筆複製（`CopyFrom`）、表單內容、人員分組、產線、機台與工作項目（給 JavaScript） |
| `LeaveTypeInput` | [LeaveTypesController.cs](../src/Schedule.Web/Areas/Admin/Controllers/LeaveTypesController.cs) | 新增、編輯假別 | 代碼、名稱、格子顯示字、顏色、使用中 |
| `HolidayInput`、`HolidayPageModel` | [HolidaysController.cs](../src/Schedule.Web/Areas/Admin/Controllers/HolidaysController.cs) | 國定假日 | 日期、名稱；頁面：年份、當年清單、表單內容、國定假日放假的班別名稱 |
| `LoginInput` | [AccountController.cs](../src/Schedule.Web/Controllers/AccountController.cs) | 登入表單 | 帳號、密碼、登入後回哪頁 |
| `SetupInput` | 同上 | 建立管理員表單 | 帳號、顯示名稱、密碼（至少 8 字）、再輸入一次 |
| `ChangePasswordInput` | 同上 | 改密碼表單 | 目前的密碼、新密碼（至少 8 字）、再輸入一次新密碼 |
| `EmployeeInput` | [EmployeesController.cs](../src/Schedule.Web/Areas/Admin/Controllers/EmployeesController.cs) | 新增、編輯人員 | 工號、姓名、人員類別、在職、備註；新增時另有班組、班別、開始日 |
| `CrewChangeInput` | 同上 | 調班組 | 工號、新班組、新班別、生效日、異動原因 |
| `CrewInput`、`SegmentInput` | [CrewsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/CrewsController.cs) | 新增、編輯班組 | 代碼、名稱、規則、起算日、使用中、各段（上班／休息、天數）；`IsNew` 區分新增或編輯 |
| `SettingsRules` | 同上 | 各設定頁 | 代碼格式規則和錯誤訊息 |
| `ShiftInput` | [ShiftsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/ShiftsController.cs) | 新增、編輯班別 | 代碼、名稱、格子顯示字、5 組時段的開始結束、月加班上限、每日工時上限、顏色、使用中 |
| `TaskCategoryInput` | [TaskItemsController.cs](../src/Schedule.Web/Areas/Admin/Controllers/TaskItemsController.cs) | 新增、編輯工作類別 | 代碼、名稱、顏色、使用中 |
| `TaskItemInput` | 同上 | 新增、編輯工作項目 | 代碼、類別、名稱、適用機台類型（逗號分開的文字）、使用中 |
| `LineInput` | [LinesController.cs](../src/Schedule.Web/Areas/Admin/Controllers/LinesController.cs) | 新增、編輯產線 | 代碼、名稱、區域、使用中 |
| `EquipmentInput` | 同上 | 新增、編輯機台 | 代碼、產線、名稱、機台類型、使用中 |

欄位上的 `[Required]`、`[StringLength]`、`[Display(Name = "...")]` 等標記，決定了必填檢查、長度限制和畫面上顯示的欄位名稱。

---

## 六、Services（商業邏輯）

排班規則集中在這裡，不寫在 Controller 裡，所以可以單獨測試。

<a id="s-rotation"></a>
### [Services/RotationCalculator.cs](../src/Schedule.Web/Services/RotationCalculator.cs)

純計算，不碰資料庫。

| 方法 | 做什麼 |
|---|---|
| `Resolve(crew, date)` | 回傳某班組在某天是 `Work` 還是 `Off`（國定假日不在這裡處理） |
| `KindAt(segments, index)` | 第 index 天落在哪一段 |
| `Mod(a, n)` | 取餘數，負數也回正值，所以起算日之前的日期也算得出來 |

計算方式：
- **CYCLE**：第幾天 =（日期 − 起算日）除以循環天數的餘數。例如做四休二循環 6 天：第 0–3 天上班、第 4–5 天休。
- **WEEKLY**：星期一是第 0 天，分段合計必須是 7 天。

<a id="s-planner"></a>
### [Services/SchedulePlanner.cs](../src/Schedule.Web/Services/SchedulePlanner.cs)

純計算，不碰資料庫。

| 方法 | 做什麼 |
|---|---|
| `Plan(periods, crews, from, to, holidays, offOnHolidays)` | 對每個人、每一天：找出這天有效的班組期間 → 用 `RotationCalculator` 算上班或休息 → 上班日遇到國定假日、而且班別在 `offOnHolidays`（國定假日不出勤）時改成國定假日（班別空白），其他班別照常上班 → 產生 `PlannedDay`（工號、日期、班組、班別、出勤狀態）。這天不屬於任何期間就跳過 |
| `Merge(planned, existing, empNos, from, to, today)` | 跟資料庫現有的出勤比對，分成三類：<br>• **新增**：這天還沒有資料<br>• **更新**：有資料、內容不同，而且「今天以後」且「沒手動改過」<br>• **刪除**：規則算不出來（例如已調離），而且「今天以後」且「沒手動改過」 |
| `CanOverwrite(a, today)` | 可以覆蓋的條件：日期 ≥ 今天，而且不是手動改過的 |

資料類別：`PlannedDay`（算出的一天）、`MergeResult`（新增、更新、刪除三份清單）。

<a id="s-generator"></a>
### [Services/ScheduleGenerator.cs](../src/Schedule.Web/Services/ScheduleGenerator.cs)

會讀寫資料庫，把上面兩個純計算串起來。

| 方法 | 做什麼 |
|---|---|
| `GenerateMonthsAsync(startMonth, months = 2, onlyEmpNo)` | 從某月 1 號起，產生 N 個月 |
| `RegenerateDaysAsync(days)` | 國定假日是絕對的：重算這些日子（沒給就是所有國定假日）已經產生的班表，一天一天用 `GenerateAsync(d, d, includePast: true)`；回傳有變動的人天數。新增、刪除國定假日，或改了班別的「國定假日要出勤」時用 |
| `GenerateAsync(from, to, onlyEmpNo, includePast)` | `includePast` 為 true 時今天以前的日子也重算（手動改過的仍然不動）。<br>1. 讀班組和分段、這段期間的國定假日、國定假日不出勤的班別、在職人員的班組期間、現有出勤<br>2. `SchedulePlanner.Plan` 計算<br>3. `SchedulePlanner.Merge` 比對<br>4. 寫回資料庫<br>`onlyEmpNo` 有值時只處理這個人（調班組時用）。<br>有加班或請假紀錄的日子不會被刪除，免得紀錄跟著消失 |

回傳 `GenerateSummary`：起訖日、新增、更新、刪除的天數。

<a id="s-setupstatus"></a>
### [Services/SetupStatus.cs](../src/Schedule.Web/Services/SetupStatus.cs)

第一次使用的進度：`HasAdmin` 有沒有管理員、`HasShifts` 有沒有使用中的班別時段、`HasCrews` 有沒有使用中的班組、`Employees` 在職人數、`HasSchedule` 有沒有任何班表。全部都有時 `IsComplete` 為真，步驟引導就不再顯示。`LoadAsync(db)` 從資料庫讀取。

<a id="s-overtime"></a>
### [Services/OvertimeCalculator.cs](../src/Schedule.Web/Services/OvertimeCalculator.cs)

純計算，不碰資料庫。

| 方法 | 做什麼 |
|---|---|
| `Span(start, end)`、`Hours(start, end)` | 一段時間換成分鐘、算時數；結束早於（或等於）開始代表跨夜，例如 22:00–02:00 = 4 小時 |
| `Hours(overtime)` | 一筆加班的時數：區間扣掉 `BreakMinutes`，最少 0。加班清單、月班表格子、`MonthTotals`、`DayHours` 都用它，統計、CSV、上限提醒跟著一致 |
| `Overlaps(s1, e1, s2, e2)` | 同一天兩段時間是否重疊（相接不算） |
| `FixedHours(shift)` | 班別每天的固定加班時數 |
| `ShiftWorkHours(shift)` | 班別一天的上班時數：到班～離班扣掉休息 1、休息 2 |
| `DayHours(attendance, shifts, dayOvertimes, dayLeaves)` | 當天工時與上限：上班日＝班別上班時數－當天請假時數＋當天加班；休息日、整天請假只算加班。上限用班別的 `DailyHourCap`，沒有班別（休息日）用 12 |
| `MonthTotals(attendances, overtimes, shifts, holidays)` | 一個月每人的加班：每個上班日加班別固定加班＋登記的加班＋國定假日上班的整個班（`ShiftWorkHours`）；上限用當月最後一個有班別的日子所屬班別的 `MonthlyOtCap`，沒有就用 46 |
| `Format(hours)` | 顯示用，最多兩位小數：2 → 「2」、1.5 → 「1.5」、0.25 → 「0.25」（時間都是 5 分鐘的倍數，兩位小數不會讓加總對不上） |

資料類別：`MonthOvertime`（工號、固定、登記、上限、國定假日 `Holiday`；`Total` 合計、`IsOver` 是否超過）。

<a id="s-leave"></a>
### [Services/LeaveCalculator.cs](../src/Schedule.Web/Services/LeaveCalculator.cs)

純計算，不碰資料庫。請假時間都放在「當天班別的時間軸」上看：從到班時間起算，早於到班的時間算隔天，所以夜班（例如 20:00–05:00）請 01:00–05:00 也比較得出來。

| 方法 | 做什麼 |
|---|---|
| `ShiftSpan(shift)`、`Pos(shift, time)`、`LeaveSpan(shift, start, end)` | 換成班別時間軸上的分鐘 |
| `Within(shift, start, end)` | 請假是否完全落在到班～離班之內 |
| `Hours(shift, start, end)` | 請假時數：扣掉和休息 1、休息 2 重疊的部分。例如日班 08:00–17:00、12–13 休息，請 08:00–12:00 是 4 小時，請整個班是 8 小時 |
| `IsFullDay(shift, leaves)` | 當天請假時數 ≥ 班別上班時數，就算整天 |
| `Split(from, to, workDays)` | 把一段連續的請假時間依每個上班日的班切開：每天取請假時間和到班～離班重疊的部分。例如 12/5 13:00～12/7 12:00 → 12/5 13:00–17:00、12/6 整個班、12/7 08:00–12:00 |
| `Bands(shift, leaves, types)` | 每段請假在格子裡從左邊幾 % 到幾 %、用哪個假別顏色 |
| `Background(baseColor, bands)` | 組成 CSS `linear-gradient`：底色是班別顏色，請假的部分換成假別顏色；沒有請假就只回傳底色 |
| `Short(leaveType)` | 整天請假時格子裡的字：格子顯示字，沒填就用名稱第一個字 |

資料類別：`LeaveBand`（From、To 百分比、顏色）。

<a id="s-daylook"></a>
### [Services/DayLook.cs](../src/Schedule.Web/Services/DayLook.cs)

`DayLook.Of(attendance, shifts, types)` 決定一天在畫面上的樣子：`Short` 格子裡的字、`Name` 完整名稱、`Color` 底色。上班日跟著班別時段（格子顯示字或名稱第一個字、班別顏色）；其他狀態用出勤狀態的顏色，字固定為休、國、加、假。月班表、加班清單、加班表單的人員清單都用它，顏色規則只寫一次。

<a id="s-crewperiodchain"></a>
### [Services/CrewPeriodChain.cs](../src/Schedule.Web/Services/CrewPeriodChain.cs)

一個人的班組期間是一串接在一起的區間（上一段結束在下一段開始的前一天）。修改、刪除歷史期間時用這裡的規則，保持前後接得起來、不重疊。只改記憶體裡的物件，不存檔。

| 方法 | 做什麼 |
|---|---|
| `Previous(periods, target)`、`Next(periods, target)` | 上一段、下一段（照開始日） |
| `CheckNewStart(periods, target, newStart)` | 新開始日要在上一段的開始日之後、下一段的開始日之前、不晚於這段的結束日；不行時回傳錯誤訊息 |
| `MoveStart(periods, target, newStart)` | 上一段原本結束在 target 前一天時，改成結束在新開始日前一天；回傳被改的那段 |
| `ExtendPreviousOver(periods, target)` | 刪除 target 前：上一段原本接在它前面時延長到它的結束日（target 是最後一段就變成至今）；回傳被延長的那段 |

<a id="s-tasktimeline"></a>
### [Services/TaskTimeline.cs](../src/Schedule.Web/Services/TaskTimeline.cs)

工作分配時間軸的計算，不碰資料庫。時間都放在「班別的時間軸」上看（從到班時間起算的分鐘，跨夜的班會超過 1440），和 [LeaveCalculator](#s-leave) 同一套。

| 方法 | 做什麼 |
|---|---|
| `Window(shift, extra)` | 一張表的時間範圍：到班～離班，有加班時往前、往後延長（往前以整小時對齊到班時間，列的時間不變） |
| `HourCount(shift 或 window)` | 要畫幾列：範圍的小時數，不滿一小時也算一列 |
| `Hours(shift 或 window)` | 每一列的開始時間，每小時一列（夜班會跨過 00:00） |
| `At(minutes)` | 時間軸上的分鐘換回時鐘時間 |
| `Span(shift, start, end)` | 工作、加班在時間軸上的位置：選離班最近的那一天（日班到班前的加班在前面、夜班凌晨的在後面）；開始、結束空白 = 整個班 |
| `Percent(shift 或 window, span)` | 換成畫面上的上緣、高度百分比（以所有列的總分鐘為 100%），超出的部分切掉 |
| `Covered(span, allowed)` | 這段是否完全落在這些時段（班、加班）裡，相連的時段算一段 |
| `Uncovered(span, allowed, step)` | 這段沒被班、加班蓋到的部分（要另外報加班的時段），每段往外取整到 step 分鐘（預設 15） |
| `Lanes(items)` | 把一個人的工作排進車道（同一直行裡左右並排）：依開始時間排序，放進第一條空出來的，回傳每筆的車道和總條數 |
| `Overlapping(items)` | 和其他工作時間重疊的那些（相接不算） |
| `Within(shift, start, end)` | 工作時間是否在到班～離班之內 |
| `Fits(itemTypes, equipType)` | 工作項目能不能用在這個機台類型：項目沒限定、機台沒填類型、或類型相符（不分大小寫） |
| `TimeText(start, end)` | 顯示用文字：`08:30–10:30` 或「整個班」 |

資料類別：`TimeSpanOnShift`（Start、End 分鐘；`Overlaps` 判斷重疊）。

---

## 七、其他

<a id="n-navmenu"></a>
### [Navigation/NavMenu.cs](../src/Schedule.Web/Navigation/NavMenu.cs)

上方功能列的唯一定義。要新增或調整功能，只改這個檔案，版面會自動跟著變。

- `NavItem`：一個項目，包含標題、Area、Controller、Action、是否需要登入。
- `NavSection`：一個主功能和它的子項目。點主功能會去第一個子項目。
- `NavMenu.Sections`：

| 主功能 | 子項目 |
|---|---|
| 班表 | 月班表、產生班表 🔒 |
| 工作分配 | 工作分配（首頁，原本的「今日」） |
| 加班請假 | 加班、請假（看清單不用登入，新增、修改、刪除要登入） |
| 統計 | 統計 |
| 設定 | 人員、班組與輪班、班別時段、假別、國定假日、產線與機台、工作項目、改密碼、帳號管理（全部 🔒）。改密碼在 AccountController，帳號管理在 Admin 的 UsersController（只有超級管理者能新增、重設） |

- `NavMenu.Find(area, controller, action)`：判斷目前頁面屬於哪個主功能和子項目，用來反白選單。先找 Controller 和 Action 都相同的；找不到，再找只有 Controller 相同的（例如人員的新增、編輯頁也算在「人員」）。工作的新增、修改頁（TasksController）算在「工作分配」。

<a id="w-css"></a>
### [wwwroot/css/site.css](../src/Schedule.Web/wwwroot/css/site.css)

| 區塊 | 內容 |
|---|---|
| 全站 | 字型（微軟正黑體）、背景色 |
| 月班表 `.sched` | 表格框線、固定的姓名欄和日期列、週末紅字、國定假日 `th.holiday` 紅底白字、今天藍框、分組標題、沒資料的斜線底、圖例 |
| 功能列 `.main-nav`、`.sub-nav` | 選單反白、滑過效果、子選單底線、🔒 大小；功能列捲動時固定在上方 |
| 步驟引導 `.steps` | 圓形編號、完成打勾、下一步藍色 |
| 工作分配首頁 `.today-group` | 分組區塊、人員小卡 |
| 班組預覽 `.crew-preview` | 預覽月曆的格子：上班白底、休息灰底、今天藍框 |
| 顏色方塊 `.swatch` | 班別、工作類別旁的小色塊 |
| 加班 `.ot-step`、`.day-pill`（`.none` 沒有班表）、`.ot-people`、`.ot-person`、`.ot-total` | 表單步驟標題、班別色塊標籤、登記表單的人員勾選區、本月累計的進度條 |
| 月班表加班 `.sched td.cell .ot`、`.legend .ot-legend` | 格子下方紅字 `+時數`、圖例的說明 |
| 請假 `.lv-types`、`.lv-type`、`.sched td.cell .lv`、`.legend .lv-legend` | 假別選擇按鈕（選中加粗框）、格子下方咖啡色 `-時數`、圖例的說明 |
| 工作分配表拖曳 `.tv-grip`（`.top`、`.bottom`）、`.tv-sel`、`.tv-bar.resizing`、`.tv-bar.moving`、`.tv-ghost`、`.tv-menu`、`.tv-menu-list`、`.tv-tip`、`body.tv-copying` | 色塊上下緣的拖曳區（右上、右下角的小把手滑過才出現）、拖一段時的藍色虛線框、正在調整的色塊、移動中原本那塊變淡、移動或複製時跟著滑鼠的半透明色塊、右上角「⋯」和它的選單、複製時上方的提示、複製時游標 |
| 月班表 `.has-task`、`.sched-tip`、`.to-tasks` | 有分配工作的格子右上角藍點、滑鼠移到格子上的說明框、可以點兩下到工作分配的格子（手指游標） |
| 工作分配表 `.tv-*` | `.tv` 表格（`--people` 人數、`--hours` 列數）、`.tv-name` 姓名（捲動時固定）、`.tv-hour` 時間、`.tv-col` 一個人的直行、`.tv-slot` 可點的空格、`.tv-bar` 工作色塊（`.clash` 紅框、`.outside` 虛線；`.tv-time`、`.tv-label`、`.tv-note` 時間、工作、說明）、`.tv-break` 休息斜線、`.tv-leave` 請假色塊、`.tv-ot` 加班（半透明綠色斜紋、左邊綠線，z-index 2 蓋在工作色塊上、滑鼠穿透）、`.tv-off` 不在班內（灰底）；`.tl-key-*` 圖例 |
| 工作表單 `.tk-people`、`.tk-group` | 依班組分組的人員勾選區 |
| 每日備註 `.today-note` | 每日備註（保留換行） |
| 日期欄位 `.date-box`、`.date-text`、`.date-native`、`.date-pick` | 年/月/日文字框＋📅 按鈕；原本的日期欄位藏起來（仍在畫面上，月曆才開得出來） |
| 顏色對照表 `.legend-btn`、`.legend-dots`、`.dropdown-menu.legend`、`.legend-row` | 月班表右上角的小按鈕（2×2 色點）和展開後每一列的色塊＋名稱 |

<a id="w-js"></a>
### [wwwroot/js/site.js](../src/Schedule.Web/wwwroot/js/site.js)

時間選擇 [_QuarterTime](#v-quartertime) 的共用程式：小時、分鐘兩個下拉改變時，組成 `HH:mm` 寫進隱藏欄位，並觸發 `input` 事件讓頁面重算時數。`qtimeSet(id, "HH:mm")` 讓其他程式設定時間（自動進位到 15 分鐘），例如加班頁帶入下班時間。

工作分配表拖曳（只在 `.tv[data-editable="1"]` 啟用；拖一段新增以一格＝一小時為單位，其他拖曳 5 分鐘為單位）：在某人直行的空白處按住拖一段 → 畫出藍色虛線框（對齊整格），放開後到 `/Tasks/Create?...&start=&end=`；點一下格子不動作，`dblclick` 才照格子連結（鍵盤 Enter 照常）。拖色塊的 `.tv-grip`（右上角改開始、右下角改結束）→ 即時移動色塊和時間文字，放開後 POST `/Tasks/Resize`（帶 `#tv-token` 的防偽 token），成功或失敗都重新載入；失敗時伺服器回的訊息先放進 `sessionStorage.flashError`，重新載入後在頁面上方顯示紅色訊息（和 `TempData["Error"]` 同樣式），不用 `alert()`（有些瀏覽器不顯示它）。按住色塊中間拖 → 複製一個 `.tv-ghost` 跟著滑鼠移到滑過的直行（可以跨班別的表），放開後 POST `/Tasks/Move`（id、原本那一直行的 from、放下那一直行的 to、時間有變才帶 start），沒動超過 4px 就當成點一下（不動作；`dblclick` 才到修改頁，鍵盤 Enter 的 click `detail` 是 0 照常進去）。「⋯」選單（`.tv-menu-list`，放在 body）：修改 → 色塊的連結；複製 → 進入複製模式（`.tv-tip` 提示、`.tv-ghost` 跟著滑鼠），document 的 click（capture）在直行上就 POST `/Tasks/Copy`（id、emp、start），點別處或 Esc 取消；刪除 → 動態建一個帶 `data-confirm` 和防偽 token 的表單送到 `/Tasks/Delete/{id}`，用同一個確認視窗。手機觸控不啟用拖一段（避免擋住捲動）。

拖到班外問要不要報加班：每個直行有 `data-allowed`（這個人能上班的時段：班＋已登記的加班，`起-迄` 分鐘，和 `.tv` 的 `data-start` 同一條軸）、`data-room-day`、`data-room-month`（還能加班幾分鐘）。新增（拖一段）、移動、複製、拉色塊上下緣放開時先呼叫 `decide(col, a, b, mode)`：都在 `data-allowed` 裡就照舊；超出時算出要報的加班（和後端一樣 15 分鐘往外取整），跳出視窗（Bootstrap modal），內容只有「某某 加班上限到 HH:mm（每日工時上限／每月加班上限）」，按鈕「加班到 HH:mm」（到班前是「HH:mm 開始加班」）／「不加班」／取消。上限只提醒：超過時訊息多一句「這次會超過上限，仍可以登記」，「加班到」照樣報到底；另外多一個「加到上限」按鈕（`data-pick="cap"`）：剩下的額度（取 min(每日, 每月) 往下取整到 15 分鐘）接在超出的那一邊（下班後優先、不然到班前），工作照同樣規則夾進延長後的時段，送出時帶 `overtime=true`，後端報的加班剛好在額度內；額度不到 15 分鐘就沒有這個按鈕。選加班 → 送出時多帶 `overtime=true`（拖一段新增是帶到新增頁網址）；選不加班 → 時間夾回和這段重疊最多的那段能上班的時段（`move` 長度不變往內挪，`resize` 切掉超出的部分）；取消 → 不動（拉上下緣的色塊還原）。

表格往外長：`.tv` 有 `data-grow-min`、`data-grow-max`（這組人裡最早、最晚能上班到哪裡：班或加班的邊界再加上那個人的每日工時剩餘額度）。拖曳中（新增、移動、拉上下緣）每 0.4 秒檢查一次，滑鼠停在直行的上下緣或超出時 `grow(tv, before)` 長出一列（新的列整列 `.tv-off` 灰底、時間標籤、空白格），`--hours`、`data-start`、`data-total` 跟著改，所有色塊、底色區塊的 % 位置重新換算，往下長時頁面跟著捲一點；到 grow 範圍就不再長。重新載入後只保留真的有加班的範圍。

月班表說明框：`.sched td.cell[title]` 的 title 搬到 `data-tip`（也放進 `aria-label`），滑鼠移入時在格子下方（不夠放就上方）顯示 `.sched-tip`，第一行粗體、「工作分配：」這行灰字；移出或捲動時隱藏。`.sched` 的 `data-tasks` 有值時，有班的格子加上 `.to-tasks`，點兩下到 `{data-tasks}?date={data-date}`。

日期欄位一律「年/月/日」：瀏覽器內建的 `input[type=date]`、`input[type=month]` 會依電腦語系顯示（例如 12/07/2026），所以頁面載入時把每個這種欄位包成 `.input-group.date-box`：前面一個文字框 `.date-text`（id 是原 id 加 `_text`，原本指向它的 `<label>` 改指向文字框；顯示 `2026/12/07`，月份 `2026/12`），後面 📅 按鈕呼叫原欄位的 `showPicker()`。原欄位加上 `.date-native` 藏起來，送出的仍是它的 ISO 值（`2026-12-07`），後端不用改。文字框接受 `/`、`-`、`.` 分隔或 8 碼數字，離開或按 Enter 時寫回原欄位並觸發 `input`、`change`（頁面原本的 onchange 照常運作，例如工作分配換日期、加班重抓班別）；格式不對加 `is-invalid` 紅框、不改原值。頁面程式設定原欄位 `.value`（例如請假自動帶結束日期）時，也會同步到文字框（覆寫該欄位的 `value` setter）。原欄位 `disabled` 時文字框和按鈕也停用。

刪除確認：表單加上 `data-confirm="確定刪除…？"`，按刪除時在頁面上跳出確認視窗（Bootstrap modal，第一次用到時才建立），顯示這段文字，按「確定刪除」才送出，按「取消」或 × 就不刪。不用瀏覽器的 `confirm()`，因為有些瀏覽器（例如 Claude 桌面版內建瀏覽器）不顯示它、直接當成取消，刪除就按不下去。用在加班、請假、工作分配、班別、班組、假別、工作項目、產線、機台的刪除。不是刪除的（修改班組期間、重設密碼）另外加 `data-confirm-ok="確定修改"`：標題改成「確認」、按鈕寫那個字並改成藍色。

`wwwroot/lib/` 底下是 Bootstrap、jQuery 等第三方套件，不用修改。

<a id="t-tests"></a>
### 測試：[tests/Schedule.Tests](../tests/Schedule.Tests/)

xUnit 測試，執行 `dotnet test`。只測純計算的部分，不需要資料庫。

| 測試 | 驗證什麼 |
|---|---|
| `RotationCalculatorTests.ThreeCrewsFourTwo_ExactlyOneCrewRestsEachDay` | 三組錯開兩天的做四休二（虛構班組 A/B/C），每天剛好一組輪休，順序正確 |
| `RotationCalculatorTests.Cycle_WorksBeforeAnchorDate` | 起算日之前的日期也算得對 |
| `RotationCalculatorTests.Cycle_MultipleSegments` | 多段的循環（做二休三做二休二，一輪 9 天） |
| `SchedulePlannerTests.Plan_UsesPeriodShiftAndSwitchesCrewOnStartDate` | 用期間的班別；調班組時從生效日切換 |
| `SchedulePlannerTests.Plan_HolidayFollowsShift_OffShiftGetsHoliday_OthersWork` | 國定假日：不出勤的班別改成國定假日，其他班別照常上班，輪休照樣休（虛構班別 REG/DAY） |
| `SchedulePlannerTests.Plan_SkipsDaysWithoutPeriod` | 不屬於任何期間的日子不產生 |
| `SchedulePlannerTests.Merge_KeepsPastAndManualDays_UpdatesFutureAutoDays` | 過去和手動改過的不動，未來的自動資料會更新 |
| `OvertimeCalculatorTests.Hours_HandlesOvernight` | 一般、跨夜、半小時的時數 |
| `OvertimeCalculatorTests.HoursOfOvertime_SubtractsBreak` | 一筆加班扣休息：整班、跨夜、休息 0、休息比區間長（最少 0） |
| `OvertimeCalculatorTests.MonthTotals_RegisteredSubtractsBreak` | 每月的登記加班扣休息 |
| `OvertimeCalculatorTests.DayHours_RestDayOvertimeSubtractsBreak` | 休息日加班的當天工時扣休息 |
| `OvertimeCalculatorTests.Overlaps_TouchingIsNotOverlap` | 重疊判斷，相接不算、跨夜也算得對 |
| `OvertimeCalculatorTests.DayHours_ShiftMinusBreaksPlusOvertime` | 當天工時＝班別扣休息＋加班；休息日只算加班、用預設上限 |
| `OvertimeCalculatorTests.MonthTotals_AddsFixedOnWorkDaysAndUsesLastShiftCap` | 每月合計含固定加班，上限用月底的班別（虛構班別 DAY/NIGHT） |
| `OvertimeCalculatorTests.MonthTotals_HolidayWorkCountsWholeShift` | 國定假日上班整個班（扣休息）算加班、計入上限；國定假日放假的不算 |
| `StatsCsvTests.ToCsv_HeaderRowsTwoDecimalsAndOverFlag` | 統計 CSV：表頭、兩位小數、超過上限寫「是」、姓名有逗號和引號時加引號（虛構人員小明、小華） |
| `LeaveCalculatorTests.Hours_SubtractsBreaks` | 上半天、下半天、整個班、跨過休息的請假時數 |
| `LeaveCalculatorTests.Hours_NightShiftAcrossMidnight` | 跨夜班別的請假時數（扣掉午夜的休息） |
| `LeaveCalculatorTests.Within_ChecksShiftSpan` | 請假超出到班～離班會被擋 |
| `LeaveCalculatorTests.IsFullDay_WhenLeavesCoverWorkHours` | 上半天＋下半天＝整天 |
| `LeaveCalculatorTests.Background_PaintsLeavePortion` | 格子塗色的位置與 CSS 漸層 |
| `LeaveCalculatorTests.Split_RangeAcrossDaysFollowsEachShift` | 跨三天的請假切成下午、整天、上午；休息日不產生 |
| `LeaveCalculatorTests.Split_NightShiftBelongsToStartDay` | 凌晨的請假算在前一天的夜班 |
| `LeaveCalculatorTests.DayHours_SubtractsLeave` | 當天工時扣掉請假 |
| `TaskTimelineTests.Hours_StartAtAttendStart_PartialHourCounts` | 格子從到班時間開始，不滿一小時也算一格 |
| `TaskTimelineTests.Hours_NightShiftWrapsMidnight` | 夜班的格子跨過 00:00 |
| `TaskTimelineTests.Span_BlankTimes_IsWholeShift` | 沒填時間 = 整個班 |
| `TaskTimelineTests.Span_NightShiftAfterMidnight_IsNextDay` | 夜班凌晨的工作排在時間軸後段 |
| `TaskTimelineTests.Percent_IsShareOfAllHourColumns` | 色塊的上緣與高度百分比 |
| `TaskTimelineTests.Lanes_OverlappingGoBelow_FreeLaneReused` | 重疊的並排到下一條車道，空出來的車道再利用 |
| `TaskTimelineTests.Overlapping_FindsOnlyClashes_TouchingIsFine` | 只標出真的重疊的，相接不算 |
| `TaskTimelineTests.Fits_ItemTypesAgainstEquipment` | 工作項目和機台類型的對應 |
| `TaskTimelineTests.Within_ChecksShiftBounds` | 工作時間是否在班內（含跨夜） |
| `TaskTimelineTests.Window_ExtendsForOvertimeAfterShift` | 下班後加班，表往後延長 |
| `TaskTimelineTests.Window_ExtendsBeforeShift_AlignedToAttendStart` | 到班前加班，表往前延長、列的時間仍對齊 |
| `TaskTimelineTests.Window_NightShiftOvertimeAfterMidnight` | 夜班下班後（隔天早上）加班 |
| `TaskTimelineTests.Uncovered_GivesOvertimeToReport_RoundedTo15` | 超出班的部分、扣掉已登記的加班、到班前，都往外取整到 15 分鐘 |
| `TaskTimelineTests.Covered_CountsOvertimeJoinedToShift` | 班接著加班算在班內；沒加班就算超出 |
| `CrewPeriodChainTests.CheckNewStart_MustStayBetweenNeighbours` | 修改歷史期間：開始日不能撞到上一段、下一段的開始日（虛構班組 A、B、C） |
| `CrewPeriodChainTests.MoveStart_PreviousEndFollows` | 改開始日時上一段的結束日跟著移；第一段沒有上一段 |
| `CrewPeriodChainTests.ExtendPreviousOver_UndoesCrewChange` | 刪除期間時上一段延長補上（刪最後一段變至今、刪中間接到它的結束日、刪第一段不延長） |
| `TaskLabelTests.ItemOnly`、`ItemAndLine`、`ItemLineAndEquipment` | 色塊上的字：產線・機台・工作項目，有填的才寫 |
