# 📊 Monitoring Features Usage Guide

## 🎯 Overview
Your Insurance Agent Bot now has comprehensive monitoring capabilities. This guide shows you how to use each feature effectively.

## 1. 📝 **Structured Logging**

### How to Use:
The bot automatically logs all activities with structured formatting.

### Log Locations:
- **Console Output**: Real-time logs while running
- **Log Files**: `logs/bot-{date}.log` (e.g., `logs/bot-2025-10-18.log`)

### Example Log Entries:
```
[20:13:35 INF] InsuranceAgentBot.Services.MetricsService: Gauge system.memory.working_set set to 41611264
[20:13:36 INF] InsuranceAgentBot.Workers.TelegramBotWorker: Bot 'bekind1111_bot' started.
[20:14:02 INF] InsuranceAgentBot.Services.UpdateHandler: 📨 Received update type: Message from user: 1074298543
```

### How to Monitor:
```powershell
# View real-time logs
Get-Content "logs/bot-$(Get-Date -Format 'yyyy-MM-dd').log" -Wait

# Search for errors
Select-String -Path "logs/*.log" -Pattern "ERR|FATAL"

# View specific service logs
Select-String -Path "logs/*.log" -Pattern "MetricsService"
```

## 2. 📊 **System Metrics Collection**

### What's Monitored:
- **Memory Usage**: Working Set, Private Memory, Virtual Memory, GC Total
- **CPU Usage**: Total Processor Time, User Processor Time
- **Thread Count**: Active application threads
- **Garbage Collection**: Collections by generation (0, 1, 2)

### How to View:
Metrics are automatically logged every 5 minutes:
```
[20:13:35 INF] InsuranceAgentBot.Services.MetricsService: Gauge system.memory.working_set set to 41611264
[20:13:35 INF] InsuranceAgentBot.Services.MetricsService: Gauge system.cpu.total_processor_time set to 15.625
[20:13:35 INF] InsuranceAgentBot.Services.MetricsService: Gauge system.threads.count set to 15
```

### Performance Analysis:
```powershell
# Monitor memory usage trends
Select-String -Path "logs/*.log" -Pattern "system.memory.working_set" | ForEach-Object { 
    $_ -match "set to (\d+)" | Out-Null; [PSCustomObject]@{
        Time = ($_ -split '\[')[1].Split(' ')[0]
        Memory = [math]::Round($matches[1]/1MB, 2)
    }
}

# Check CPU usage over time
Select-String -Path "logs/*.log" -Pattern "system.cpu.total_processor_time"
```

## 3. 🏥 **Health Checks**

### What's Monitored:
- **Telegram API Connectivity**: Can the bot reach Telegram servers?
- **Internet Connectivity**: Is the server connected to the internet?
- **Bot Status**: Is the bot properly authenticated and functional?

### How to Monitor:
Health checks run automatically every 2 minutes. Check logs for:
```
[20:15:35 INF] InsuranceAgentBot.Services.BotHealthCheckService: Health check passed - Bot: bekind1111_bot, ID: 8399949044
```

### Manual Health Check:
You can trigger health checks by monitoring the logs or checking admin notifications.

## 4. 🚨 **Admin Notification System**

### Setup Admin Chat IDs:
Edit `appsettings.json`:
```json
{
  "AdminChatIds": [
    "1074298543",
    "ADDITIONAL_ADMIN_CHAT_ID_HERE"
  ]
}
```

### Notification Types:
1. **Info** ℹ️ - System metrics reports, general information
2. **Warning** ⚠️ - Performance degradation, connectivity issues
3. **Error** ❌ - Application errors, failed operations
4. **Critical** 🚨 - System failures, bot offline

### What You'll Receive:
```
🚨 CRITICAL

Exception Occurred

Context: Update processing failed for type: Message
Type: ArgumentNullException
Message: Value cannot be null
Stack Trace: ...

🕐 2025-10-18 20:15:30 UTC
```

### Periodic Reports:
Every 10 minutes, you'll receive system metrics:
```
ℹ️ INFO

System Metrics Report

Memory (Working Set): 39.7 MB
Memory (GC Total): 1.1 MB
Active Threads: 15

Bot Activity:
• messages processed: 45
• errors encountered: 0
• health checks passed: 12

🕐 2025-10-18 20:25:00 UTC
```

## 5. 🔍 **Performance Monitoring**

### Bot Performance Metrics:
- **Update Processing Time**: How long each message takes to process
- **Success/Failure Rates**: Ratio of successful vs failed operations
- **User Interaction Patterns**: Which features are used most

