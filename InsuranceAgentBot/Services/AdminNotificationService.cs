using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace InsuranceAgentBot.Services;

public class AdminNotificationService
{
    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<AdminNotificationService> _logger;
    private readonly List<long> _adminChatIds;

    public AdminNotificationService(
        ITelegramBotClient botClient, 
        ILogger<AdminNotificationService> logger,
        IConfiguration configuration)
    {
        _botClient = botClient;
        _logger = logger;
        
        // Get admin chat IDs from configuration
        var adminChatIdsConfig = configuration.GetSection("AdminChatIds").Get<string[]>() ?? Array.Empty<string>();
        _adminChatIds = adminChatIdsConfig.Select(id => long.TryParse(id, out var chatId) ? chatId : 0)
                                         .Where(id => id != 0)
                                         .ToList();
    }

    public async Task NotifyAdminsAsync(string message, NotificationLevel level = NotificationLevel.Info)
    {
        if (_adminChatIds.Count == 0)
        {
            _logger.LogWarning("No admin chat IDs configured for notifications");
            return;
        }

        var emoji = level switch
        {
            NotificationLevel.Critical => "🚨",
            NotificationLevel.Error => "❌",
            NotificationLevel.Warning => "⚠️",
            NotificationLevel.Info => "ℹ️",
            _ => "📢"
        };

        var formattedMessage = $"{emoji} *{level.ToString().ToUpper()}*\n\n{message}\n\n🕐 {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC";

        foreach (var adminChatId in _adminChatIds)
        {
            try
            {
                await _botClient.SendTextMessageAsync(
                    adminChatId,
                    formattedMessage,
                    parseMode: ParseMode.Markdown);

                _logger.LogInformation("Notification sent to admin {AdminChatId}: {Level}", adminChatId, level);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send notification to admin {AdminChatId}", adminChatId);
            }
        }
    }

    public async Task NotifyErrorAsync(Exception exception, string? context = null)
    {
        var message = $"*Exception Occurred*\n\n";
        
        if (!string.IsNullOrEmpty(context))
            message += $"**Context:** {context}\n\n";
            
        message += $"**Type:** `{exception.GetType().Name}`\n";
        message += $"**Message:** {exception.Message}\n";
        
        if (exception.StackTrace != null)
        {
            var stackTrace = exception.StackTrace.Length > 1000 
                ? exception.StackTrace.Substring(0, 1000) + "..."
                : exception.StackTrace;
            message += $"**Stack Trace:**\n```\n{stackTrace}\n```";
        }

        await NotifyAdminsAsync(message, NotificationLevel.Error);
    }

    public async Task NotifySystemMetricsAsync(Dictionary<string, object> metrics)
    {
        try
        {
            var message = "*System Metrics Report*\n\n";
            
            // Memory metrics
            if (metrics.TryGetValue("gauge.system.memory.working_set", out var workingSet))
                message += $"**Memory (Working Set):** {FormatBytes((double)workingSet)}\n";
                
            if (metrics.TryGetValue("gauge.system.memory.gc_total", out var gcMemory))
                message += $"**Memory (GC Total):** {FormatBytes((double)gcMemory)}\n";

            // Thread count
            if (metrics.TryGetValue("gauge.system.threads.count", out var threadCount))
                message += $"**Active Threads:** {threadCount}\n";

            // Bot-specific metrics
            var botMetrics = metrics.Where(m => m.Key.StartsWith("counter.bot.")).ToList();
            if (botMetrics.Any())
            {
                message += "\n**Bot Activity:**\n";
                foreach (var metric in botMetrics)
                {
                    var metricName = metric.Key.Replace("counter.bot.", "").Replace("_", " ");
                    message += $"• {metricName}: {metric.Value}\n";
                }
            }

            await NotifyAdminsAsync(message, NotificationLevel.Info);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send system metrics notification");
        }
    }

    private static string FormatBytes(double bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int counter = 0;
        decimal number = (decimal)bytes;
        
        while (Math.Round(number / 1024) >= 1)
        {
            number /= 1024;
            counter++;
        }
        
        return $"{number:n1} {suffixes[counter]}";
    }
}

public enum NotificationLevel
{
    Info,
    Warning,
    Error,
    Critical
}