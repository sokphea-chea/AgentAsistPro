using InsuranceAgentBot.Models;
using InsuranceAgentBot.Repositories;

namespace InsuranceAgentBot.Services;

public class PerformanceTrackingService
{
    private readonly ILeadRepository _leadRepository;
    private readonly IAppointmentRepository _appointmentRepository;
    private readonly IFollowUpRepository _followUpRepository;
    private readonly IMemberRepository _memberRepository;

    public PerformanceTrackingService(
        ILeadRepository leadRepository,
        IAppointmentRepository appointmentRepository,
        IFollowUpRepository followUpRepository,
        IMemberRepository memberRepository)
    {
        _leadRepository = leadRepository;
        _appointmentRepository = appointmentRepository;
        _followUpRepository = followUpRepository;
        _memberRepository = memberRepository;
    }

    public async Task<AgentPerformanceReport> GetPerformanceReportAsync(long agentChatId, TimeRange timeRange)
    {
        var (startDate, endDate) = GetDateRange(timeRange);
        
        var leads = await _leadRepository.GetLeadsByAgentAsync(agentChatId);
        var appointments = await _appointmentRepository.GetAppointmentsByAgentAsync(agentChatId);
        var followUps = await _followUpRepository.GetFollowUpsByAgentAsync(agentChatId);

        // Filter by date range
        var leadsInRange = leads.Where(l => l.CreatedDate >= startDate && l.CreatedDate <= endDate).ToArray();
        var appointmentsInRange = appointments.Where(a => a.CreatedDate >= startDate && a.CreatedDate <= endDate).ToArray();
        var followUpsInRange = followUps.Where(f => f.CreatedDate >= startDate && f.CreatedDate <= endDate).ToArray();

        var completedFollowUps = followUps.Where(f => f.IsCompleted && f.CreatedDate >= startDate && f.CreatedDate <= endDate).ToArray();
        var overdueFollowUps = followUps.Where(f => !f.IsCompleted && f.ScheduledDate < DateTime.UtcNow).ToArray();

        return new AgentPerformanceReport
        {
            AgentChatId = agentChatId,
            TimeRange = timeRange,
            StartDate = startDate,
            EndDate = endDate,
            NewLeads = leadsInRange.Length,
            AppointmentsScheduled = appointmentsInRange.Length,
            FollowUpsCreated = followUpsInRange.Length,
            FollowUpsCompleted = completedFollowUps.Length,
            FollowUpsOverdue = overdueFollowUps.Length,
            QuotesGenerated = GetQuoteCount(agentChatId, startDate, endDate), // This would need to be tracked separately
            ConversionRate = CalculateConversionRate(leadsInRange, appointmentsInRange),
            FollowUpCompletionRate = CalculateFollowUpCompletionRate(followUpsInRange, completedFollowUps),
            AverageResponseTime = CalculateAverageResponseTime(agentChatId, startDate, endDate), // Mock for now
            TopPerformingDays = GetTopPerformingDays(leadsInRange, appointmentsInRange),
            Recommendations = GenerateRecommendations(leadsInRange, followUps, overdueFollowUps)
        };
    }

    private (DateTime startDate, DateTime endDate) GetDateRange(TimeRange timeRange)
    {
        var now = DateTime.UtcNow;
        var today = now.Date;

        return timeRange switch
        {
            TimeRange.Today => (today, today.AddDays(1).AddSeconds(-1)),
            TimeRange.Yesterday => (today.AddDays(-1), today.AddSeconds(-1)),
            TimeRange.ThisWeek => (today.AddDays(-(int)today.DayOfWeek), today.AddDays(1).AddSeconds(-1)),
            TimeRange.LastWeek => (today.AddDays(-(int)today.DayOfWeek - 7), today.AddDays(-(int)today.DayOfWeek).AddSeconds(-1)),
            TimeRange.ThisMonth => (new DateTime(today.Year, today.Month, 1), today.AddDays(1).AddSeconds(-1)),
            TimeRange.LastMonth => GetLastMonthRange(today),
            TimeRange.Last30Days => (today.AddDays(-30), today.AddDays(1).AddSeconds(-1)),
            TimeRange.Last7Days => (today.AddDays(-7), today.AddDays(1).AddSeconds(-1)),
            _ => (today, today.AddDays(1).AddSeconds(-1))
        };
    }

    private (DateTime, DateTime) GetLastMonthRange(DateTime today)
    {
        var firstDayThisMonth = new DateTime(today.Year, today.Month, 1);
        var firstDayLastMonth = firstDayThisMonth.AddMonths(-1);
        return (firstDayLastMonth, firstDayThisMonth.AddSeconds(-1));
    }

