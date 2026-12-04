# 把 schedule_app 的資料庫密碼存進 User Secrets（開發機用，不會進 Git）。
# 執行：powershell -ExecutionPolicy Bypass -File <專案資料夾>\docs\set-db-password.ps1
$project = Join-Path $PSScriptRoot '..\src\Schedule.Web'
$secure = Read-Host 'schedule_app 的密碼（畫面不顯示，輸入完按 Enter）' -AsSecureString
$plain = [Net.NetworkCredential]::new('', $secure).Password
if ([string]::IsNullOrEmpty($plain)) { Write-Host '沒有輸入密碼，未儲存。' -ForegroundColor Red; exit 1 }
dotnet user-secrets set 'Database:Password' $plain --project $project
if ($LASTEXITCODE -eq 0) { Write-Host '完成：已儲存。' -ForegroundColor Green } else { Write-Host '儲存失敗，請把上面的訊息貼給開發者。' -ForegroundColor Red }
