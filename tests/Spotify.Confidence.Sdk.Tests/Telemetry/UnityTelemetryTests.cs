using UnityOpenFeature.Core;
using UnityOpenFeature.Telemetry;
using Xunit;

namespace Spotify.Confidence.Sdk.Tests.Telemetry;

public class UnityTelemetryTests
{
    [Fact]
    public void TakeSnapshot_UsesCanonicalJsonValues()
    {
        var telemetry = new UnityOpenFeature.Telemetry.Telemetry(Platform.Unity, "1.2.3");
        telemetry.TrackResolveLatency(123, RequestStatus.Success);
        telemetry.TrackEvaluation(EvaluationReason.Error, EvaluationErrorCode.TypeMismatch);

        var snapshot = telemetry.TakeSnapshot();

        Assert.NotNull(snapshot);
        var payload = snapshot.ToMonitoringPayload();
        Assert.Equal("PLATFORM_UNITY", payload["platform"]);
        var libraries = Assert.IsType<List<Dictionary<string, object>>>(payload["libraryTraces"]);
        var library = Assert.Single(libraries);
        Assert.Equal("LIBRARY_OPEN_FEATURE", library["library"]);
        Assert.Equal("1.2.3", library["libraryVersion"]);

        var traces = Assert.IsType<List<Dictionary<string, object>>>(library["traces"]);
        var request = Assert.IsType<Dictionary<string, object>>(traces[0]["requestTrace"]);
        Assert.Equal("STATUS_SUCCESS", request["status"]);
        var evaluation = Assert.IsType<Dictionary<string, object>>(traces[1]["evaluationTrace"]);
        Assert.Equal("EVALUATION_REASON_ERROR", evaluation["reason"]);
        Assert.Equal("EVALUATION_ERROR_CODE_TYPE_MISMATCH", evaluation["errorCode"]);
    }

    [Theory]
    [InlineData(Reason.RESOLVE_REASON_MATCH, ErrorCode.None, (int)EvaluationReason.TargetingMatch, (int)EvaluationErrorCode.Unspecified)]
    [InlineData(Reason.RESOLVE_REASON_NO_SEGMENT_MATCH, ErrorCode.None, (int)EvaluationReason.Default, (int)EvaluationErrorCode.Unspecified)]
    [InlineData(Reason.RESOLVE_REASON_STALE, ErrorCode.None, (int)EvaluationReason.Stale, (int)EvaluationErrorCode.Unspecified)]
    [InlineData(Reason.RESOLVE_REASON_FLAG_ARCHIVED, ErrorCode.None, (int)EvaluationReason.Disabled, (int)EvaluationErrorCode.Unspecified)]
    [InlineData(Reason.RESOLVE_REASON_TARGETING_KEY_ERROR, ErrorCode.None, (int)EvaluationReason.Error, (int)EvaluationErrorCode.TargetingKeyMissing)]
    [InlineData(Reason.ERROR, ErrorCode.TypeMismatch, (int)EvaluationReason.Error, (int)EvaluationErrorCode.TypeMismatch)]
    public void MapEvaluationResult_UsesStructuredResult(
        Reason reason,
        ErrorCode errorCode,
        int expectedReason,
        int expectedErrorCode)
    {
        var result = UnityOpenFeature.Telemetry.Telemetry.MapEvaluationResult(reason, errorCode);

        Assert.Equal((EvaluationReason)expectedReason, result.reason);
        Assert.Equal((EvaluationErrorCode)expectedErrorCode, result.errorCode);
    }

    [Fact]
    public void Track_InvokesOnFullBeforeTraceThatCrossesByteCap()
    {
        var probe = new UnityOpenFeature.Telemetry.Telemetry(Platform.Unity, "1.2.3");
        probe.TrackResolveLatency(10, RequestStatus.Success);
        var size = System.Text.Encoding.UTF8.GetByteCount(
            Newtonsoft.Json.JsonConvert.SerializeObject(probe.TakeSnapshot()!.Traces[0]));

        UnityOpenFeature.Telemetry.Telemetry telemetry = null!;
        TelemetrySnapshot? flushed = null;
        telemetry = new UnityOpenFeature.Telemetry.Telemetry(Platform.Unity, "1.2.3", maxBufferBytes: size * 2);
        telemetry.OnFull = () => flushed = telemetry.TakeSnapshot();

        telemetry.TrackResolveLatency(10, RequestStatus.Success);
        telemetry.TrackResolveLatency(10, RequestStatus.Success);
        Assert.Null(flushed);

        telemetry.TrackResolveLatency(10, RequestStatus.Success);
        Assert.Equal(2, flushed!.TraceCount);
        Assert.Equal(1, telemetry.TakeSnapshot()!.TraceCount);
    }

    [Fact]
    public void Track_WhenOverCapWithoutFlush_DropsOldest()
    {
        var telemetry = new UnityOpenFeature.Telemetry.Telemetry(Platform.Unity, "1.2.3", maxBufferBytes: 1);
        telemetry.TrackResolveLatency(10, RequestStatus.Success);
        telemetry.TrackResolveLatency(10, RequestStatus.Error);

        var snapshot = telemetry.TakeSnapshot();

        var trace = Assert.Single(snapshot!.Traces);
        var request = Assert.IsType<Dictionary<string, object>>(trace["requestTrace"]);
        Assert.Equal("STATUS_ERROR", request["status"]);
    }
}
