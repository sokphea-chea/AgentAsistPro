# Insurance Agent Bot Deployment Script for PowerShell
Write-Host "🚀 Insurance Agent Bot Deployment Helper" -ForegroundColor Green
Write-Host "========================================" -ForegroundColor Green

# Navigate to project root
$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $projectRoot

# Check if git is initialized
if (-not (Test-Path ".git")) {
    Write-Host "📦 Initializing Git repository..." -ForegroundColor Yellow
    git init
    git add .
    git commit -m "Initial commit - Insurance Agent Bot"
}

Write-Host ""
Write-Host "🔧 Available Deployment Options:" -ForegroundColor Cyan
Write-Host "1. Railway (Recommended - `$5 credit)" -ForegroundColor White
Write-Host "2. Render (Free with sleep)" -ForegroundColor White
Write-Host "3. Fly.io (Always-on free tier)" -ForegroundColor White
Write-Host "4. Heroku (Limited hours)" -ForegroundColor White
Write-Host "5. Local Docker Test" -ForegroundColor White
Write-Host ""

$choice = Read-Host "Choose deployment option (1-5)"

switch ($choice) {
    "1" {
        Write-Host "🚂 Railway Deployment" -ForegroundColor Green
        Write-Host "1. Go to https://railway.app" -ForegroundColor White
        Write-Host "2. Sign up with GitHub" -ForegroundColor White
        Write-Host "3. Click 'Deploy from GitHub repo'" -ForegroundColor White
        Write-Host "4. Select this repository" -ForegroundColor White
        Write-Host "5. Railway will use deployment/railway.toml for configuration" -ForegroundColor White
        Write-Host "6. Set environment variables:" -ForegroundColor White
        Write-Host "   BOT_TOKEN = YOUR_BOT_TOKEN" -ForegroundColor Yellow
        Write-Host "   TEST_CHAT_ID = YOUR_CHAT_ID" -ForegroundColor Yellow
        Write-Host "   ASPNETCORE_ENVIRONMENT = Production" -ForegroundColor Yellow
        
        # Copy railway config to root if needed
        if (Test-Path "deployment/railway.toml") {
            Copy-Item "deployment/railway.toml" "railway.toml" -Force
            Write-Host "✅ Railway configuration copied to root" -ForegroundColor Green
        }
        
        # Open Railway in browser
        Start-Process "https://railway.app"
    }
    "2" {
        Write-Host "🎨 Render Deployment" -ForegroundColor Green
        Write-Host "1. Go to https://render.com" -ForegroundColor White
        Write-Host "2. Click 'New Web Service'" -ForegroundColor White
        Write-Host "3. Connect your GitHub repository" -ForegroundColor White
        Write-Host "4. Render will use deployment/render.yaml for configuration" -ForegroundColor White
        Write-Host "5. Set environment variables in Render dashboard" -ForegroundColor White
        
        # Copy render config to root if needed
        if (Test-Path "deployment/render.yaml") {
            Copy-Item "deployment/render.yaml" "render.yaml" -Force
            Write-Host "✅ Render configuration copied to root" -ForegroundColor Green
        }
        
        # Open Render in browser
        Start-Process "https://render.com"
    }
    "3" {
        Write-Host "✈️ Fly.io Deployment" -ForegroundColor Green
        if (Get-Command flyctl -ErrorAction SilentlyContinue) {
            Write-Host "Fly CLI detected. Deploying..." -ForegroundColor Green
            
            # Copy Dockerfile to root for fly.io
            Copy-Item "deployment/Dockerfile" "Dockerfile" -Force
            Copy-Item "deployment/.dockerignore" ".dockerignore" -Force
            
            flyctl launch --dockerfile deployment/Dockerfile
        } else {
            Write-Host "Install Fly CLI first:" -ForegroundColor Yellow
            Write-Host "Run: iwr https://fly.io/install.ps1 -useb | iex" -ForegroundColor White
            Write-Host "Then run this script again" -ForegroundColor White
            
            # Ask if user wants to install Fly CLI
            $install = Read-Host "Install Fly CLI now? (y/n)"
            if ($install -eq "y" -or $install -eq "Y") {
                iwr https://fly.io/install.ps1 -useb | iex
                Write-Host "✅ Fly CLI installed. Please run this script again." -ForegroundColor Green
            }
        }
    }
    "4" {
        Write-Host "🟣 Heroku Deployment" -ForegroundColor Green
        Write-Host "1. Install Heroku CLI from https://devcenter.heroku.com/articles/heroku-cli" -ForegroundColor White
        Write-Host "2. Run: heroku create your-bot-name" -ForegroundColor White
        Write-Host "3. Set buildpack: heroku buildpacks:set dotnet" -ForegroundColor White
        Write-Host "4. Copy Procfile to root: Copy-Item deployment/Procfile Procfile" -ForegroundColor White
        Write-Host "5. Set environment variables with heroku config:set" -ForegroundColor White
        Write-Host "6. Deploy: git push heroku main" -ForegroundColor White
        
        # Copy Procfile to root
        if (Test-Path "deployment/Procfile") {
            Copy-Item "deployment/Procfile" "Procfile" -Force
            Write-Host "✅ Procfile copied to root" -ForegroundColor Green
        }
        
        # Open Heroku in browser
        Start-Process "https://devcenter.heroku.com/articles/heroku-cli"
    }
    "5" {
        Write-Host "🐳 Local Docker Test" -ForegroundColor Green
        Write-Host "Building Docker image locally..." -ForegroundColor Yellow
        
        # Build the Docker image
        docker build -f deployment/Dockerfile -t insurance-agent-bot .
        
        if ($LASTEXITCODE -eq 0) {
            Write-Host "✅ Docker image built successfully!" -ForegroundColor Green
            Write-Host ""
            Write-Host "To run the container:" -ForegroundColor Cyan
            Write-Host "docker run -p 8080:8080 -e BOT_TOKEN=your_token -e TEST_CHAT_ID=your_chat_id insurance-agent-bot" -ForegroundColor White
        } else {
            Write-Host "❌ Docker build failed" -ForegroundColor Red
        }
    }
    default {
        Write-Host "❌ Invalid option selected" -ForegroundColor Red
        exit 1
    }
}

Write-Host ""
Write-Host "🔐 Don't forget to set these environment variables:" -ForegroundColor Cyan
Write-Host "BOT_TOKEN = Your Telegram bot token" -ForegroundColor Yellow
Write-Host "TEST_CHAT_ID = Your test chat ID" -ForegroundColor Yellow
Write-Host "ASPNETCORE_ENVIRONMENT = Production" -ForegroundColor Yellow
Write-Host ""
Write-Host "✅ Deployment files are in the 'deployment' folder" -ForegroundColor Green
Write-Host "📱 Test your bot by messaging it on Telegram after deployment" -ForegroundColor Green

# Ask if user wants to push to GitHub
Write-Host ""
$push = Read-Host "Push current changes to GitHub? (y/n)"
if ($push -eq "y" -or $push -eq "Y") {
    Write-Host "📤 Pushing to GitHub..." -ForegroundColor Yellow
    git add .
    git commit -m "Organize deployment files - $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
    
    # Check if remote exists
    $remotes = git remote
    if (-not $remotes) {
        Write-Host "⚠️ No Git remote found. Please add your GitHub repository:" -ForegroundColor Yellow
        Write-Host "git remote add origin https://github.com/yourusername/your-repo.git" -ForegroundColor White
    } else {
        git push origin main
        Write-Host "✅ Code pushed to GitHub!" -ForegroundColor Green
    }
}