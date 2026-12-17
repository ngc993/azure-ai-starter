using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AI.Enterprise.Tests;

[CollectionDefinition("Tool telemetry", DisableParallelization = true)]
public sealed class ToolTelemetryCollection;

[Collection("Tool telemetry")]
public sealed class ToolTelemetryTests
{
    [Fact]
    public async Task TracesAndMetricsHaveConsistentDimensionsWithoutPrivateContent()
    {
        using var probe = new TelemetryProbe();
        using var fixture = new ToolExecutionFixture();
        var result = await fixture.ExecuteAsync("search_web", """{"query":"private-query-marker"}""", "personal", "voice",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
        var trace = Assert.Single(probe.Traces);
        Assert.Equal("search_web", trace.Tags["tool.name"]);
        Assert.Equal("foundry", trace.Tags["tool.provider"]);
        Assert.Equal("personal", trace.Tags["tool.mode"]);
        Assert.Equal("voice", trace.Tags["tool.channel"]);
        Assert.Equal("success", trace.Tags["tool.outcome"]);
        var invocation = Assert.Single(probe.Measurements, measurement => measurement.Name == "tool.invocations");
        var duration = Assert.Single(probe.Measurements, measurement => measurement.Name == "tool.execution.duration");
        Assert.Equal(1, invocation.Value);
        Assert.True(duration.Value >= 0);
        foreach (var measurement in new[] { invocation, duration })
            foreach (var tag in trace.Tags)
                Assert.Equal(tag.Value, measurement.Tags[tag.Key]);
        var allValues = probe.Traces.SelectMany(item => item.Tags.Values)
            .Concat(probe.Measurements.SelectMany(item => item.Tags.Values)).Select(value => value?.ToString() ?? "");
        Assert.All(allValues, value =>
        {
            Assert.DoesNotContain("private-query-marker", value);
            Assert.DoesNotContain("private-result-marker", value);
            Assert.DoesNotContain("fixture-access-token", value);
        });
    }

    [Fact]
    public async Task TimeoutsAndAuthorizationFailuresAreDistinctErrors()
    {
        using var probe = new TelemetryProbe();
        using var fixture = new ToolExecutionFixture(new Dictionary<string, string?> { ["Tools:Timeouts:get_utc_time"] = "1" });
        fixture.Http.BlockCall = true;
        var timeout = await fixture.ExecuteAsync(cancellationToken: TestContext.Current.CancellationToken);
        var denied = await fixture.ExecuteAsync("search_web", mode: "work", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("timeout", timeout.Outcome);
        Assert.Equal("authorization_failure", denied.Outcome);
        Assert.Equal(2, probe.Measurements.Count(item => item.Name == "tool.invocations"));
        Assert.Equal(2, probe.Measurements.Count(item => item.Name == "tool.execution.duration"));
        Assert.Equal(2, probe.Measurements.Count(item => item.Name == "tool.errors"));
        Assert.Equal("timeout", Assert.Single(probe.Measurements, item => item.Name == "tool.timeouts").Tags["tool.outcome"]);
        Assert.Equal("authorization_failure",
            Assert.Single(probe.Measurements, item => item.Name == "tool.authorization_failures").Tags["tool.outcome"]);
        Assert.All(probe.Traces, trace => Assert.Equal(ActivityStatusCode.Error, trace.Status));
    }

    [Fact]
    public async Task CancellationIsNotReportedAsAnErrorOrTimeout()
    {
        using var probe = new TelemetryProbe();
        using var fixture = new ToolExecutionFixture();
        fixture.Http.BlockCall = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var execution = fixture.ExecuteAsync(cancellationToken: cancellation.Token);
        await fixture.Http.CallStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => execution);
        Assert.Equal("cancelled", Assert.Single(probe.Traces).Tags["tool.outcome"]);
        Assert.DoesNotContain(probe.Measurements, measurement => measurement.Name is "tool.errors" or "tool.timeouts");
    }

    [Fact]
    public async Task UntrustedToolAndContextValuesCannotCreateMetricDimensions()
    {
        using var probe = new TelemetryProbe();
        using var fixture = new ToolExecutionFixture();
        await fixture.ExecuteAsync("private-tool-name", mode: "private-mode-name", channel: "private-channel-name",
            cancellationToken: TestContext.Current.CancellationToken);
        var trace = Assert.Single(probe.Traces);
        foreach (var key in new[] { "tool.name", "tool.provider", "tool.mode", "tool.channel" })
            Assert.Equal("unknown", trace.Tags[key]);
    }

    private sealed record Observation(string Name, double Value, Dictionary<string, object?> Tags);
    private sealed record Trace(ActivityStatusCode Status, Dictionary<string, object?> Tags);

    private sealed class TelemetryProbe : IDisposable
    {
        private readonly ActivityListener activities;
        private readonly MeterListener meter;
        public ConcurrentQueue<Observation> Measurements { get; } = new();
        public ConcurrentQueue<Trace> Traces { get; } = new();

        public TelemetryProbe()
        {
            activities = new()
            {
                ShouldListenTo = source => source.Name == "AI.Enterprise.Toolbox",
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity => Traces.Enqueue(new(activity.Status, activity.TagObjects.ToDictionary()))
            };
            ActivitySource.AddActivityListener(activities);
            meter = new()
            {
                InstrumentPublished = (instrument, listener) =>
                {
                    if (instrument.Meter.Name == "AI.Enterprise.Toolbox") listener.EnableMeasurementEvents(instrument);
                }
            };
            meter.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
            meter.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Record(instrument.Name, value, tags));
            meter.Start();
        }

        private void Record(string name, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags) =>
            Measurements.Enqueue(new(name, value, tags.ToArray().ToDictionary()));

        public void Dispose()
        {
            meter.Dispose();
            activities.Dispose();
        }
    }
}
