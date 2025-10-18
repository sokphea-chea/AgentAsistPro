using Microsoft.Extensions.Diagnostics.HealthChecks;
using Telegram.Bot;
using System.Net.NetworkInformation;

namespace InsuranceAgentBot.Services;

public class BotHealthCheckService : IHealthCheck
{
    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<BotHealthCheckService> _logger;

    public BotHealthCheckService(ITelegramBotClient botClient, ILogger<BotHealthCheckService> logger)
    {
        _botClient = botClient;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Check if we can reach Telegram API
            var botInfo = await _botClient.GetMeAsync(cancellationToken);
            
            // Check internet connectivity
            var ping = new Ping();
            var pingReply = await ping.SendPingAsync("8.8.8.8", 5000);
            
            var data = new Dictionary<string, object>
            {
                ["bot_username"] = botInfo.Username ?? "unknown",
                ["bot_id"] = botInfo.Id,
                ["can_join_groups"] = botInfo.CanJoinGroups,
                ["can_read_all_group_messages"] = botInfo.CanReadAllGroupMessages,
                ["supports_inline_queries"] = botInfo.SupportsInlineQueries,
                ["internet_connectivity"] = pingReply.Status.ToString()
            };

            if (pingReply.Status != IPStatus.Success)
            {
                _logger.LogWarning("Internet connectivity check failed: {Status}", pingReply.Status);
                return HealthCheckResult.Degraded("Internet connectivity issues detected", data: data);
            }

            _logger.LogInformation("Health check passed - Bot: {Username}, ID: {Id}", botInfo.Username, botInfo.Id);
            return HealthCheckResult.Healthy("Bot is operational", data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Health check failed");
            return HealthCheckResult.Unhealthy("Health check failed", ex);
        }
    }
}