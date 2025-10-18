using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InsuranceAgentBot.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;

namespace InsuranceAgentBot.HostedServices;

public class RenewalReminderService : IHostedService, IDisposable
{
    private readonly ILogger<RenewalReminderService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private Timer? _timer;

    public RenewalReminderService(ILogger<RenewalReminderService> logger, IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Renewal Reminder Service is starting.");

        _timer = new Timer(DoWork, null, TimeSpan.Zero, TimeSpan.FromDays(1));

        return Task.CompletedTask;
    }

    private async void DoWork(object? state)
    {
        _logger.LogInformation("Renewal Reminder Service is working.");

        using var scope = _serviceProvider.CreateScope();
        var clientRepository = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var botClient = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();

        var clients = await clientRepository.GetAllClientsAsync();
        var policiesToRenew = clients
            .SelectMany(c => c.Policies, (client, policy) => new { client, policy })
            .Where(x => x.policy.RenewalDate > DateTime.Now && x.policy.RenewalDate <= DateTime.Now.AddDays(7))
            .ToList();

        if (policiesToRenew.Any())
        {
            var message = "You have policies renewing next week:\n";
            foreach (var item in policiesToRenew)
            {
                message += $"- {item.client.Name} ({item.policy.PolicyNumber})\n";
            }

            // Hardcoded chat ID for now
            await botClient.SendTextMessageAsync(123456789, message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Renewal Reminder Service is stopping.");

        _timer?.Change(Timeout.Infinite, 0);

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }
}
