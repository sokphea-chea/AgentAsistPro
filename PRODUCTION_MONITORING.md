# 🔍 Production Monitoring & Debugging Guide

This guide covers essential monitoring, logging, and debugging strategies for your Insurance Agent Bot in production.

## 📊 Monitoring Strategy

### 1. Application Performance Monitoring (APM)

#### Structured Logging with Serilog
```bash
dotnet add package Serilog.AspNetCore
dotnet add package Serilog.Sinks.File
dotnet add package Serilog.Sinks.Console
dotnet add package Serilog.Sinks.Seq
dotnet add package Serilog.Enrichers.Environment
dotnet add package Serilog.Enrichers.Process
```

#### Enhanced Program.cs with Serilog
```csharp
using Serilog;
using Serilog.Events;

// Configure Serilog before building the host
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Information)
    .MinimumLevel.Override("System.Net.Http", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithEnvironmentName()
    .Enrich.WithMachineName()
    .Enrich.WithProcessId()
    .WriteTo.Console(outputTemplate: 
        "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.File("logs/bot-.log", 
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: 
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}")
    .WriteTo.Seq("http://localhost:5341") // Optional: Seq for log aggregation
    .CreateLogger();

try
{
    Log.Information("Starting Insurance Agent Bot...");
    
    IHost host = Host.CreateDefaultBuilder(args)
        .UseSerilog() // Use Serilog instead of default logging
        .ConfigureServices((hostContext, services) =>
        {
            // Your existing service registrations...
        })
        .Build();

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
```

### 2. Health Checks

#### Add Health Check Packages
```bash
dotnet add package Microsoft.Extensions.Diagnostics.HealthChecks
dotnet add package AspNetCore.HealthChecks.SqlServer
dotnet add package AspNetCore.HealthChecks.Sqlite
```

#### Health Check Service
```csharp
public class BotHealthCheckService : IHealthCheck
{
    private readonly ITelegramBotClient _botClient;
    private readonly IDatabaseConnectionFactory _connectionFactory;
    
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, 
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Check Telegram API connectivity
            var me = await _botClient.GetMeAsync(cancellationToken);
            
            // Check database connectivity
            using var connection = await _connectionFactory.CreateConnectionAsync();
            
            var data = new Dictionary<string, object>
            {
                ["bot_username"] = me.Username,
                ["bot_id"] = me.Id,
                ["database_provider"] = _connectionFactory.ProviderName
            };
            
            return HealthCheckResult.Healthy("Bot is healthy", data);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy($"Bot health check failed: {ex.Message}", ex);
        }
    }
}
```

### 3. Metrics Collection

#### Custom Metrics Service
```csharp
public class MetricsService
{
    private readonly ILogger<MetricsService> _logger;
    private static readonly Dictionary<string, long> _counters = new();
    private static readonly Dictionary<string, List<double>> _timings = new();

    public void IncrementCounter(string metric)
    {
        _counters[metric] = _counters.GetValueOrDefault(metric, 0) + 1;
        _logger.LogInformation("Metric {Metric} incremented to {Value}", metric, _counters[metric]);
    }

    public void RecordTiming(string metric, TimeSpan duration)
    {
        if (!_timings.ContainsKey(metric))
            _timings[metric] = new List<double>();
            
        _timings[metric].Add(duration.TotalMilliseconds);
        _logger.LogInformation("Timing {Metric}: {Duration}ms", metric, duration.TotalMilliseconds);
    }

    public Dictionary<string, object> GetMetrics()
    {
        var metrics = new Dictionary<string, object>();
        
        foreach (var counter in _counters)
        {
            metrics[$"counter_{counter.Key}"] = counter.Value;
        }
        
        foreach (var timing in _timings)
        {
            if (timing.Value.Any())
            {
                metrics[$"timing_{timing.Key}_avg"] = timing.Value.Average();
                metrics[$"timing_{timing.Key}_max"] = timing.Value.Max();
                metrics[$"timing_{timing.Key}_min"] = timing.Value.Min();
            }
        }
        
        return metrics;
    }
}
```

## 🐛 Error Handling & Debugging

### 1. Global Exception Handler

#### Exception Middleware
```csharp
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception occurred. TraceId: {TraceId}", 
                Activity.Current?.Id ?? context.TraceIdentifier);
            
            // Handle the exception gracefully
            await HandleExceptionAsync(context, ex);
        }
    }

    private static async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = exception switch
        {
            NotFoundException => StatusCodes.Status404NotFound,
            ValidationException => StatusCodes.Status400BadRequest,
            UnauthorizedAccessException => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError
        };

        var response = new
        {
            error = new
            {
                message = exception.Message,
                traceId = Activity.Current?.Id ?? context.TraceIdentifier
            }
        };

        await context.Response.WriteAsync(JsonSerializer.Serialize(response));
    }
}
```

### 2. Enhanced UpdateHandler with Error Tracking

