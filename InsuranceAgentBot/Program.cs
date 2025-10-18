using InsuranceAgentBot.Configuration;
using InsuranceAgentBot.Repositories;
using InsuranceAgentBot.Repositories.Sql;
using InsuranceAgentBot.Services;
using InsuranceAgentBot.Services.CRM;
using InsuranceAgentBot.Workers; // Updated using for Workers
using InsuranceAgentBot.HostedServices;
using Telegram.Bot;
using Serilog;
using Serilog.Events;

// Configure Serilog
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "InsuranceAgentBot")
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.File("logs/bot-.log", 
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

IHost host = Host.CreateDefaultBuilder(args)
    .UseSerilog() // Use Serilog for logging
    .ConfigureServices((hostContext, services) =>
    {
        // 1. Bind the BotConfiguration section from appsettings.json
        services.Configure<BotConfiguration>(
            hostContext.Configuration.GetSection(nameof(BotConfiguration)));

        // 2. Register ITelegramBotClient as a singleton
        services.AddHttpClient("telegram_bot_client")
                .AddTypedClient<ITelegramBotClient>((httpClient, sp) =>
                {
                    var botConfig = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BotConfiguration>>().Value;
                    TelegramBotClientOptions options = new(botConfig.BotToken);
                    return new TelegramBotClient(options, httpClient);
                });

        // 3. Register monitoring and metrics services
        services.AddSingleton<MetricsService>();
        services.AddSingleton<AdminNotificationService>();
        services.AddSingleton<BotHealthCheckService>();
        services.AddSingleton<ActionDeduplicationService>();
        
        // 4. Add health checks
        services.AddHealthChecks()
                .AddCheck<BotHealthCheckService>("bot_health");

        // 5. Register database services (ready for future SQL use)
        services.AddSingleton<IDatabaseConnectionFactory, DatabaseConnectionFactory>();
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();

        // 6. Register repository services - Currently using JSON/Mock for development
        // When ready for SQL, change DatabaseSettings:Provider to "sqlite" in appsettings.json
        var databaseProvider = hostContext.Configuration.GetValue<string>("DatabaseSettings:Provider", "json").ToLower();
        
        if (databaseProvider == "sql" || databaseProvider == "sqlite" || databaseProvider == "sqlserver")
        {
            // SQL Repository registrations (ready for future use)
            // TODO: Implement SQL repositories when ready
            throw new NotImplementedException("SQL repositories are prepared but not yet implemented. Use 'json' provider for now.");
        }
        else
        {
            // JSON/Mock repositories for current development
            services.AddSingleton<IClientRepository, MockClientRepository>();
            services.AddSingleton<IClaimRepository, MockClaimRepository>();
            services.AddSingleton<IAppointmentRepository, MockAppointmentRepository>();
            services.AddSingleton<ILeadRepository, JsonLeadRepository>();
            // Note: JsonAgentRepository temporarily removed due to file corruption issues
            // services.AddSingleton<IAgentRepository, JsonAgentRepository>();
        }

        // 7. Register other repositories and services
        services.AddSingleton<IMemberRepository, JsonMemberRepository>();
        services.AddSingleton<IFollowUpRepository, JsonFollowUpRepository>();
        services.AddSingleton<KnowledgeBaseService>();

        services.AddScoped<QuoteService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<DailyBriefingService>();
        services.AddScoped<OcrService>();
        services.AddScoped<PerformanceTrackingService>();
        services.AddScoped<EnhancedKnowledgeBaseService>();
        
        // UI/UX Services
        services.AddSingleton<ConversationService>();
        
        // CRM Services
        services.AddScoped<MockCrmService>();
        services.AddScoped<SalesforceCrmService>();
        services.AddScoped<HubSpotCrmService>();
        services.AddScoped<CrmManagerService>();
        
        services.AddScoped<UpdateHandler>();
        
        // Background services
        services.AddHostedService<TelegramBotWorker>();
        services.AddHostedService<RenewalReminderService>();
        services.AddHostedService<AppointmentReminderService>();
        services.AddHostedService<DailyBriefingHostedService>();
        services.AddHostedService<ConversationCleanupService>();
        services.AddHostedService<FollowUpReminderService>();
        services.AddHostedService<MonitoringHostedService>(); // Add monitoring service
    })
    .Build();

// Initialize database only when using SQL provider
using (var scope = host.Services.CreateScope())
{
    var databaseProvider = host.Services.GetRequiredService<IConfiguration>().GetValue<string>("DatabaseSettings:Provider", "json").ToLower();
    if (databaseProvider == "sql" || databaseProvider == "sqlite" || databaseProvider == "sqlserver")
    {
        var databaseInitializer = scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>();
        await databaseInitializer.InitializeAsync();
        Log.Information("Database initialized for provider: {Provider}", databaseProvider);
    }
    else
    {
        Log.Information("Using {Provider} data provider - no database initialization needed", databaseProvider);
    }
}

try
{
    Log.Information("Starting Insurance Agent Bot...");
    await host.RunAsync();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
