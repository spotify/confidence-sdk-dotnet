using System.Text;
using System.Text.Json;
using Spotify.Confidence.Sdk.Telemetry;
using Xunit;

namespace Spotify.Confidence.Sdk.Tests.Telemetry;

public class TelemetryTests
{
    private static int TraceBytes()
    {
        var probe = new Sdk.Telemetry.Telemetry(Platform.DotNet);
        probe.TrackResolveLatency(10, RequestStatus.Success);
        var trace = ((List<Dictionary<string, object>>)probe.TakeSnapshot()!["libraryTraces"])[0]["traces"];
        return Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(((List<Dictionary<string, object>>)trace)[0]));
    }

    private static List<Dictionary<string, object>> Traces(Dictionary<string, object> snapshot) =>
        (List<Dictionary<string, object>>)((List<Dictionary<string, object>>)snapshot["libraryTraces"])[0]["traces"];

    [Fact]
    public void TakeSnapshot_WhenEmpty_ReturnsNullAndDrains()
    {
        var telemetry = new Sdk.Telemetry.Telemetry(Platform.DotNet);
        Assert.Null(telemetry.TakeSnapshot());

        telemetry.TrackEvaluation(EvaluationReason.TargetingMatch, EvaluationErrorCode.Unspecified);
        Assert.NotNull(telemetry.TakeSnapshot());
        Assert.Null(telemetry.TakeSnapshot());
    }

    [Fact]
    public void TakeSnapshot_UsesMonitoringJsonShape()
    {
        var telemetry = new Sdk.Telemetry.Telemetry(Platform.DotNet) { CurrentLibrary = Library.OpenFeature };
        telemetry.TrackResolveLatency(42, RequestStatus.Timeout);
        telemetry.TrackEvaluation(EvaluationReason.Error, EvaluationErrorCode.FlagNotFound);

        var json = JsonSerializer.Serialize(telemetry.TakeSnapshot());

        Assert.Equal(
            "{\"libraryTraces\":[{\"library\":2,\"libraryVersion\":\"" + typeof(ConfidenceClient).Assembly.GetName().Version +
            "\",\"traces\":[{\"id\":1,\"requestTrace\":{\"millisecondDuration\":42,\"status\":3}}," +
            "{\"id\":3,\"evaluationTrace\":{\"reason\":8,\"errorCode\":2}}]}],\"platform\":12}",
            json);
    }

    [Fact]
    public void Track_InvokesOnFullBeforeTraceThatCrossesCap()
    {
        var size = TraceBytes();
        Sdk.Telemetry.Telemetry telemetry = null!;
        Dictionary<string, object>? flushed = null;
        telemetry = new Sdk.Telemetry.Telemetry(Platform.DotNet, maxBufferBytes: size * 3)
        {
            OnFull = () => flushed = telemetry.TakeSnapshot()
        };

        for (int i = 0; i < 3; i++)
        {
            telemetry.TrackResolveLatency(10, RequestStatus.Success);
        }
        Assert.Null(flushed);

        telemetry.TrackResolveLatency(10, RequestStatus.Success);
        Assert.Equal(3, Traces(flushed!).Count);
        Assert.Single(Traces(telemetry.TakeSnapshot()!));
    }

    [Fact]
    public void Track_WhenFlushDoesNotDrain_DropsOldest()
    {
        var size = TraceBytes();
        var telemetry = new Sdk.Telemetry.Telemetry(Platform.DotNet, maxBufferBytes: size * 2);

        telemetry.TrackResolveLatency(10, RequestStatus.Success);
        telemetry.TrackResolveLatency(10, RequestStatus.Error);
        telemetry.TrackResolveLatency(10, RequestStatus.Timeout);

        var statuses = Traces(telemetry.TakeSnapshot()!)
            .Select(t => ((Dictionary<string, object>)t["requestTrace"])["status"])
            .ToList();
        Assert.Equal(new object[] { (int)RequestStatus.Error, (int)RequestStatus.Timeout }, statuses);
    }

    [Fact]
    public void ThreadSafety_ConcurrentWrites_KeepAllTracesUnderCap()
    {
        var telemetry = new Sdk.Telemetry.Telemetry(Platform.DotNet);
        Parallel.For(0, 200, _ =>
        {
            telemetry.TrackEvaluation(EvaluationReason.TargetingMatch, EvaluationErrorCode.Unspecified);
            telemetry.TrackResolveLatency(10, RequestStatus.Success);
        });

        Assert.Equal(400, Traces(telemetry.TakeSnapshot()!).Count);
    }

    [Fact]
    public void CurrentLibrary_DefaultsToConfidence()
    {
        var telemetry = new Sdk.Telemetry.Telemetry(Platform.DotNet);
        Assert.Equal(Library.Confidence, telemetry.CurrentLibrary);
    }
}
