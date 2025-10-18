# Deployment Files Organization
deployment/
├── Dockerfile              # Docker configuration for containerization
├── .dockerignore           # Files to exclude from Docker build
├── railway.toml            # Railway deployment configuration
├── render.yaml             # Render deployment configuration  
├── Procfile                # Heroku process file
├── deploy.ps1              # PowerShell deployment script
├── fly.toml                # Fly.io configuration (generated)
├── environment-vars.txt    # Environment variables template
└── README.md               # Deployment instructions

## Quick Deployment Commands

### Railway
```bash
# Copy config and deploy
cp deployment/railway.toml railway.toml
# Then deploy via Railway dashboard
```

### Render
```bash
# Copy config and deploy
cp deployment/render.yaml render.yaml
# Then deploy via Render dashboard
```

### Fly.io
```bash
# Copy Dockerfile and deploy
cp deployment/Dockerfile Dockerfile
flyctl launch
```

### Heroku
```bash
# Copy Procfile and deploy
cp deployment/Procfile Procfile
heroku create your-app-name
git push heroku main
```

### Local Docker Test
```bash
# Build and test locally
docker build -f deployment/Dockerfile -t insurance-agent-bot .
docker run -p 8080:8080 -e BOT_TOKEN=your_token insurance-agent-bot
```