```csharp
public class UpdateHandler : IUpdateHandler
{
    private readonly ILogger<UpdateHandler> _logger;
    private readonly MetricsService _metrics;

    public async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var updateType = update.Type.ToString();
        
        try
        {
            _logger.LogInformation("Processing {UpdateType} from user {UserId}", 
                updateType, update.Message?.From?.Id ?? update.CallbackQuery?.From?.Id);

            _metrics.IncrementCounter($"updates_{updateType.ToLower()}");

            var handler = update.Type switch
            {
                UpdateType.Message => BotOnMessageReceived(botClient, update.Message!, cancellationToken),
                UpdateType.CallbackQuery => BotOnCallbackQueryReceived(botClient, update.CallbackQuery!, cancellationToken),
                _ => UnknownUpdateHandlerAsync(botClient, update, cancellationToken)
            };

            await handler;
            _metrics.IncrementCounter("updates_successful");
        }
        catch (Exception ex)
        {
            _metrics.IncrementCounter("updates_failed");
            await HandleErrorAsync(botClient, ex, update, cancellationToken);
        }
        finally
        {
            stopwatch.Stop();
            _metrics.RecordTiming($"update_processing_{updateType.ToLower()}", stopwatch.Elapsed);
        }
    }

    private async Task HandleErrorAsync(ITelegramBotClient botClient, Exception exception, Update update, CancellationToken cancellationToken)
    {
        var errorId = Guid.NewGuid().ToString("N")[..8];
        
        _logger.LogError(exception, "Error {ErrorId} processing update {UpdateType} from user {UserId}: {Message}",
            errorId,
            update.Type,
            update.Message?.From?.Id ?? update.CallbackQuery?.From?.Id,
            exception.Message);

        // Send user-friendly error message
        var chatId = update.Message?.Chat?.Id ?? update.CallbackQuery?.Message?.Chat?.Id;
        if (chatId.HasValue)
        {
            try
            {
                await botClient.SendTextMessageAsync(
                    chatId: chatId.Value,
                    text: $"🚨 Sorry, an error occurred while processing your request.\n\nError ID: `{errorId}`\n\nPlease try again or contact support.",
                    parseMode: ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            catch (Exception sendEx)
            {
                _logger.LogError(sendEx, "Failed to send error message to user {ChatId}", chatId);
            }
        }
    }
}
```

### 3. Database Operation Monitoring

```csharp
public abstract class BaseRepository
{
    protected readonly ILogger _logger;
    protected readonly MetricsService _metrics;

    protected async Task<T> ExecuteWithLogging<T>(string operation, Func<Task<T>> func)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            _logger.LogDebug("Starting {Operation}", operation);
            var result = await func();
            _metrics.IncrementCounter($"db_operations_successful");
            _logger.LogDebug("Completed {Operation} in {Duration}ms", operation, stopwatch.ElapsedMilliseconds);
            return result;
        }
        catch (Exception ex)
        {
            _metrics.IncrementCounter($"db_operations_failed");
            _logger.LogError(ex, "Failed {Operation} after {Duration}ms: {Error}", 
                operation, stopwatch.ElapsedMilliseconds, ex.Message);
            throw;
        }
        finally
        {
            stopwatch.Stop();
            _metrics.RecordTiming($"db_operation_{operation.ToLower()}", stopwatch.Elapsed);
        }
    }
}
```

## 📈 Monitoring Dashboard

### 1. Health Check Endpoint

```csharp
// In Program.cs
services.AddHealthChecks()
    .AddCheck<BotHealthCheckService>("bot")
    .AddSqlServer(connectionString, name: "database")
    .AddCheck("memory", () => 
    {
        var allocated = GC.GetTotalMemory(false);
        var data = new Dictionary<string, object>
        {
            ["allocated_bytes"] = allocated,
            ["allocated_mb"] = allocated / 1024 / 1024
        };
        
        var status = allocated > 100 * 1024 * 1024 ? HealthStatus.Degraded : HealthStatus.Healthy;
        return HealthCheckResult.Healthy("Memory usage is normal", data);
    });

// Add endpoint
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = UIResponseWriter.WriteHealthCheckUIResponse
});
```

### 2. Metrics Endpoint

```csharp
app.MapGet("/metrics", (MetricsService metrics) =>
{
    return Results.Ok(new
    {
        timestamp = DateTime.UtcNow,
        metrics = metrics.GetMetrics(),
        system = new
        {
            memory_usage = GC.GetTotalMemory(false),
            processor_count = Environment.ProcessorCount,
            uptime = Environment.TickCount64
        }
    });
});
```

## 🔧 Production Configuration

