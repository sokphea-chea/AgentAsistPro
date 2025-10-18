using System;
using System.Threading;
using System.Threading.Tasks;
using InsuranceAgentBot.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using InsuranceAgentBot.Repositories;
using Telegram.Bot;

namespace InsuranceAgentBot.HostedServices;

public class DailyBriefingHostedService : IHostedService, IDisposable
{
    private readonly ILogger<DailyBriefingHostedService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private Timer? _timer;

    public DailyBriefingHostedService(ILogger<DailyBriefingHostedService> logger, IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Daily Briefing Hosted Service is starting.");

        // Run once a day at 8:00 AM
        var now = DateTime.Now;
        var eightAm = new DateTime(now.Year, now.Month, now.Day, 8, 0, 0);
        if (now > eightAm)
        {
            eightAm = eightAm.AddDays(1);
        }
        var initialDelay = eightAm - now;

        _timer = new Timer(DoWork, null, initialDelay, TimeSpan.FromDays(1));

        return Task.CompletedTask;
    }

    private async void DoWork(object? state)
    {
        _logger.LogInformation("Daily Briefing Hosted Service is working.");

        using var scope = _serviceProvider.CreateScope();
        var briefingService = scope.ServiceProvider.GetRequiredService<DailyBriefingService>();
        var botClient = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();
        var memberRepository = scope.ServiceProvider.GetRequiredService<IMemberRepository>();

        // Get all registered members
        var members = await memberRepository.GetAllMembersAsync();
        
        foreach (var member in members)
        {
            try
            {
                var message = await briefingService.GetBriefingMessageAsync(member.ChatId);
                await botClient.SendTextMessageAsync(member.ChatId, message);
                
                _logger.LogInformation("Daily briefing sent to member {MemberName} (ChatId: {ChatId})", member.Name, member.ChatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send daily briefing to member {MemberName} (ChatId: {ChatId})", member.Name, member.ChatId);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Daily Briefing Hosted Service is stopping.");

        _timer?.Change(Timeout.Infinite, 0);

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }
}
