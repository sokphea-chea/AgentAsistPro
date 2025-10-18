using System.Collections.Generic;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public interface IAppointmentRepository
{
    Task AddAppointmentAsync(Appointment appointment);
    Task<IEnumerable<Appointment>> GetUpcomingAppointmentsAsync(long agentChatId);
    Task<Appointment[]> GetAppointmentsByAgentAsync(long agentChatId);
    Task<IEnumerable<Appointment>> GetAllUpcomingAppointmentsAsync();
}
