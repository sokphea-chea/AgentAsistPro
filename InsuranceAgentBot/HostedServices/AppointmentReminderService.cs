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

public class AppointmentReminderService : IHostedService, IDisposable
{
    private readonly ILogger<AppointmentReminderService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private Timer? _timer;

    public AppointmentReminderService(ILogger<AppointmentReminderService> logger, IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Appointment Reminder Service is starting.");

        _timer = new Timer(DoWork, null, TimeSpan.Zero, TimeSpan.FromMinutes(1));

        return Task.CompletedTask;
    }

    private async void DoWork(object? state)
    {
        _logger.LogInformation("Appointment Reminder Service is working.");

        using var scope = _serviceProvider.CreateScope();
        var appointmentRepository = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
        var botClient = scope.ServiceProvider.GetRequiredService<ITelegramBotClient>();

        var upcomingAppointments = await appointmentRepository.GetAllUpcomingAppointmentsAsync();

        foreach (var appointment in upcomingAppointments)
        {
            if (appointment.AppointmentDate > DateTime.Now && appointment.AppointmentDate <= DateTime.Now.AddMinutes(5))
            {
                var message = "Appointment Reminder:\n\n" +
                             "Client: " + appointment.ClientName + "\n" +
                             "Time: " + appointment.AppointmentDate.ToString("hh:mm") + "\n" +
                             "Notes: " + appointment.Notes;

                // Hardcoded chat ID for now
                await botClient.SendTextMessageAsync(123456789, message);
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Appointment Reminder Service is stopping.");

        _timer?.Change(Timeout.Infinite, 0);

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }
}
