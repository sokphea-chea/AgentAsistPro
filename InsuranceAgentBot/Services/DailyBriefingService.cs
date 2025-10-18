using System.Linq;
using System.Threading.Tasks;
using InsuranceAgentBot.Repositories;
using Telegram.Bot;

namespace InsuranceAgentBot.Services;

public class DailyBriefingService
{
    private readonly IAppointmentRepository _appointmentRepository;
    private readonly IClientRepository _clientRepository;

    public DailyBriefingService(IAppointmentRepository appointmentRepository, IClientRepository clientRepository)
    {
        _appointmentRepository = appointmentRepository;
        _clientRepository = clientRepository;
    }

    public async Task<string> GetBriefingMessageAsync(long agentChatId)
    {
        var upcomingAppointments = await _appointmentRepository.GetUpcomingAppointmentsAsync(agentChatId);
        var clients = await _clientRepository.GetAllClientsAsync(agentChatId);

        var renewals = clients
            .SelectMany(c => c.Policies)
            .Count(p => p.RenewalDate > System.DateTime.Now && p.RenewalDate <= System.DateTime.Now.AddDays(7));

        var message = "Good morning!\n\nToday you have:\n";
        message += $"- {upcomingAppointments.Count()} appointments\n";
        message += $"- {renewals} policy renewals to follow up on\n";

        // Placeholder for new claims
        message += "- 0 new claims filed\n";

        message += "\nHave a great day!";

        return message;
    }
}
