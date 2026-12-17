using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AI.Enterprise.Toolbox;

internal static class ToolTelemetry
{
    public const string Name = "AI.Enterprise.Toolbox";
    public static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    public static readonly Counter<long> Invocations = Meter.CreateCounter<long>("tool.invocations");
    public static readonly Histogram<double> Duration = Meter.CreateHistogram<double>("tool.execution.duration", "s");
    public static readonly Counter<long> Errors = Meter.CreateCounter<long>("tool.errors");
    public static readonly Counter<long> Timeouts = Meter.CreateCounter<long>("tool.timeouts");
    public static readonly Counter<long> AuthorizationFailures = Meter.CreateCounter<long>("tool.authorization_failures");
}
