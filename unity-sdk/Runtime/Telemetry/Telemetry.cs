#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using UnityOpenFeature.Core;

namespace UnityOpenFeature.Telemetry
{
    /// <summary>
    /// Buffers telemetry traces in the confidence.telemetry.v1 Monitoring JSON shape.
    /// The buffer is capped by the JSON byte size of the traces: when adding a trace would
    /// cross the cap, OnFull is invoked first so the buffer can be flushed, and if that
    /// does not free room the oldest traces are dropped.
    /// </summary>
    internal sealed class Telemetry
    {
        internal const int DefaultMaxBufferBytes = 256 * 1024;

        private readonly object _lock = new object();
        private readonly Library _library;
        private readonly Platform _platform;
        private readonly string _sdkVersion;
        private readonly int _maxBufferBytes;
        private readonly LinkedList<KeyValuePair<Dictionary<string, object>, int>> _traces =
            new LinkedList<KeyValuePair<Dictionary<string, object>, int>>();
        private int _bufferBytes;

        /// <summary>Invoked (outside the lock) before a trace that would cross the byte cap is added.</summary>
        internal Action? OnFull { get; set; }

        internal Telemetry(
            Platform platform,
            string sdkVersion,
            Library library = Library.OpenFeature,
            int maxBufferBytes = DefaultMaxBufferBytes)
        {
            _library = library;
            _platform = platform;
            _sdkVersion = sdkVersion;
            _maxBufferBytes = maxBufferBytes;
        }

        internal void TrackEvaluation(EvaluationReason reason, EvaluationErrorCode errorCode)
        {
            Add(new Dictionary<string, object>
            {
                { "id", "TRACE_ID_FLAG_EVALUATION" },
                {
                    "evaluationTrace",
                    new Dictionary<string, object>
                    {
                        { "reason", TelemetrySnapshot.EvaluationReasonName(reason) },
                        { "errorCode", TelemetrySnapshot.EvaluationErrorCodeName(errorCode) },
                    }
                },
            });
        }

        internal void TrackResolveLatency(ulong durationMs, RequestStatus status)
        {
            Add(new Dictionary<string, object>
            {
                { "id", "TRACE_ID_RESOLVE_LATENCY" },
                {
                    "requestTrace",
                    new Dictionary<string, object>
                    {
                        { "millisecondDuration", durationMs },
                        { "status", TelemetrySnapshot.RequestStatusName(status) },
                    }
                },
            });
        }

        internal TelemetrySnapshot? TakeSnapshot()
        {
            lock (_lock)
            {
                if (_traces.Count == 0)
                {
                    return null;
                }

                var traces = _traces.Select(t => t.Key).ToList();
                _traces.Clear();
                _bufferBytes = 0;
                return new TelemetrySnapshot(_library, _sdkVersion, _platform, traces);
            }
        }

        private void Add(Dictionary<string, object> trace)
        {
            int size = Encoding.UTF8.GetByteCount(JsonConvert.SerializeObject(trace));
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
                    _bufferBytes -= _traces.First!.Value.Value;
                    _traces.RemoveFirst();
                }

