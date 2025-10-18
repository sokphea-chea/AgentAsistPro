using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;

namespace InsuranceAgentBot.Workers; // Namespace remains the same, but file moves

using Services;

public class TelegramBotWorker : BackgroundService
{
    private readonly ILogger<TelegramBotWorker> _logger;
    private readonly ITelegramBotClient _botClient;
    private readonly IServiceProvider _serviceProvider;

    public TelegramBotWorker(ILogger<TelegramBotWorker> logger, ITelegramBotClient botClient, IServiceProvider serviceProvider)
    {
        _logger = logger;
        _botClient = botClient;
        _serviceProvider = serviceProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var me = await _botClient.GetMeAsync(stoppingToken);
        _logger.LogInformation("Bot '{BotUsername}' started.", me.Username);

        // Configure the receiver options
        var receiverOptions = new ReceiverOptions
        {
            // Explicitly allow message and callback query updates
            AllowedUpdates = new[]
            {
                Telegram.Bot.Types.Enums.UpdateType.Message,
                Telegram.Bot.Types.Enums.UpdateType.CallbackQuery
            }
        };

        // Start receiving updates from Telegram
        _botClient.StartReceiving(
            updateHandler: HandleUpdateAsync,
            pollingErrorHandler: HandlePollingErrorAsync,
            receiverOptions: receiverOptions,
            cancellationToken: stoppingToken
        );

        // Keep the worker running
        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
    }

    private async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        // Create a new scope for each update to correctly resolve scoped services.
        await using var scope = _serviceProvider.CreateAsyncScope();
        var updateHandler = scope.ServiceProvider.GetRequiredService<UpdateHandler>();
        await updateHandler.HandleUpdateAsync(botClient, update, cancellationToken);
    }

    private async Task HandlePollingErrorAsync(ITelegramBotClient botClient, Exception exception, CancellationToken cancellationToken)
    {
        // Create a new scope for each error to correctly resolve scoped services.
        await using var scope = _serviceProvider.CreateAsyncScope();
        var updateHandler = scope.ServiceProvider.GetRequiredService<UpdateHandler>();
        await updateHandler.HandlePollingErrorAsync(botClient, exception, cancellationToken);
    }
}
