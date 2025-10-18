# 📊 Live Monitoring Script for Insurance Agent Bot

Write-Host "🤖 Insurance Agent Bot - Live Monitor" -ForegroundColor Green
Write-Host "=====================================" -ForegroundColor Green

function Show-SystemMetrics {
    Write-Host "📊 Current System Metrics:" -ForegroundColor Cyan
    $todayLog = "logs/bot-$(Get-Date -Format 'yyyy-MM-dd').log"
    
    if (Test-Path $todayLog) {
        # Memory usage
        $memoryLog = Select-String -Path $todayLog -Pattern "system.memory.working_set.*set to (\d+)" | Select-Object -Last 1
        if ($memoryLog) {
            $memoryBytes = [regex]::Match($memoryLog.Line, "set to (\d+)").Groups[1].Value
            $memoryMB = [math]::Round($memoryBytes / 1MB, 2)
            Write-Host "  💾 Memory Usage: $memoryMB MB" -ForegroundColor White
        }
        
        # Thread count
        $threadsLog = Select-String -Path $todayLog -Pattern "system.threads.count.*set to (\d+)" | Select-Object -Last 1
        if ($threadsLog) {
            $threads = [regex]::Match($threadsLog.Line, "set to (\d+)").Groups[1].Value
            Write-Host "  🧵 Active Threads: $threads" -ForegroundColor White
        }
        
        # GC collections
        $gcLog = Select-String -Path $todayLog -Pattern "system.gc.generation_0_collections.*set to (\d+)" | Select-Object -Last 1
        if ($gcLog) {
            $gc = [regex]::Match($gcLog.Line, "set to (\d+)").Groups[1].Value
            Write-Host "  🗑️ GC Collections (Gen 0): $gc" -ForegroundColor White
        }
    } else {
        Write-Host "  ⚠️ No log file found for today" -ForegroundColor Yellow
    }
}

function Show-BotStatus {
    Write-Host "`n🤖 Bot Status:" -ForegroundColor Cyan
    $todayLog = "logs/bot-$(Get-Date -Format 'yyyy-MM-dd').log"
    
    if (Test-Path $todayLog) {
        # Bot started
        $botStarted = Select-String -Path $todayLog -Pattern "Bot.*started" | Select-Object -Last 1
        if ($botStarted) {
            $time = [regex]::Match($botStarted.Line, "\[(\d{2}:\d{2}:\d{2})").Groups[1].Value
            Write-Host "  ✅ Bot Started at: $time" -ForegroundColor Green
        }
        
        # Health checks
        $healthCheck = Select-String -Path $todayLog -Pattern "Health check passed" | Select-Object -Last 1
        if ($healthCheck) {
            $time = [regex]::Match($healthCheck.Line, "\[(\d{2}:\d{2}:\d{2})").Groups[1].Value
            Write-Host "  💚 Last Health Check: $time - PASSED" -ForegroundColor Green
        }
        
        # Services status
        $services = @("RenewalReminderService", "AppointmentReminderService", "MonitoringHostedService")
        foreach ($service in $services) {
            $serviceLog = Select-String -Path $todayLog -Pattern "$service.*started|$service.*working" | Select-Object -Last 1
            if ($serviceLog) {
                $status = if ($serviceLog.Line -match "started|working") { "✅ RUNNING" } else { "❌ STOPPED" }
                Write-Host "  $status $service" -ForegroundColor White
            }
        }
    }
}

function Show-RecentActivity {
    Write-Host "`n📈 Recent Activity (Last 5 minutes):" -ForegroundColor Cyan
    $todayLog = "logs/bot-$(Get-Date -Format 'yyyy-MM-dd').log"
    
    if (Test-Path $todayLog) {
        $fiveMinutesAgo = (Get-Date).AddMinutes(-5).ToString("HH:mm:ss")
        $recentLogs = Get-Content $todayLog | Where-Object { 
            $_ -match "\[(\d{2}:\d{2}:\d{2})" -and $matches[1] -ge $fiveMinutesAgo 
        } | Select-Object -Last 10
        
        if ($recentLogs) {
            foreach ($log in $recentLogs) {
                if ($log -match "ERR|FATAL") {
                    Write-Host "  ❌ $log" -ForegroundColor Red
                } elseif ($log -match "update.*received|message.*processed") {
                    Write-Host "  📨 $log" -ForegroundColor Yellow
                } else {
                    Write-Host "  ℹ️ $log" -ForegroundColor Gray
                }
            }
        } else {
            Write-Host "  💤 No recent activity" -ForegroundColor Gray
        }
    }
}

function Show-ErrorSummary {
    Write-Host "`n🚨 Error Summary (Today):" -ForegroundColor Red
    $todayLog = "logs/bot-$(Get-Date -Format 'yyyy-MM-dd').log"
    
    if (Test-Path $todayLog) {
        $errors = Select-String -Path $todayLog -Pattern "ERR|FATAL"
        $warnings = Select-String -Path $todayLog -Pattern "WRN"
        
        Write-Host "  ❌ Errors: $($errors.Count)" -ForegroundColor Red
        Write-Host "  ⚠️ Warnings: $($warnings.Count)" -ForegroundColor Yellow
        
        if ($errors.Count -gt 0) {
            Write-Host "  Latest Error:" -ForegroundColor Red
            Write-Host "    $($errors[-1].Line)" -ForegroundColor White
        }
    }
}

function Test-BotConnectivity {
    Write-Host "`n🌐 Connectivity Test:" -ForegroundColor Cyan
    
    # Test internet
    try {
        $ping = Test-Connection google.com -Count 1 -Quiet
        if ($ping) {
            Write-Host "  ✅ Internet: Connected" -ForegroundColor Green
        } else {
            Write-Host "  ❌ Internet: Disconnected" -ForegroundColor Red
        }
    } catch {
        Write-Host "  ⚠️ Internet: Test Failed" -ForegroundColor Yellow
    }
    
    # Check if bot process is running
    $botProcess = Get-Process | Where-Object { $_.ProcessName -like "*dotnet*" -and $_.MainWindowTitle -eq "" }
    if ($botProcess) {
        Write-Host "  ✅ Bot Process: Running (PID: $($botProcess.Id))" -ForegroundColor Green
    } else {
        Write-Host "  ❌ Bot Process: Not Found" -ForegroundColor Red
    }
}

# Main monitoring loop
while ($true) {
    Clear-Host
    Write-Host "🤖 Insurance Agent Bot - Live Monitor" -ForegroundColor Green
    Write-Host "Last Updated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')" -ForegroundColor Yellow
    Write-Host "=====================================" -ForegroundColor Green
    
    Show-SystemMetrics
    Show-BotStatus
    Show-RecentActivity
    Show-ErrorSummary
    Test-BotConnectivity
    
    Write-Host "`n🔄 Refreshing in 30 seconds... (Press Ctrl+C to exit)" -ForegroundColor Gray
    Start-Sleep 30
}