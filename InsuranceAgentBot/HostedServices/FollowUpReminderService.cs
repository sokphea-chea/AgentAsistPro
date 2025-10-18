using InsuranceAgentBot.Repositories;
using InsuranceAgentBot.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;

namespace InsuranceAgentBot.HostedServices;

public class FollowUpReminderService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<FollowUpReminderService> _logger;
    private readonly BotConfiguration _botConfig;

    public FollowUpReminderService(IServiceProvider serviceProvider, ILogger<FollowUpReminderService> logger, IOptions<BotConfiguration> botConfig)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
        _botConfig = botConfig.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckAndSendFollowUpReminders();
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken); // Check every hour
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while checking follow-up reminders");
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); // Wait 5 minutes before retrying
            }
        }
    }

    private async Task CheckAndSendFollowUpReminders()
    {
        using var scope = _serviceProvider.CreateScope();
        var followUpRepository = scope.ServiceProvider.GetRequiredService<IFollowUpRepository>();
        var botClient = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();

        var dueFollowUps = await followUpRepository.GetFollowUpsDueAsync(DateTime.UtcNow);

        foreach (var followUp in dueFollowUps)
        {
            try
            {
                long targetChatId = followUp.AgentChatId;
                
                // Use test chat ID for mock data (entries with chat ID 0)
                if (followUp.AgentChatId == 0 && _botConfig.TestChatId > 0)
                {
                    targetChatId = _botConfig.TestChatId;
                    _logger.LogDebug("Using test chat ID {TestChatId} for follow-up ID {FollowUpId} (mock data)", _botConfig.TestChatId, followUp.Id);
                }
                else if (followUp.AgentChatId <= 0)
                {
                    _logger.LogDebug("Skipping follow-up ID {FollowUpId} - invalid chat ID {AgentChatId} and no test chat ID configured", followUp.Id, followUp.AgentChatId);
                    continue;
                }

                var message = followUp.Type switch
                {
                    Models.FollowUpType.Lead => $"🔔 **Follow-up Reminder: Contact Lead**\n\n" +
                                              $"👤 **Lead:** {followUp.LeadName}\n" +
                                              $"📅 **Scheduled:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                                              $"📝 **Notes:** {followUp.Notes}\n" +
                                              $"💡 **Context:** {followUp.OriginalContext}",
                    
                    Models.FollowUpType.Quote => $"🔔 **Quote Follow-up Reminder**\n\n" +
                                               $"� **Client:** {followUp.LeadName}\n" +
                                               $"📅 **Scheduled:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                                               $"📝 **Notes:** {followUp.Notes}\n" +
                                               $"💰 **Quote Details:** {followUp.OriginalContext}",
                    
                    Models.FollowUpType.Policy => $"🔔 **Policy Follow-up Reminder**\n\n" +
                                                $"👤 **Client:** {followUp.LeadName}\n" +
                                                $"📅 **Scheduled:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                                                $"📝 **Notes:** {followUp.Notes}\n" +
                                                $"📄 **Policy Details:** {followUp.OriginalContext}",
                    
                    _ => $"🔔 **Follow-up Reminder**\n\n" +
                         $"📋 **Task:** {followUp.LeadName}\n" +
                         $"📅 **Scheduled:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                         $"📝 **Notes:** {followUp.Notes}"
                };

                // Create inline keyboard for user-friendly actions
                var inlineKeyboard = new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("✅ Mark Complete", $"followup_complete_{followUp.Id}"),
                        InlineKeyboardButton.WithCallbackData("📅 Reschedule", $"followup_reschedule_{followUp.Id}")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👥 View All Follow-ups", "followup_viewall")
                    }
                });

                await botClient.SendTextMessageAsync(
                    chatId: targetChatId, 
                    text: message,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    replyMarkup: inlineKeyboard
                );
                _logger.LogInformation("Sent follow-up reminder for ID {FollowUpId} to chat {ChatId}", followUp.Id, targetChatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send follow-up reminder for ID {FollowUpId}", followUp.Id);
            }
        }
    }
}