### 1. Enhanced appsettings.Production.json

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": {
        "Microsoft": "Warning",
        "System": "Warning",
        "Microsoft.Hosting.Lifetime": "Information"
      }
    },
    "WriteTo": [
      {
        "Name": "Console",
        "Args": {
          "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}"
        }
      },
      {
        "Name": "File",
        "Args": {
          "path": "logs/bot-.log",
          "rollingInterval": "Day",
          "retainedFileCountLimit": 30,
          "outputTemplate": "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"
        }
      }
    ]
  },
  "Monitoring": {
    "EnableMetrics": true,
    "EnableHealthChecks": true,
    "MetricsRetentionDays": 7
  },
  "ErrorHandling": {
    "NotifyAdminOnError": true,
    "AdminChatId": "YOUR_ADMIN_CHAT_ID",
    "SendErrorDetailsToUser": false
  }
}
```

### 2. Docker Compose with Monitoring Stack

```yaml
version: '3.8'
services:
  insurance-bot:
    build: .
    environment:
      - ASPNETCORE_ENVIRONMENT=Production
    ports:
      - "5000:80"
    volumes:
      - ./logs:/app/logs
    depends_on:
      - seq
      - prometheus

  seq:
    image: datalust/seq:latest
    environment:
      - ACCEPT_EULA=Y
    ports:
      - "5341:80"
    volumes:
      - seq-data:/data

  prometheus:
    image: prom/prometheus:latest
    ports:
      - "9090:9090"
    volumes:
      - ./prometheus.yml:/etc/prometheus/prometheus.yml

  grafana:
    image: grafana/grafana:latest
    ports:
      - "3000:3000"
    environment:
      - GF_SECURITY_ADMIN_PASSWORD=admin
    volumes:
      - grafana-data:/var/lib/grafana

volumes:
  seq-data:
  grafana-data:
```

## 🚨 Alerting Strategy

### 1. Admin Notification Service

```csharp
public class AdminNotificationService
{
    private readonly ITelegramBotClient _botClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AdminNotificationService> _logger;

    public async Task NotifyAdminAsync(string level, string message, Exception exception = null)
    {
        try
        {
            var adminChatId = _configuration.GetValue<long>("ErrorHandling:AdminChatId");
            if (adminChatId == 0) return;

            var icon = level switch
            {
                "Critical" => "🚨",
                "Error" => "❌",
                "Warning" => "⚠️",
                _ => "ℹ️"
            };

            var text = $"{icon} *{level}*\n\n" +
                      $"📍 *Message:* {message}\n" +
                      $"🕐 *Time:* {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC\n";

            if (exception != null)
            {
                text += $"🐛 *Exception:* `{exception.GetType().Name}`\n" +
                       $"💬 *Details:* {exception.Message}\n";
            }

            await _botClient.SendTextMessageAsync(
                chatId: adminChatId,
                text: text,
                parseMode: ParseMode.Markdown);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send admin notification");
        }
    }
}
```

### 2. Background Monitoring Service

```csharp
public class MonitoringBackgroundService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<MonitoringBackgroundService> _logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var metrics = scope.ServiceProvider.GetRequiredService<MetricsService>();
                var adminNotification = scope.ServiceProvider.GetRequiredService<AdminNotificationService>();

                var currentMetrics = metrics.GetMetrics();
                
                // Check for concerning metrics
                if (currentMetrics.ContainsKey("counter_updates_failed"))
                {
                    var failedCount = (long)currentMetrics["counter_updates_failed"];
                    var successCount = (long)currentMetrics.GetValueOrDefault("counter_updates_successful", 0);
                    var errorRate = (double)failedCount / (failedCount + successCount);

                    if (errorRate > 0.1) // More than 10% error rate
                    {
                        await adminNotification.NotifyAdminAsync("Warning", 
                            $"High error rate detected: {errorRate:P1} ({failedCount} failures out of {failedCount + successCount} total requests)");
                    }
                }

                // Check memory usage
                var memoryUsage = GC.GetTotalMemory(false);
                if (memoryUsage > 500 * 1024 * 1024) // More than 500MB
                {
                    await adminNotification.NotifyAdminAsync("Warning", 
                        $"High memory usage: {memoryUsage / 1024 / 1024} MB");
                }

                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in monitoring background service");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }
}
```

## 📋 Debugging Checklist

### Pre-Deployment
- [ ] All secrets moved to environment variables
- [ ] Structured logging configured
- [ ] Health checks implemented
- [ ] Error handling tested
- [ ] Admin notifications configured
- [ ] Metrics collection enabled

### Post-Deployment Monitoring
- [ ] Bot responds to /start command
- [ ] Health endpoint returns 200
- [ ] Logs are being written
- [ ] Database connections successful
- [ ] No memory leaks detected
- [ ] Error rates within acceptable limits

### Incident Response
1. **Check health endpoint** (`/health`)
2. **Review recent logs** (last 30 minutes)
3. **Check metrics endpoint** (`/metrics`)
4. **Verify bot token and permissions**
5. **Test database connectivity**
6. **Check external service dependencies**

## 🔍 Log Analysis Queries

### Common Serilog Queries (if using Seq)

```sql
-- Find all errors in the last hour
@Level = 'Error' and @Timestamp > Now() - 1h

-- Bot command usage patterns
@MessageTemplate like '%Received%command%' | group by Command | select count(*)

-- Database operation performance
@MessageTemplate like '%database%' | where Duration > 1000

-- User activity analysis
@MessageTemplate like '%user%' | group by UserId | select count(*)
```

This comprehensive monitoring strategy will give you full visibility into your bot's performance and help you quickly identify and resolve issues in production!