# Deployment Guide for Insurance Agent Bot

## 🚀 Free Hosting Platforms Comparison

| Platform | Free Tier | Pros | Cons |
|----------|-----------|------|------|
| **Railway** | $5/month credit | Easy setup, good performance | Credit-based |
| **Render** | 512MB RAM | Simple, reliable | Sleeps after 15min |
| **Fly.io** | 2,340 hours/month | Always-on, global | Complex setup |
| **Heroku** | 550-1000 hours | Established platform | Limited hours |

## 📋 Step-by-Step Deployment

### Option 1: Railway (Recommended)

1. **Prepare Repository**
   ```bash
   git add .
   git commit -m "Prepare for deployment"
   git push origin main
   ```

2. **Deploy to Railway**
   - Go to [railway.app](https://railway.app)
   - Sign up/login with GitHub
   - Click "Deploy from GitHub repo"
   - Select your repository
   - Railway will auto-detect the Dockerfile

3. **Set Environment Variables**
   ```
   BOT_TOKEN = your_telegram_bot_token
   TEST_CHAT_ID = your_chat_id
   ASPNETCORE_ENVIRONMENT = Production
   ```

4. **Deploy**
   - Railway will automatically build and deploy
   - Your bot will be live in ~3-5 minutes

### Option 2: Render

1. **Connect Repository**
   - Go to [render.com](https://render.com)
   - Click "New Web Service"
   - Connect your GitHub repository

2. **Configure Service**
   - Environment: Docker
   - Plan: Free
   - Auto-deploy: Yes

3. **Set Environment Variables**
   - Add the same variables as Railway

4. **Deploy**
   - Render will build and deploy automatically

### Option 3: Fly.io

1. **Install Fly CLI**
   ```bash
   # Windows (PowerShell)
   iwr https://fly.io/install.ps1 -useb | iex
   
   # Login
   flyctl auth login
   ```

2. **Initialize and Deploy**
   ```bash
   # In your project directory
   flyctl launch
   
   # Set secrets
   flyctl secrets set BOT_TOKEN=your_token
   flyctl secrets set TEST_CHAT_ID=your_chat_id
   
   # Deploy
   flyctl deploy
   ```

## 🔧 Configuration for Production

### Update Program.cs for Webhook (Optional)
If you want to use webhooks instead of polling:

```csharp
// Add webhook support
if (builder.Environment.IsProduction())
{
    builder.Services.Configure<BotConfiguration>(options =>
    {
        options.UseWebhook = true;
        options.WebhookUrl = "https://your-app-url.com/bot/webhook";
    });
}
```

### Environment Variables Setup

**Essential Variables:**
```bash
BOT_TOKEN=8399949044:AAFP1g11-JrKlQW2sGJAQ3FWNKJ2qW-3USo
TEST_CHAT_ID=1074298543
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://*:$PORT
```

**Optional Variables:**
```bash
SALESFORCE_CLIENT_ID=your_client_id
SALESFORCE_CLIENT_SECRET=your_client_secret
SALESFORCE_USERNAME=your_username
SALESFORCE_PASSWORD=your_password
SALESFORCE_SECURITY_TOKEN=your_token
```

## 📊 Monitoring and Logs

### Check Application Health
```bash
# Railway
railway logs

# Render
# Check logs in Render dashboard

# Fly.io
flyctl logs

# Heroku
heroku logs --tail
```

### Common Issues and Solutions

1. **Bot not responding**
   - Check BOT_TOKEN is correct
   - Verify bot is added to @BotFather
   - Check logs for errors

2. **Memory issues**
   - Optimize data storage
   - Clear old conversation data
   - Use database instead of JSON files

3. **Timeout issues**
   - Increase timeout settings
   - Use webhook instead of polling
   - Optimize API calls

## 🔒 Security Best Practices

1. **Never commit secrets to Git**
   ```bash
   # Add to .gitignore
   appsettings.Production.json
   .env
   secrets.json
   ```

2. **Use environment variables**
   - All sensitive data in environment variables
   - Different configs for dev/prod

3. **Regular updates**
   ```bash
   # Update dependencies
   dotnet list package --outdated
   dotnet update
   ```

## 📈 Scaling Options

### Free Tier Limits
- **Railway**: $5 credit (2-4 weeks runtime)
- **Render**: Sleeps after 15 minutes
- **Fly.io**: 2,340 hours/month (always-on)

### Upgrade Considerations
- **Railway Pro**: $5/month for always-on
- **Render Standard**: $7/month for no sleep
- **Fly.io**: Pay-as-you-go scaling

## 🎯 Performance Optimization

1. **Reduce memory usage**
   ```csharp
   // Configure JSON serialization
   services.Configure<JsonOptions>(options =>
   {
       options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
   });
   ```

2. **Optimize background services**
   ```csharp
   // Increase intervals for free hosting
   await Task.Delay(TimeSpan.FromMinutes(15), cancellationToken);
   ```

3. **Use efficient data storage**
   - Consider SQLite for persistence
   - Implement data cleanup routines

Your bot is now ready for free hosting! 🚀