    private int GetQuoteCount(long agentChatId, DateTime startDate, DateTime endDate)
    {
        // In a real implementation, you would track quotes in the database
        // For now, we'll return a mock value
        return new Random().Next(1, 15);
    }

    private double CalculateConversionRate(Lead[] leads, Appointment[] appointments)
    {
        if (leads.Length == 0) return 0;
        
        // Simple conversion rate: appointments / leads
        return Math.Round((double)appointments.Length / leads.Length * 100, 2);
    }

    private double CalculateFollowUpCompletionRate(FollowUp[] created, FollowUp[] completed)
    {
        if (created.Length == 0) return 0;
        
        return Math.Round((double)completed.Length / created.Length * 100, 2);
    }

    private TimeSpan CalculateAverageResponseTime(long agentChatId, DateTime startDate, DateTime endDate)
    {
        // Mock implementation - in reality, you'd track response times
        return TimeSpan.FromMinutes(new Random().Next(5, 30));
    }

    private string[] GetTopPerformingDays(Lead[] leads, Appointment[] appointments)
    {
        var dayPerformance = new Dictionary<string, int>();
        
        foreach (var lead in leads)
        {
            var dayName = lead.CreatedDate.DayOfWeek.ToString();
            dayPerformance[dayName] = dayPerformance.GetValueOrDefault(dayName, 0) + 1;
        }
        
        foreach (var appointment in appointments)
        {
            var dayName = appointment.CreatedDate.DayOfWeek.ToString();
            dayPerformance[dayName] = dayPerformance.GetValueOrDefault(dayName, 0) + 1;
        }
        
        return dayPerformance
            .OrderByDescending(kv => kv.Value)
            .Take(3)
            .Select(kv => kv.Key)
            .ToArray();
    }

    private string[] GenerateRecommendations(Lead[] leads, FollowUp[] allFollowUps, FollowUp[] overdueFollowUps)
    {
        var recommendations = new List<string>();
        
        if (overdueFollowUps.Length > 0)
        {
            recommendations.Add($"📌 You have {overdueFollowUps.Length} overdue follow-ups. Consider completing them soon.");
        }
        
        if (leads.Length == 0)
        {
            recommendations.Add("🎯 Consider more lead generation activities to boost your pipeline.");
        }
        else if (leads.Length > 10)
        {
            recommendations.Add("🔥 Great lead generation! Make sure to follow up promptly with all new leads.");
        }
        
        var completionRate = CalculateFollowUpCompletionRate(allFollowUps, allFollowUps.Where(f => f.IsCompleted).ToArray());
        if (completionRate < 70)
        {
            recommendations.Add("⏰ Your follow-up completion rate could be improved. Try setting more specific reminder times.");
        }
        
        if (recommendations.Count == 0)
        {
            recommendations.Add("✨ Great work! Keep maintaining your current performance levels.");
        }
        
        return recommendations.ToArray();
    }

    public async Task<string> GetQuickStatsAsync(long agentChatId)
    {
        var todayReport = await GetPerformanceReportAsync(agentChatId, TimeRange.Today);
        var weekReport = await GetPerformanceReportAsync(agentChatId, TimeRange.ThisWeek);
        
        return $"📊 **Quick Stats**\n\n" +
               $"**Today:** {todayReport.NewLeads} leads, {todayReport.AppointmentsScheduled} appointments\n" +
               $"**This Week:** {weekReport.NewLeads} leads, {weekReport.AppointmentsScheduled} appointments, {weekReport.FollowUpsCompleted} follow-ups completed\n" +
               $"**Overdue Follow-ups:** {todayReport.FollowUpsOverdue}";
    }
}

public class AgentPerformanceReport
{
    public long AgentChatId { get; set; }
    public TimeRange TimeRange { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int NewLeads { get; set; }
    public int AppointmentsScheduled { get; set; }
    public int QuotesGenerated { get; set; }
    public int FollowUpsCreated { get; set; }
    public int FollowUpsCompleted { get; set; }
    public int FollowUpsOverdue { get; set; }
    public double ConversionRate { get; set; }
    public double FollowUpCompletionRate { get; set; }
    public TimeSpan AverageResponseTime { get; set; }
    public string[] TopPerformingDays { get; set; } = Array.Empty<string>();
    public string[] Recommendations { get; set; } = Array.Empty<string>();
}

public enum TimeRange
{
    Today,
    Yesterday,
    Last7Days,
    ThisWeek,
    LastWeek,
    Last30Days,
    ThisMonth,
    LastMonth
}