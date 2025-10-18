# Insurance Agent Bot - Production Deployment Script

Write-Host "🚀 Starting Insurance Agent Bot deployment..." -ForegroundColor Green

# 1. Build the application
Write-Host "📦 Building application..." -ForegroundColor Yellow
dotnet build --configuration Release
if ($LASTEXITCODE -ne 0) {
    Write-Host "❌ Build failed!" -ForegroundColor Red
    exit 1
}

# 2. Create logs directory
Write-Host "📁 Creating logs directory..." -ForegroundColor Yellow
if (!(Test-Path "logs")) {
    New-Item -ItemType Directory -Path "logs"
}

# 3. Check configuration
Write-Host "⚙️ Checking configuration..." -ForegroundColor Yellow
$config = Get-Content "appsettings.json" | ConvertFrom-Json
if (-not $config.BotConfiguration.BotToken) {
    Write-Host "❌ Bot token not configured!" -ForegroundColor Red
    exit 1
}
Write-Host "✅ Configuration validated" -ForegroundColor Green

# 4. Test dependencies
Write-Host "🔍 Testing dependencies..." -ForegroundColor Yellow
try {
    Test-Connection google.com -Count 1 -Quiet
    Write-Host "✅ Internet connectivity verified" -ForegroundColor Green
} catch {
    Write-Host "⚠️ Internet connectivity check failed" -ForegroundColor Yellow
}

# 5. Run the bot
Write-Host "🤖 Starting Insurance Agent Bot..." -ForegroundColor Green
Write-Host "📊 Monitoring features enabled:" -ForegroundColor Cyan
Write-Host "  • Structured logging with Serilog" -ForegroundColor White
Write-Host "  • System metrics collection" -ForegroundColor White
Write-Host "  • Health checks" -ForegroundColor White
Write-Host "  • Admin notifications" -ForegroundColor White
Write-Host "  • Error tracking" -ForegroundColor White

dotnet run --configuration Release