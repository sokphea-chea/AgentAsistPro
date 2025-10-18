using System.Diagnostics;
using System.Runtime;

namespace InsuranceAgentBot.Services;

public class MetricsService
{
    private readonly ILogger<MetricsService> _logger;
    private static readonly Dictionary<string, long> _counters = new();
    private static readonly Dictionary<string, double> _gauges = new();
    private static readonly Dictionary<string, TimeSpan> _timers = new();
    private static readonly object _lock = new();

    public MetricsService(ILogger<MetricsService> logger)
    {
        _logger = logger;
    }

    public void IncrementCounter(string name, long value = 1, Dictionary<string, string>? tags = null)
    {
        lock (_lock)
        {
            var key = BuildKey(name, tags);
            _counters[key] = _counters.GetValueOrDefault(key, 0) + value;
            
            _logger.LogInformation("Counter {Name} incremented by {Value}. Total: {Total}", 
                name, value, _counters[key]);
        }
    }

    public void SetGauge(string name, double value, Dictionary<string, string>? tags = null)
    {
        lock (_lock)
        {
            var key = BuildKey(name, tags);
            _gauges[key] = value;
            
            _logger.LogInformation("Gauge {Name} set to {Value}", name, value);
        }
    }

    public void RecordTimer(string name, TimeSpan duration, Dictionary<string, string>? tags = null)
    {
        lock (_lock)
        {
            var key = BuildKey(name, tags);
            _timers[key] = duration;
            
            _logger.LogInformation("Timer {Name} recorded: {Duration}ms", name, duration.TotalMilliseconds);
        }
    }

    public IDisposable StartTimer(string name, Dictionary<string, string>? tags = null)
    {
        return new TimerScope(name, this, tags);
    }

    public void RecordSystemMetrics()
    {
        try
        {
            var process = Process.GetCurrentProcess();
            
            // Memory metrics
            SetGauge("system.memory.working_set", process.WorkingSet64);
            SetGauge("system.memory.private_memory", process.PrivateMemorySize64);
            SetGauge("system.memory.virtual_memory", process.VirtualMemorySize64);
            SetGauge("system.memory.gc_total", GC.GetTotalMemory(false));

            // CPU metrics
            SetGauge("system.cpu.total_processor_time", process.TotalProcessorTime.TotalMilliseconds);
            SetGauge("system.cpu.user_processor_time", process.UserProcessorTime.TotalMilliseconds);

            // Thread metrics
            SetGauge("system.threads.count", process.Threads.Count);

            // GC metrics
            for (int i = 0; i <= GC.MaxGeneration; i++)
            {
                SetGauge($"system.gc.generation_{i}_collections", GC.CollectionCount(i));
            }

            _logger.LogDebug("System metrics recorded successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record system metrics");
        }
    }

    public Dictionary<string, object> GetAllMetrics()
    {
        lock (_lock)
        {
            var metrics = new Dictionary<string, object>();
            
            foreach (var counter in _counters)
                metrics[$"counter.{counter.Key}"] = counter.Value;
                
            foreach (var gauge in _gauges)
                metrics[$"gauge.{gauge.Key}"] = gauge.Value;
                
            foreach (var timer in _timers)
                metrics[$"timer.{timer.Key}"] = timer.Value.TotalMilliseconds;

            return metrics;
        }
    }

    public long GetCounter(string name, Dictionary<string, string>? tags = null)
    {
        lock (_lock)
        {
            var key = BuildKey(name, tags);
            return _counters.GetValueOrDefault(key, 0);
        }
    }

    public double GetGauge(string name, Dictionary<string, string>? tags = null)
    {
        lock (_lock)
        {
            var key = BuildKey(name, tags);
            return _gauges.GetValueOrDefault(key, 0.0);
        }
    }

    private static string BuildKey(string name, Dictionary<string, string>? tags)
    {
        if (tags == null || tags.Count == 0)
            return name;

        var tagString = string.Join(",", tags.Select(kvp => $"{kvp.Key}={kvp.Value}"));
        return $"{name}[{tagString}]";
    }

    private class TimerScope : IDisposable
    {
        private readonly string _name;
        private readonly MetricsService _service;
        private readonly Dictionary<string, string>? _tags;
        private readonly Stopwatch _stopwatch;

        public TimerScope(string name, MetricsService service, Dictionary<string, string>? tags)
        {
            _name = name;
            _service = service;
            _tags = tags;
            _stopwatch = Stopwatch.StartNew();
        }

        public void Dispose()
        {
            _stopwatch.Stop();
            _service.RecordTimer(_name, _stopwatch.Elapsed, _tags);
        }
    }
}