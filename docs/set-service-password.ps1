# 正式機用：把 schedule_app 的資料庫密碼設成 ScheduleWeb 服務專用的環境變數 Database__Password。
# 只有這個服務讀得到（存在服務的登錄機碼，不是全機環境變數），不會寫進任何檔案或指令紀錄。
# 要用「系統管理員身分」的 PowerShell 執行：
#   powershell -ExecutionPolicy Bypass -File <手冊說的資料夾>\set-service-password.ps1
$service = 'ScheduleWeb'
$key = "HKLM:\SYSTEM\CurrentControlSet\Services\$service"
if (-not (Test-Path $key)) { Write-Host "找不到服務 $service，請先做 DEPLOY.md 建立服務的步驟。" -ForegroundColor Red; exit 1 }
$secure = Read-Host 'schedule_app 的密碼（畫面不顯示，輸入完按 Enter）' -AsSecureString
$plain = [Net.NetworkCredential]::new('', $secure).Password
if ([string]::IsNullOrEmpty($plain)) { Write-Host '沒有輸入密碼，未儲存。' -ForegroundColor Red; exit 1 }
# 保留同一個機碼裡其他的環境變數，只換掉 Database__Password
$list = New-Object System.Collections.Generic.List[string]
foreach ($e in @((Get-ItemProperty $key -Name Environment -ErrorAction SilentlyContinue).Environment)) { if ($e -and $e -notlike 'Database__Password=*') { $list.Add($e) } }
$list.Add("Database__Password=$plain")
Set-ItemProperty $key -Name Environment -Type MultiString -Value $list.ToArray()
Write-Host '完成：已儲存。重新啟動服務後生效：Restart-Service ScheduleWeb' -ForegroundColor Green
