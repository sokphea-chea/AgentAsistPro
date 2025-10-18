using InsuranceAgentBot.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuranceAgentBot.HostedServices;

public class ConversationCleanupService : BackgroundService
{
    private readonly ILogger<ConversationCleanupService> _logger;
    private readonly ConversationService _conversationService;

    public ConversationCleanupService(ILogger<ConversationCleanupService> logger, ConversationService conversationService)
    {
        _logger = logger;
        _conversationService = conversationService;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                _conversationService.CleanupExpiredConversations();
                
                // Run cleanup every 10 minutes
                await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during conversation cleanup");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }
}