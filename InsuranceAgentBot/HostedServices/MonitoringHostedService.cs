using InsuranceAgentBot.Services;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceAgentBot.HostedServices;

public class MonitoringHostedService : BackgroundService
{
    private readonly ILogger<MonitoringHostedService> _logger;
    private readonly IServiceProvider _serviceProvider;
    private readonly Timer _metricsTimer;
    private readonly Timer _healthCheckTimer;

    public MonitoringHostedService(
        ILogger<MonitoringHostedService> logger,
        IServiceProvider serviceProvider)
    {
        _logger = logger;
        _serviceProvider = serviceProvider;
        
        // Record system metrics every 5 minutes
        _metricsTimer = new Timer(RecordSystemMetrics, null, TimeSpan.Zero, TimeSpan.FromMinutes(5));
        
        // Perform health checks every 2 minutes
        _healthCheckTimer = new Timer(PerformHealthCheck, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Monitoring service started");
        
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
                
                // Send periodic metrics report to admins (every 10 minutes)
                using var scope = _serviceProvider.CreateScope();
                var metricsService = scope.ServiceProvider.GetRequiredService<MetricsService>();
                var adminNotificationService = scope.ServiceProvider.GetRequiredService<AdminNotificationService>();
                
                var metrics = metricsService.GetAllMetrics();
                await adminNotificationService.NotifySystemMetricsAsync(metrics);
                
                _logger.LogInformation("Periodic metrics report sent to admins");
            }
            catch (OperationCanceledException)
            {
                // Expected when cancellation is requested
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in monitoring service execution");
            }
        }
        
        _logger.LogInformation("Monitoring service stopped");
    }

    private async void RecordSystemMetrics(object? state)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var metricsService = scope.ServiceProvider.GetRequiredService<MetricsService>();
            
            metricsService.RecordSystemMetrics();
            _logger.LogDebug("System metrics recorded");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error recording system metrics");
        }
    }

    private async void PerformHealthCheck(object? state)
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var healthCheckService = scope.ServiceProvider.GetRequiredService<BotHealthCheckService>();
            var adminNotificationService = scope.ServiceProvider.GetRequiredService<AdminNotificationService>();
            
            var result = await healthCheckService.CheckHealthAsync(new Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext());
            
            if (result.Status == Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Unhealthy)
            {
                await adminNotificationService.NotifyAdminsAsync(
                    $"Health check failed: {result.Description}\n\nException: {result.Exception?.Message}",
                    NotificationLevel.Critical);
            }
            else if (result.Status == Microsoft.Extensions.Diagnostics.HealthChecks.HealthStatus.Degraded)
            {
                await adminNotificationService.NotifyAdminsAsync(
                    $"Health check degraded: {result.Description}",
                    NotificationLevel.Warning);
            }
            
            _logger.LogDebug("Health check completed: {Status}", result.Status);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error performing health check");
        }
    }

    public override void Dispose()
    {
        _metricsTimer?.Dispose();
        _healthCheckTimer?.Dispose();
        base.Dispose();
    }
}