### View Performance Data:
```powershell
# Check update processing times
Select-String -Path "logs/*.log" -Pattern "Timer.*update_processing.*recorded"

# View success rates
Select-String -Path "logs/*.log" -Pattern "updates_processed_successfully|updates_failed"

# Monitor user interactions
Select-String -Path "logs/*.log" -Pattern "Received update type"
```

## 6. 🛠️ **Troubleshooting with Monitoring**

### Common Scenarios:

#### **Bot Not Responding**
1. Check health check logs:
```powershell
Select-String -Path "logs/*.log" -Pattern "Health check|BotHealthCheckService"
```

2. Look for Telegram API errors:
```powershell
Select-String -Path "logs/*.log" -Pattern "telegram|TelegramBotClient"
```

#### **High Memory Usage**
1. Monitor memory trends:
```powershell
Select-String -Path "logs/*.log" -Pattern "system.memory" | Select-Object -Last 20
```

2. Check for memory leaks:
```powershell
Select-String -Path "logs/*.log" -Pattern "gc_total"
```

#### **Slow Response Times**
1. Check processing times:
```powershell
Select-String -Path "logs/*.log" -Pattern "Timer.*recorded"
```

2. Monitor thread count:
```powershell
Select-String -Path "logs/*.log" -Pattern "threads.count"
```

#### **User Complaints**
1. Find user-specific logs:
```powershell
Select-String -Path "logs/*.log" -Pattern "user: 1074298543"
```

2. Check error context:
```powershell
Select-String -Path "logs/*.log" -Pattern "ERR.*user.*1074298543" -Context 3
```

## 7. 📱 **Real-Time Monitoring Dashboard**

### Create PowerShell Monitoring Script:
```powershell
# monitor.ps1
while ($true) {
    Clear-Host
    Write-Host "🤖 Insurance Agent Bot - Live Monitor" -ForegroundColor Green
    Write-Host "Last Updated: $(Get-Date)" -ForegroundColor Yellow
    Write-Host ""
    
    # Show recent activity
    Write-Host "📊 Recent Activity (Last 10 entries):" -ForegroundColor Cyan
    Get-Content "logs/bot-$(Get-Date -Format 'yyyy-MM-dd').log" -Tail 10
    
    Write-Host ""
    Write-Host "🔄 Refreshing in 30 seconds..." -ForegroundColor Gray
    Start-Sleep 30
}
```

### Run Live Monitor:
```powershell
.\monitor.ps1
```

## 8. 📈 **Performance Optimization**

### Using Metrics for Optimization:

#### **Memory Optimization**:
- Monitor `system.memory.working_set` trends
- Watch for increasing `gc_total` values
- Check `gc.generation_*_collections` for GC pressure

#### **Performance Tuning**:
- Track `update_processing` timer values
- Monitor `updates_processed_successfully` vs `updates_failed`
- Watch thread count for concurrency issues

#### **Scaling Decisions**:
- Use CPU usage trends for scaling up/down
- Monitor message processing rates
- Track user interaction patterns

## 9. 🚨 **Alert Configuration**

### Critical Thresholds to Watch:
- **Memory**: > 100MB working set
- **CPU**: > 80% sustained usage
- **Errors**: > 5% failure rate
- **Response Time**: > 5 seconds average

### Setting Up External Alerts:
You can extend the admin notification system to integrate with:
- **Email notifications**
- **SMS alerts**
- **Slack/Discord webhooks**
- **PagerDuty/OpsGenie**

## 10. 📋 **Daily Monitoring Checklist**

### Morning Check (5 minutes):
- [ ] Review overnight error logs
- [ ] Check system metrics trends
- [ ] Verify bot health status
- [ ] Review admin notifications

### Weekly Review (15 minutes):
- [ ] Analyze performance trends
- [ ] Review log file sizes and cleanup
- [ ] Check user activity patterns
- [ ] Plan optimizations if needed

### Commands for Daily Monitoring:
```powershell
# Quick health check
Select-String -Path "logs/*.log" -Pattern "FATAL|ERR" | Select-Object -Last 5

# Performance summary
Select-String -Path "logs/*.log" -Pattern "system.memory.working_set" | Select-Object -Last 1

# User activity
Select-String -Path "logs/*.log" -Pattern "Received update type" | Measure-Object
```

## 🎯 **Pro Tips**

1. **Set up log rotation** to prevent disk space issues
2. **Create PowerShell aliases** for common monitoring commands
3. **Use Windows Task Scheduler** to run daily monitoring scripts
4. **Configure backup strategies** for important log data
5. **Document your specific alert thresholds** based on usage patterns

Your Insurance Agent Bot now has **enterprise-grade monitoring**! Use these features to maintain optimal performance and quickly resolve any issues. 🚀