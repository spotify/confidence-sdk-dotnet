using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Spotify.Confidence.Sdk.Telemetry;

/// <summary>
/// Buffers telemetry traces in the confidence.telemetry.v1 Monitoring JSON shape.
/// The buffer is capped by the JSON byte size of the traces: when adding a trace would
/// cross the cap, <see cref="OnFull"/> is invoked first so the buffer can be flushed,
/// and if that does not free room the oldest traces are dropped.
/// </summary>
internal sealed class Telemetry
{
    internal const int DefaultMaxBufferBytes = 768 * 1024;
    private static readonly string SdkVersion = GetSdkVersion();
    private readonly object _lock = new();
    private readonly Platform _platform;
    private readonly int _maxBufferBytes;
    private readonly LinkedList<(Dictionary<string, object> Trace, int Size)> _traces = new();
    private int _bufferBytes;
    private volatile Library _currentLibrary = Library.Confidence;

    internal Library CurrentLibrary
    {
        get => _currentLibrary;
        set => _currentLibrary = value;
    }

    /// <summary>Invoked (outside the lock) before a trace that would cross the byte cap is added.</summary>
    internal Action? OnFull { get; set; }

    internal Telemetry(Platform platform, int maxBufferBytes = DefaultMaxBufferBytes)
    {
        _platform = platform;
        _maxBufferBytes = maxBufferBytes;
    }

    // Enums are sent as their proto numbers, which proto3 JSON accepts.
    internal void TrackEvaluation(EvaluationReason reason, EvaluationErrorCode errorCode) =>
        Add(new Dictionary<string, object>
        {
            ["id"] = (int)TraceId.FlagEvaluation,
            ["evaluationTrace"] = new Dictionary<string, object> { ["reason"] = (int)reason, ["errorCode"] = (int)errorCode },
        });

    internal void TrackResolveLatency(ulong durationMs, RequestStatus status) =>
        Add(new Dictionary<string, object>
        {
            ["id"] = (int)TraceId.ResolveLatency,
            ["requestTrace"] = new Dictionary<string, object> { ["millisecondDuration"] = durationMs, ["status"] = (int)status },
        });

    /// <summary>Drains the buffer into a Monitoring JSON object, or null when empty.</summary>
    internal Dictionary<string, object>? TakeSnapshot()
    {
        List<Dictionary<string, object>> traces;
        lock (_lock)
        {
            if (_traces.Count == 0)
            {
                return null;
            }
            traces = _traces.Select(t => t.Trace).ToList();
            _traces.Clear();
            _bufferBytes = 0;
        }

        return new Dictionary<string, object>
        {
            ["libraryTraces"] = new List<Dictionary<string, object>>
            {
                new()
                {
                    ["library"] = (int)_currentLibrary,
                    ["libraryVersion"] = SdkVersion,
                    ["traces"] = traces,
                },
            },
            ["platform"] = (int)_platform,
        };
    }

    private void Add(Dictionary<string, object> trace)
    {
        var size = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(trace));
        bool full;
        lock (_lock)
        {
            full = _traces.Count > 0 && _bufferBytes + size > _maxBufferBytes;
        }
        if (full)
        {
            OnFull?.Invoke();
        }

        lock (_lock)
        {
            while (_traces.Count > 0 && _bufferBytes + size > _maxBufferBytes)
            {
                _bufferBytes -= _traces.First!.Value.Size;
                _traces.RemoveFirst();
            }
            _traces.AddLast((trace, size));
            _bufferBytes += size;
        }
    }

    internal static (EvaluationReason Reason, EvaluationErrorCode ErrorCode) MapEvaluationReason(
        string? apiReason,
        string? errorMessage)
    {
        if (errorMessage != null)
        {
            // Only match "not found" which is a well-known pattern from our own code.
            // Everything else maps to General — no brittle string parsing.
#if NETSTANDARD2_0
            var isNotFound = errorMessage.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0;
#else
            var isNotFound = errorMessage.Contains("not found", StringComparison.OrdinalIgnoreCase);
#endif
            var errorCode = isNotFound
                ? EvaluationErrorCode.FlagNotFound
                : EvaluationErrorCode.General;
            return (EvaluationReason.Error, errorCode);
        }

        return apiReason switch
        {
            "RESOLVE_REASON_MATCH" => (EvaluationReason.TargetingMatch, EvaluationErrorCode.Unspecified),
            "RESOLVE_REASON_NO_SEGMENT_MATCH" => (EvaluationReason.Default, EvaluationErrorCode.Unspecified),
            "RESOLVE_REASON_NO_TREATMENT_MATCH" => (EvaluationReason.Default, EvaluationErrorCode.Unspecified),
            "RESOLVE_REASON_STALE" => (EvaluationReason.Stale, EvaluationErrorCode.Unspecified),
            "RESOLVE_REASON_FLAG_ARCHIVED" => (EvaluationReason.Disabled, EvaluationErrorCode.Unspecified),
            "RESOLVE_REASON_TARGETING_KEY_ERROR" => (EvaluationReason.Error, EvaluationErrorCode.TargetingKeyMissing),
            "ERROR" => (EvaluationReason.Error, EvaluationErrorCode.General),
            _ => (EvaluationReason.Unspecified, EvaluationErrorCode.Unspecified),
        };
    }

    private static string GetSdkVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        return version?.ToString() ?? "unknown";
    }
}
