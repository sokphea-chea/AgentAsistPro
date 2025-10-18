# 🔍 Quick Monitoring Commands

# Show current system metrics
Write-Host "📊 Current System Status:" -ForegroundColor Green

# Memory usage
$memoryLog = Select-String -Path "logs/bot-20251018.log" -Pattern "system.memory.working_set.*set to (\d+)" | Select-Object -Last 1
if ($memoryLog) {
    $memoryBytes = [regex]::Match($memoryLog.Line, "set to (\d+)").Groups[1].Value
    $memoryMB = [math]::Round($memoryBytes / 1MB, 2)
    Write-Host "💾 Memory Usage: $memoryMB MB" -ForegroundColor Cyan
}

# Bot health
$healthCheck = Select-String -Path "logs/bot-20251018.log" -Pattern "Health check passed" | Select-Object -Last 1
if ($healthCheck) {
    $time = [regex]::Match($healthCheck.Line, "\[(\d{2}:\d{2}:\d{2})").Groups[1].Value
    Write-Host "💚 Last Health Check: $time - PASSED" -ForegroundColor Green
}

# Active services
Write-Host "`n🔧 Service Status:" -ForegroundColor Green
$services = Select-String -Path "logs/bot-20251018.log" -Pattern "service.*started|service.*working" | Select-Object -Last 5
foreach ($service in $services) {
    $serviceName = if ($service.Line -match "(\w+Service)") { $matches[1] } else { "Unknown" }
    $time = [regex]::Match($service.Line, "\[(\d{2}:\d{2}:\d{2})").Groups[1].Value
    Write-Host "✅ $serviceName - $time" -ForegroundColor White
}

# Recent bot activity
Write-Host "`n📈 Recent Activity:" -ForegroundColor Green
$recentActivity = Get-Content "logs/bot-20251018.log" | Select-Object -Last 10
foreach ($line in $recentActivity) {
    if ($line -match "ERR|FATAL") {
        Write-Host "❌ $line" -ForegroundColor Red
    } elseif ($line -match "Health check|Bot.*started") {
        Write-Host "✅ $line" -ForegroundColor Green
    } else {
        Write-Host "ℹ️ $line" -ForegroundColor Gray
    }
}

Write-Host "`n📋 Monitoring Commands Available:" -ForegroundColor Yellow
Write-Host "• .\monitor.ps1          - Live monitoring dashboard"
Write-Host "• .\quick-status.ps1     - Quick status check (this script)"
Write-Host "• Get-Content logs/*.log -Wait  - Real-time log viewing"