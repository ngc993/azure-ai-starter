using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AI.Enterprise.VoiceApi;

internal static class VoiceTelemetry
{
    public const string Name = "AI.Enterprise.VoiceApi.Realtime";
    public static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);
    public static readonly Counter<long> Sessions = Meter.CreateCounter<long>("voice.realtime.sessions");
    public static readonly Histogram<double> SessionDuration = Meter.CreateHistogram<double>("voice.realtime.session.duration", "s");
}