                _traces.AddLast(new KeyValuePair<Dictionary<string, object>, int>(trace, size));
                _bufferBytes += size;
            }
        }

        internal static (EvaluationReason reason, EvaluationErrorCode errorCode) MapEvaluationResult(
            Reason reason,
            ErrorCode errorCode)
        {
            if (errorCode != ErrorCode.None)
            {
                return (EvaluationReason.Error, MapErrorCode(errorCode));
            }

            switch (reason)
            {
                case Reason.RESOLVE_REASON_MATCH:
                    return (EvaluationReason.TargetingMatch, EvaluationErrorCode.Unspecified);
                case Reason.RESOLVE_REASON_NO_SEGMENT_MATCH:
                case Reason.RESOLVE_REASON_NO_TREATMENT_MATCH:
                case Reason.DEFAULT:
                    return (EvaluationReason.Default, EvaluationErrorCode.Unspecified);
                case Reason.RESOLVE_REASON_STALE:
                    return (EvaluationReason.Stale, EvaluationErrorCode.Unspecified);
                case Reason.RESOLVE_REASON_FLAG_ARCHIVED:
                    return (EvaluationReason.Disabled, EvaluationErrorCode.Unspecified);
                case Reason.RESOLVE_REASON_TARGETING_KEY_ERROR:
                    return (EvaluationReason.Error, EvaluationErrorCode.TargetingKeyMissing);
                case Reason.ERROR:
                    return (EvaluationReason.Error, EvaluationErrorCode.General);
                default:
                    return (EvaluationReason.Unspecified, EvaluationErrorCode.Unspecified);
            }
        }

        private static EvaluationErrorCode MapErrorCode(ErrorCode errorCode)
        {
            switch (errorCode)
            {
                case ErrorCode.ProviderNotReady:
                    return EvaluationErrorCode.ProviderNotReady;
                case ErrorCode.FlagNotFound:
                    return EvaluationErrorCode.FlagNotFound;
                case ErrorCode.ParseError:
                    return EvaluationErrorCode.ParseError;
                case ErrorCode.TypeMismatch:
                    return EvaluationErrorCode.TypeMismatch;
                case ErrorCode.TargetingKeyMissing:
                    return EvaluationErrorCode.TargetingKeyMissing;
                case ErrorCode.InvalidContext:
                    return EvaluationErrorCode.InvalidContext;
                default:
                    return EvaluationErrorCode.General;
            }
        }
    }

    internal sealed class TelemetrySnapshot
    {
        internal Library Library { get; }
        internal string SdkVersion { get; }
        internal Platform Platform { get; }
        internal IReadOnlyList<Dictionary<string, object>> Traces { get; }
        internal int TraceCount => Traces.Count;

        internal TelemetrySnapshot(
            Library library,
            string sdkVersion,
            Platform platform,
            IReadOnlyList<Dictionary<string, object>> traces)
        {
            Library = library;
            SdkVersion = sdkVersion;
            Platform = platform;
            Traces = traces;
        }

        internal Dictionary<string, object> ToMonitoringPayload()
        {
            var libraryTraces = new Dictionary<string, object>
            {
                { "library", LibraryName(Library) },
                { "libraryVersion", SdkVersion },
                { "traces", Traces },
            };

            return new Dictionary<string, object>
            {
                { "libraryTraces", new List<Dictionary<string, object>> { libraryTraces } },
                { "platform", PlatformName(Platform) },
            };
        }

        private static string PlatformName(Platform platform)
        {
            return platform == Platform.Unity ? "PLATFORM_UNITY" : "PLATFORM_UNSPECIFIED";
        }

        private static string LibraryName(Library library)
        {
            switch (library)
            {
                case Library.Confidence:
                    return "LIBRARY_CONFIDENCE";
                case Library.OpenFeature:
                    return "LIBRARY_OPEN_FEATURE";
                default:
                    return "LIBRARY_UNKNOWN";
            }
        }

        internal static string RequestStatusName(RequestStatus status)
        {
            switch (status)
            {
                case RequestStatus.Success:
                    return "STATUS_SUCCESS";
                case RequestStatus.Error:
                    return "STATUS_ERROR";
                case RequestStatus.Timeout:
                    return "STATUS_TIMEOUT";
                case RequestStatus.Cached:
                    return "STATUS_CACHED";
                default:
                    return "STATUS_UNSPECIFIED";
            }
        }

        internal static string EvaluationReasonName(EvaluationReason reason)
        {
            switch (reason)
            {
                case EvaluationReason.TargetingMatch:
                    return "EVALUATION_REASON_TARGETING_MATCH";
                case EvaluationReason.Default:
                    return "EVALUATION_REASON_DEFAULT";
                case EvaluationReason.Stale:
                    return "EVALUATION_REASON_STALE";
                case EvaluationReason.Disabled:
                    return "EVALUATION_REASON_DISABLED";
                case EvaluationReason.Cached:
                    return "EVALUATION_REASON_CACHED";
                case EvaluationReason.Static:
                    return "EVALUATION_REASON_STATIC";
                case EvaluationReason.Split:
                    return "EVALUATION_REASON_SPLIT";
                case EvaluationReason.Error:
                    return "EVALUATION_REASON_ERROR";
                default:
                    return "EVALUATION_REASON_UNSPECIFIED";
            }
        }

        internal static string EvaluationErrorCodeName(EvaluationErrorCode errorCode)
        {
            switch (errorCode)
            {
                case EvaluationErrorCode.ProviderNotReady:
                    return "EVALUATION_ERROR_CODE_PROVIDER_NOT_READY";
                case EvaluationErrorCode.FlagNotFound:
                    return "EVALUATION_ERROR_CODE_FLAG_NOT_FOUND";
                case EvaluationErrorCode.ParseError:
                    return "EVALUATION_ERROR_CODE_PARSE_ERROR";
                case EvaluationErrorCode.TypeMismatch:
                    return "EVALUATION_ERROR_CODE_TYPE_MISMATCH";
                case EvaluationErrorCode.TargetingKeyMissing:
                    return "EVALUATION_ERROR_CODE_TARGETING_KEY_MISSING";
                case EvaluationErrorCode.InvalidContext:
                    return "EVALUATION_ERROR_CODE_INVALID_CONTEXT";
                case EvaluationErrorCode.ProviderFatal:
                    return "EVALUATION_ERROR_CODE_PROVIDER_FATAL";
                case EvaluationErrorCode.General:
                    return "EVALUATION_ERROR_CODE_GENERAL";
                default:
                    return "EVALUATION_ERROR_CODE_UNSPECIFIED";
            }
        }
    }
}
