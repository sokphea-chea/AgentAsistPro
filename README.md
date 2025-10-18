# 🏢 Insurance Agent Bot

A comprehensive Telegram bot designed specifically for insurance agents to manage leads, clients, appointments, claims, and daily operations. Built with .NET 8 and featuring both JSON and SQL database support for seamless development and production deployment.

![.NET](https://img.shields.io/badge/.NET-8.0-purple)
![Telegram Bot API](https://img.shields.io/badge/Telegram-Bot%20API-blue)
![License](https://img.shields.io/badge/license-MIT-green)

## 🌟 Features

### 📋 Lead Management
- **Lead Creation**: Capture new leads with contact information, source tracking, and priority levels
- **Lead Processing**: Step-by-step form handling with skip options for optional fields
- **Lead Status Tracking**: Monitor lead progression from initial contact to conversion
- **Follow-up Management**: Schedule and track follow-up activities
- **Lead Analytics**: Conversion rates, pipeline reports, and performance metrics

### 👥 Client Management
- **Client Profiles**: Comprehensive client information storage
- **Contact Preferences**: Track preferred communication methods
- **Document Management**: Handle client documents and attachments
- **Relationship History**: Complete interaction timeline

### 📅 Appointment Scheduling
- **Meeting Coordination**: Schedule appointments with clients
- **Reminder System**: Automated appointment reminders
- **Calendar Integration**: View upcoming appointments
- **Status Tracking**: Monitor appointment outcomes

### 💼 Claims Processing
- **Claim Submission**: Process new insurance claims
- **Status Updates**: Track claim progress and resolution
- **Document Handling**: Manage claim-related documentation
- **Client Communication**: Keep clients informed of claim status

### 📊 Daily Operations
- **Daily Briefings**: Morning reports with key metrics and tasks
- **Performance Tracking**: Sales analytics and KPIs
- **Knowledge Base**: Quick access to insurance information
- **Quote Generation**: Create and manage insurance quotes

### 🔧 Technical Features
- **Dual Database Support**: JSON for development, SQL for production
- **Modular Architecture**: Clean separation of concerns
- **Logging & Monitoring**: Comprehensive logging system
- **Configuration Management**: Environment-based settings
- **Error Handling**: Robust error management and recovery

## 🚀 Quick Start

### Prerequisites
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Telegram Bot Token (get from [@BotFather](https://t.me/botfather))
- Git

### Installation

1. **Clone the repository**
   ```bash
   git clone https://github.com/yourusername/insurance-agent-bot.git
   cd insurance-agent-bot
   ```

2. **Configure the bot**
   ```bash
   cd InsuranceAgentBot
   ```
   
   Edit `appsettings.json`:
   ```json
   {
     "BotConfiguration": {
       "BotToken": "YOUR_BOT_TOKEN_HERE",
       "TestChatId": YOUR_TELEGRAM_CHAT_ID
     }
   }
   ```

3. **Install dependencies**
   ```bash
   dotnet restore
   ```

4. **Run the application**
   ```bash
   dotnet run
   ```

5. **Start chatting with your bot on Telegram!**

## 📁 Project Structure

```
InsuranceAgentBot/
├── Configuration/           # App configuration classes
│   └── BotConfiguration.cs
├── HostedServices/         # Background services
│   ├── AppointmentReminderService.cs
│   ├── DailyBriefingHostedService.cs
│   └── RenewalReminderService.cs
├── Models/                 # Data models
│   ├── Agent.cs
│   ├── Appointment.cs
│   ├── Claim.cs
│   ├── Client.cs
│   ├── Lead.cs
│   ├── Policy.cs
│   └── Quote.cs
├── Repositories/           # Data access layer
│   ├── Json/              # JSON-based repositories
│   ├── Sql/               # SQL-based repositories (ready for production)
│   │   ├── Scripts/       # Database migration scripts
│   │   ├── DatabaseConnectionFactory.cs
│   │   └── DatabaseInitializer.cs
│   └── Interfaces/        # Repository contracts
├── Services/              # Business logic
│   ├── DailyBriefingService.cs
│   ├── DocumentService.cs
│   ├── KnowledgeBaseService.cs
│   ├── QuoteService.cs
│   └── UpdateHandler.cs   # Main bot message handler
├── Workers/               # Background workers
│   └── TelegramBotWorker.cs
└── Program.cs             # Application entry point
```

## 🔧 Configuration

### Environment Settings

The bot supports multiple environments with different configurations:

#### Development (`appsettings.Development.json`)
```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information"
    }
  },
  "DatabaseSettings": {
    "Provider": "json"
  }
}
```

#### Production (`appsettings.json`)
```json
{
  "BotConfiguration": {
    "BotToken": "YOUR_PRODUCTION_BOT_TOKEN",
    "TestChatId": YOUR_CHAT_ID
  },
  "ConnectionStrings": {
    "DefaultConnection": "Server=your-server;Database=InsuranceAgentBot;...",
    "SqliteConnection": "Data Source=AgentBot.db"
  },
  "DatabaseSettings": {
    "Provider": "sqlserver"
  }
}
```

### Database Providers

Choose your data storage:

- **`json`**: File-based storage for development
- **`sqlite`**: SQLite database for lightweight production
- **`sqlserver`**: SQL Server for enterprise deployment

## 💾 Database Migration

### From JSON to SQL

1. **Update configuration**:
   ```json
   "DatabaseSettings": {
     "Provider": "sqlite"
   }
   ```

2. **Database auto-initialization**:
   - Schema creation (`001_schema.sql`)
   - Sample data insertion (`002_seed.sql`)
   - Performance indexes (`003_indexes.sql`)

3. **Data migration** (when needed):
   - Export existing JSON data
   - Import to SQL database
   - Verify data integrity

### Database Schema

The SQL database includes these tables:
- **Clients** - Customer information and preferences
- **Leads** - Potential customers and lead tracking
- **Agents** - Insurance agent profiles
- **Quotes** - Insurance quotes and pricing
- **Appointments** - Scheduled meetings and calls
- **Claims** - Insurance claims processing
- **Policies** - Active insurance policies
- **UserConversations** - Chat history and context

## 🤖 Bot Commands

### Main Menu
- `/start` - Initialize bot and show main menu
- `/help` - Display available commands
- `/menu` - Return to main menu

### Lead Management
- **Add New Lead** - Capture new potential client
- **View All Leads** - Browse existing leads
- **Search Leads** - Find specific leads
- **Update Lead Status** - Change lead progression

### Client Operations
- **View Clients** - Browse client database
- **Client Search** - Find specific clients
- **Add Notes** - Update client information

### Appointments
- **Schedule Appointment** - Book new meetings
- **View Appointments** - See upcoming schedule
- **Appointment Reminders** - Manage notifications

### Daily Operations
- **Daily Briefing** - Morning report and tasks
- **Performance Report** - Analytics and metrics
- **Knowledge Base** - Insurance information lookup

## 🔄 Workflow Examples

### Adding a New Lead

1. User selects "Add New Lead"
2. Bot prompts for lead information:
   - Name (required)
   - Phone (optional - can skip)
   - Email (optional - can skip)
   - Source (referral, website, etc.)
   - Priority level
3. Lead is saved and assigned follow-up date
4. Confirmation sent to user

### Processing a Claim

1. User selects "Claims" → "New Claim"
2. Bot collects claim information:
   - Policy number
   - Incident description
   - Date of incident
   - Estimated amount
3. Claim is logged with unique ID
4. Client notification sent
5. Tracking updates provided

## 📈 Analytics & Reporting

### Daily Briefing Includes:
- New leads count
- Appointments scheduled
- Claims processed
- Follow-ups due
- Performance metrics
- Priority tasks

### Performance Metrics:
- Lead conversion rates
- Response time analytics
- Client satisfaction scores
- Revenue tracking
- Activity summaries

## 🛡️ Security Features

- **Token Validation**: Secure bot token management
- **Chat ID Verification**: Restrict access to authorized users
- **Data Encryption**: Sensitive information protection
- **Audit Logging**: Complete activity tracking
- **Error Handling**: Graceful failure recovery

## 🔧 Customization

### Adding New Features

1. **Create Model** (if needed):
   ```csharp
   public class NewFeature
   {
       public string Id { get; set; }
       public string Name { get; set; }
       // ... other properties
   }
   ```

2. **Create Repository Interface**:
   ```csharp
   public interface INewFeatureRepository
   {
       Task<NewFeature> CreateAsync(NewFeature feature);
       // ... other methods
   }
   ```

3. **Implement Repository**:
   ```csharp
   public class JsonNewFeatureRepository : INewFeatureRepository
   {
       // Implementation
   }
   ```

4. **Register in DI Container** (`Program.cs`):
   ```csharp
   services.AddSingleton<INewFeatureRepository, JsonNewFeatureRepository>();
   ```

5. **Add Bot Commands** (`UpdateHandler.cs`):
   ```csharp
   private async Task HandleNewFeatureCommand(ITelegramBotClient botClient, Message message)
   {
       // Command handling logic
   }
   ```

### Custom Keyboards

Create inline keyboards for better UX:

```csharp
var keyboard = new InlineKeyboardMarkup(new[]
{
    new[]
    {
        InlineKeyboardButton.WithCallbackData("Option 1", "callback_1"),
        InlineKeyboardButton.WithCallbackData("Option 2", "callback_2")
    }
});
```

## 🧪 Testing

### Unit Tests
```bash
dotnet test
```

### Integration Tests
```bash
dotnet test --filter Category=Integration
```

### Manual Testing
1. Start the bot
2. Send `/start` command
3. Test each menu option
4. Verify data persistence
5. Check error handling

## 📦 Deployment

### Local Development
```bash
dotnet run --environment Development
```

### Production Deployment

#### Docker (Recommended)
```dockerfile
FROM mcr.microsoft.com/dotnet/runtime:8.0
COPY bin/Release/net8.0/publish/ /app/
WORKDIR /app
ENTRYPOINT ["dotnet", "InsuranceAgentBot.dll"]
```

#### Azure App Service
1. Publish to Azure
2. Configure connection strings
3. Set environment variables
4. Enable logging

#### Windows Service
```bash
dotnet publish -c Release
sc create "InsuranceAgentBot" binPath="path\to\InsuranceAgentBot.exe"
sc start "InsuranceAgentBot"
```

## 🚨 Troubleshooting

### Common Issues

**Bot Not Responding**
- Verify bot token in configuration
- Check internet connectivity
- Review logs for errors

**Database Connection Failed**
- Validate connection string
- Ensure database server is accessible
- Check credentials and permissions

**Messages Not Sending**
- Verify chat ID configuration
- Check Telegram API limits
- Review bot permissions

### Debug Mode
Enable detailed logging:
```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Debug",
      "InsuranceAgentBot": "Debug"
    }
  }
}
```

## 🤝 Contributing

1. Fork the repository
2. Create a feature branch
3. Make your changes
4. Add tests for new functionality
5. Submit a pull request

### Development Guidelines
- Follow C# coding conventions
- Write descriptive commit messages
- Include unit tests for new features
- Update documentation as needed

## 📄 License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

## 👥 Support

- **Issues**: [GitHub Issues](https://github.com/yourusername/insurance-agent-bot/issues)
- **Discussions**: [GitHub Discussions](https://github.com/yourusername/insurance-agent-bot/discussions)
- **Documentation**: [Wiki](https://github.com/yourusername/insurance-agent-bot/wiki)

## 🗺️ Roadmap

### Upcoming Features
- [ ] Multi-language support
- [ ] Advanced analytics dashboard
- [ ] Mobile app integration
- [ ] Voice message processing
- [ ] AI-powered lead scoring
- [ ] Calendar integration (Google/Outlook)
- [ ] Email automation
- [ ] SMS notifications
- [ ] Document OCR processing
- [ ] Reporting exports (PDF/Excel)

### Version History
- **v1.0** - Initial release with core features
- **v1.1** - Added SQL database support
- **v1.2** - Enhanced lead management
- **Current** - Production-ready with full feature set

## 🎯 Use Cases

### Insurance Agencies
- Lead qualification and tracking
- Client relationship management
- Appointment scheduling
- Claims processing assistance

### Independent Agents
- Personal productivity tool
- Client communication hub
- Performance tracking
- Business analytics

### Call Centers
- Lead distribution
- Follow-up management
- Quality assurance
- Training tool

## 📞 Contact

**Project Maintainer**: BEN  
**Email**: cheasokphea9@example.com  
**LinkedIn**: [SOKPHEA CHEA(BEN)](https://www.linkedin.com/in/sokpheachea)  
**GitHub**: [@sokphea-chea](https://github.com/sokphea-chea)

---

⭐ **Star this repository** if you find it helpful!

Made with ❤️ for insurance professionals everywhere.