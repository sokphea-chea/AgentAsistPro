using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public class MockAppointmentRepository : IAppointmentRepository
{
    private readonly List<Appointment> _appointments = new();

    public Task AddAppointmentAsync(Appointment appointment)
    {
        _appointments.Add(appointment);
        return Task.CompletedTask;
    }

    public Task<IEnumerable<Appointment>> GetUpcomingAppointmentsAsync(long agentChatId)
    {
        return Task.FromResult(_appointments.Where(a => a.AgentChatId == agentChatId && a.AppointmentDate > DateTime.Now).AsEnumerable());
    }

    public Task<Appointment[]> GetAppointmentsByAgentAsync(long agentChatId)
    {
        return Task.FromResult(_appointments.Where(a => a.AgentChatId == agentChatId).ToArray());
    }

    public Task<IEnumerable<Appointment>> GetAllUpcomingAppointmentsAsync()
    {
        return Task.FromResult(_appointments.Where(a => a.AppointmentDate > DateTime.Now).AsEnumerable());
    }
}
