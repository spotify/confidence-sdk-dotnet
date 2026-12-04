using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Polly;
using Polly.Extensions.Http;
using Spotify.Confidence.Sdk.Exceptions;
using Spotify.Confidence.Sdk.Logging;
using Spotify.Confidence.Sdk.Models;
using Spotify.Confidence.Sdk.Options;
using Spotify.Confidence.Sdk.Telemetry;
using Spotify.Confidence.Sdk.Utils;

namespace Spotify.Confidence.Sdk;

/// <summary>
/// Client for interacting with the Confidence service.
/// </summary>
public class ConfidenceClient : IConfidenceClient, IDisposable
{
    private readonly HttpClient _resolveClient;
    private readonly HttpClient _trackingClient;
    private readonly string _clientSecret;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly ILogger<ConfidenceClient> _logger;
    private readonly HttpClient _telemetryClient;
    private readonly Telemetry.Telemetry? _telemetry;
    private bool _disposed;
    private const string RESOLVE_FLAGS_ENDPOINT = "v1/flags:resolve";
    private const string TRACK_EVENTS_ENDPOINT = "v1/events:publish";
    private const string SDK_ID = "SDK_ID_DOTNET_CONFIDENCE";
    private const string TELEMETRY_UPLOAD_ENDPOINT = "v1/telemetry:upload";
    internal static readonly string SDK_VERSION = GetSdkVersion();

    internal Telemetry.Telemetry? Telemetry => _telemetry;

    internal Task FinalTelemetryFlush { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfidenceClient"/> class.
    /// Creates a new instance of <see cref="ConfidenceClient"/>.
    /// </summary>
    /// <param name="options">The client options.</param>
    /// <param name="logger">Optional logger instance. If not provided, a console logger with the configured LogLevel will be created.</param>
    public ConfidenceClient(ConfidenceOptions options, ILogger<ConfidenceClient>? logger = null)
    {
        options.Validate();

        _logger = logger ?? CreateDefaultLogger(options.LogLevel);
        _clientSecret = options.ClientSecret;
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };

        var handler = new HttpClientHandler();
        var policy = HttpPolicyExtensions
            .HandleTransientHttpError()
            .WaitAndRetryAsync(options.MaxRetries, retryAttempt =>
                TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)));

        _resolveClient = new HttpClient(new PolicyHttpMessageHandler(policy)
        {
            InnerHandler = handler
        })
        {
            BaseAddress = EndpointUrlHelper.CreateBaseAddress(options.ResolveUrl),
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
        };

        _trackingClient = new HttpClient(new PolicyHttpMessageHandler(policy)
        {
            InnerHandler = new HttpClientHandler()
        })
        {
            BaseAddress = EndpointUrlHelper.CreateBaseAddress(options.EventUrl),
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
        };

        // No retry policy: telemetry is fire-and-forget, at most once.
        _telemetryClient = new HttpClient
        {
            BaseAddress = _resolveClient.BaseAddress,
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
        };

        ConfigureHttpClient(_resolveClient);
        ConfigureHttpClient(_trackingClient);

        if (!options.TelemetryDisabled)
        {
            _telemetry = new Telemetry.Telemetry(Platform.DotNet)
            {
                OnFull = () => _ = FlushTelemetryAsync()
            };
        }

        ConfidenceClientLogger.ClientInitialized(_logger, options.ResolveUrl, options.EventUrl, options.TimeoutSeconds, options.MaxRetries, null);
    }

    /// <inheritdoc />
    public Task<EvaluationResult<bool>> EvaluateBooleanFlagAsync(
        string flagKey,
        bool defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.EvaluatingBooleanFlag(_logger, flagKey, context?.Attributes, null);
        return EvaluateTypedFlagAsync(flagKey, defaultValue, context, cancellationToken);
    }

    /// <inheritdoc />
    public Task<EvaluationResult<string>> EvaluateStringFlagAsync(
        string flagKey,
        string defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.EvaluatingStringFlag(_logger, flagKey, context?.Attributes, null);
        return EvaluateTypedFlagAsync(flagKey, defaultValue, context, cancellationToken);
    }

    /// <inheritdoc />
    public Task<EvaluationResult<double>> EvaluateNumericFlagAsync(
        string flagKey,
        double defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.EvaluatingNumericFlag(_logger, flagKey, context?.Attributes, null);
        return EvaluateTypedFlagAsync(flagKey, defaultValue, context, cancellationToken);
    }

    /// <inheritdoc />
    public Task<EvaluationResult<object>> EvaluateJsonFlagAsync(
        string flagKey,
        object defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.EvaluatingJsonFlag(_logger, flagKey, context?.Attributes, null);
        return EvaluateTypedFlagAsync(flagKey, defaultValue, context, cancellationToken);
    }

    /// <inheritdoc />
    public async Task TrackAsync(
        string eventName,
        IDictionary<string, object>? data = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.TrackingEvent(_logger, eventName, data, null);

        var currentTime = DateTimeOffset.UtcNow;
        var iso8601Time = currentTime.ToString("O");

        var eventData = new Dictionary<string, object>();
        if (data != null)
        {
            foreach (var kvp in data)
            {
                if (kvp.Key == "context")
                {
                    throw new ArgumentException("Invalid key \"context\" inside the data");
                }
                eventData[kvp.Key] = kvp.Value;
            }
        }

        var @event = new Event
        {
            EventDefinition = $"eventDefinitions/{eventName}",
            EventTime = iso8601Time,
            Payload = eventData
        };

        var batch = new EventBatchRequest
        {
            ClientSecret = _clientSecret,
            Sdk = new SdkInfo { Id = SDK_ID, Version = SDK_VERSION },
            SendTime = iso8601Time,
            Events = new List<Event> { @event }
        };

        try
        {
            await SendRequestAsync<object>(_trackingClient, TRACK_EVENTS_ENDPOINT, batch, cancellationToken);
            ConfidenceClientLogger.EventTracked(_logger, eventName, null);
        }
        catch (OperationCanceledException)
        {
            ConfidenceClientLogger.EventTrackingCancelled(_logger, eventName, null);
        }
        catch (ConfidenceException ex)
        {
            ConfidenceClientLogger.EventTrackingFailedConfidence(_logger, eventName, ex);
        }
        catch (HttpRequestException ex)
        {
            ConfidenceClientLogger.EventTrackingFailedNetwork(_logger, eventName, ex);
        }
    }

    /// <inheritdoc />
    public async Task<EvaluationResult<T>> ResolveFlagAsync<T>(
        string flagKey,
        T defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.ResolvingFlag(_logger, flagKey, typeof(T).Name, defaultValue, null);

        try
        {
            // Parse dot-notation to get base flag name for API request
            var (baseFlagName, _) = DotNotationHelper.ParseDotNotation(flagKey);

            var request = new EvaluationRequest(baseFlagName, context, _clientSecret);
            var response = await ResolveAsync(request, cancellationToken).ConfigureAwait(false);

            var flag = GetResolvedFlagOrDefault(response, baseFlagName);
            if (flag == null)
            {
                ConfidenceClientLogger.FlagNotFound(_logger, flagKey, defaultValue, null);
                var result = EvaluationResult.Failure(defaultValue, $"Flag '{baseFlagName}' not found in response");
                TrackEvaluation(null, result.ErrorMessage);
                return result;
            }

            // Use DotNotationHelper for consistent value extraction that handles
            // property paths and avoids collision with properties named "value"
            var (typedValue, errorMessage) = DotNotationHelper.ExtractTypedValue(flag, flagKey, defaultValue, _jsonOptions);

            if (errorMessage != null)
            {
                ConfidenceClientLogger.FlagParsingFailed(_logger, flagKey, defaultValue, null);
                var result = EvaluationResult.Failure(defaultValue, errorMessage);
                TrackEvaluation(flag.Reason, errorMessage);
                return result;
            }

            ConfidenceClientLogger.FlagResolved(_logger, flagKey, typedValue, flag.Reason, flag.Variant, null);
            var successResult = EvaluationResult.Success(typedValue, flag.Reason, flag.Variant);
            TrackEvaluation(flag.Reason, null);
            return successResult;
        }
        catch (OperationCanceledException ex)
        {
            ConfidenceClientLogger.FlagResolutionCancelled(_logger, flagKey, defaultValue, ex);
            var result = EvaluationResult.Failure(defaultValue, "Request was cancelled", ex);
            TrackEvaluation(null, result.ErrorMessage);
            return result;
        }
        catch (ConfidenceException ex)
        {
            ConfidenceClientLogger.FlagResolutionFailedConfidence(_logger, flagKey, defaultValue, ex);
            var result = EvaluationResult.Failure(defaultValue, ex.Message, ex);
            TrackEvaluation(null, result.ErrorMessage);
            return result;
        }
        catch (Exception ex)
        {
            ConfidenceClientLogger.FlagResolutionFailedUnexpected(_logger, flagKey, defaultValue, ex);
            var result = EvaluationResult.Failure(defaultValue, "An unexpected error occurred", ex);
            TrackEvaluation(null, result.ErrorMessage);
            return result;
        }
    }

    internal static string GetFullFlagKey(string flagKey)
    {
        if (flagKey.StartsWith("flags/", StringComparison.Ordinal))
        {
            return flagKey;
        }
        return $"flags/{flagKey}";
    }

    private static ILogger<ConfidenceClient> CreateDefaultLogger(LogLevel logLevel)
    {
        var loggerFactory = LoggerFactory.Create(builder =>
        {
            builder
                .SetMinimumLevel(logLevel)
                .AddConsole();
        });

        return loggerFactory.CreateLogger<ConfidenceClient>();
    }

    private static string GetSdkVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        return version?.ToString() ?? "unknown";
    }

    private static ResolvedFlag? GetResolvedFlagOrDefault(ResolveResponse response, string flagKey)
    {
        var fullFlagKey = GetFullFlagKey(flagKey);
        var flag = response.ResolvedFlags.FirstOrDefault(f =>
            string.Equals(f.Flag, fullFlagKey, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(f.Flag, flagKey, StringComparison.OrdinalIgnoreCase));

        if (flag != null)
        {
            // Initialize Value dictionary if it's null
            flag.Value ??= new Dictionary<string, object>();
        }

        return flag;
    }

    private async Task<T> SendRequestAsync<T>(HttpClient client, string path, object request, CancellationToken cancellationToken)
    {
        var baseUrl = client.BaseAddress?.ToString() ?? "unknown";
        ConfidenceClientLogger.SendingRequest(_logger, typeof(T).Name, baseUrl, path, null);

        try
        {
            var jsonContent = JsonContent.Create(request, options: _jsonOptions);
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = jsonContent,
            };

            var response = await client.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);

            response.EnsureSuccessStatusCode();
            ConfidenceClientLogger.ReceivedSuccessfulResponse(_logger, (int)response.StatusCode, typeof(T).Name, null);

            var result = await response.Content.ReadFromJsonAsync<T>(_jsonOptions, cancellationToken).ConfigureAwait(false);
            if (result is null)
            {
                ConfidenceClientLogger.ReceivedNullResponse(_logger, typeof(T).Name, null);
                throw new ConfidenceException("Received null response from Confidence API");
            }

            return result;
        }
        catch (HttpRequestException ex)
        {
            ConfidenceClientLogger.RequestFailedHttp(_logger, typeof(T).Name, baseUrl, path, ex);
            throw new ConfidenceException("Failed to communicate with Confidence API", ex);
        }
        catch (JsonException ex)
        {
            ConfidenceClientLogger.RequestFailedDeserialization(_logger, typeof(T).Name, ex);
            throw new ConfidenceException("Failed to deserialize response from Confidence API", ex);
        }
        catch (OperationCanceledException ex)
        {
            ConfidenceClientLogger.RequestCancelled(_logger, typeof(T).Name, baseUrl, path, ex);
            throw; // Re-throw cancellation exceptions without wrapping
        }
        catch (ConfidenceException)
        {
            throw;
        }
        catch (Exception ex)
        {
            ConfidenceClientLogger.RequestFailedUnexpected(_logger, typeof(T).Name, baseUrl, path, ex);
            throw new ConfidenceException("An unexpected error occurred", ex);
        }
    }

    private async Task<ResolveResponse> ResolveAsync(EvaluationRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        RequestStatus resolveStatus = RequestStatus.Success;
        try
        {
            return await SendRequestAsync<ResolveResponse>(_resolveClient, RESOLVE_FLAGS_ENDPOINT, request, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            resolveStatus = RequestStatus.Timeout;
            throw;
        }
        catch (Exception)
        {
            resolveStatus = RequestStatus.Error;
            throw;
        }
        finally
        {
            stopwatch.Stop();
            try
            {
                _telemetry?.TrackResolveLatency((ulong)stopwatch.ElapsedMilliseconds, resolveStatus);
            }
            catch (Exception ex)
            {
                ConfidenceClientLogger.TelemetryError(_logger, ex);
            }
        }
    }

    /// <summary>
    /// Uploads buffered telemetry once. Failures are logged and dropped; never throws.
    /// </summary>
    internal async Task FlushTelemetryAsync()
    {
        try
        {
            var monitoring = _telemetry?.TakeSnapshot();
            if (monitoring == null)
            {
                return;
            }

            var body = new Dictionary<string, object> { ["clientSecret"] = _clientSecret, ["monitoring"] = monitoring };
            using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
            using var response = await _telemetryClient.PostAsync(TELEMETRY_UPLOAD_ENDPOINT, content).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception ex)
        {
            ConfidenceClientLogger.TelemetryError(_logger, ex);
        }
    }

    private void TrackEvaluation(string? apiReason, string? errorMessage)
    {
        try
        {
            if (_telemetry != null)
            {
                var (reason, errorCode) = Sdk.Telemetry.Telemetry.MapEvaluationReason(apiReason, errorMessage);
                _telemetry.TrackEvaluation(reason, errorCode);
            }
        }
        catch (Exception ex)
        {
            ConfidenceClientLogger.TelemetryError(_logger, ex);
        }
    }

    private static void ConfigureHttpClient(HttpClient client)
    {
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <inheritdoc />
    public Task<bool> GetBoolValueAsync(
        string flagKey,
        bool defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return ResolveFlagAsync(flagKey, defaultValue, context, cancellationToken)
            .ContinueWith(task => task.Result.Value, cancellationToken, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <inheritdoc />
    public Task<string> GetStringValueAsync(
        string flagKey,
        string defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return ResolveFlagAsync(flagKey, defaultValue, context, cancellationToken)
            .ContinueWith(task => task.Result.Value, cancellationToken, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <inheritdoc />
    public Task<double> GetNumericValueAsync(
        string flagKey,
        double defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return ResolveFlagAsync(flagKey, defaultValue, context, cancellationToken)
            .ContinueWith(task => task.Result.Value, cancellationToken, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <inheritdoc />
    public Task<int> GetIntValueAsync(
        string flagKey,
        int defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return ResolveFlagAsync(flagKey, defaultValue, context, cancellationToken)
            .ContinueWith(task => task.Result.Value, cancellationToken, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <inheritdoc />
    public Task<object> GetJsonValueAsync(
        string flagKey,
        object defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return EvaluateJsonFlagAsync(flagKey, defaultValue, context, cancellationToken)
            .ContinueWith(task => task.Result.Value, cancellationToken, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Disposes of the resources used by this instance.
    /// </summary>
    /// <param name="disposing">Whether this method is being called from Dispose().</param>
    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        if (disposing)
        {
            ConfidenceClientLogger.DisposingClient(_logger, null);
            _resolveClient.Dispose();
            _trackingClient.Dispose();

            // Dispose is sync, so the final upload runs in the background and owns the telemetry client.
            FinalTelemetryFlush = FlushTelemetryAsync().ContinueWith(_ => _telemetryClient.Dispose(), TaskScheduler.Default);
        }

        _disposed = true;
    }

    /// <inheritdoc />
    public async Task<ResolvedFlag?> ResolveFlagStructureAsync(
        string flagKey,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ConfidenceClientLogger.ResolvingFlag(_logger, flagKey, "ResolvedFlag", null, null);

        // Parse dot-notation to get base flag name
        var (baseFlagName, _) = DotNotationHelper.ParseDotNotation(flagKey);

        var request = new EvaluationRequest(baseFlagName, context, _clientSecret);
        var response = await ResolveAsync(request, cancellationToken).ConfigureAwait(false);
        return GetResolvedFlagOrDefault(response, baseFlagName);
    }

    /// <summary>
    /// Common helper method for evaluating typed flags with dot-notation support.
    /// </summary>
    /// <typeparam name="T">The type of the flag value.</typeparam>
    /// <param name="flagKey">The key of the flag to evaluate (may include dot-notation).</param>
    /// <param name="defaultValue">The default value to return if the flag cannot be resolved.</param>
    /// <param name="context">The context to use for evaluation.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The evaluation result.</returns>
    private async Task<EvaluationResult<T>> EvaluateTypedFlagAsync<T>(
        string flagKey,
        T defaultValue,
        ConfidenceContext? context = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Parse dot-notation to get base flag name for error messages
            var (baseFlagName, _) = DotNotationHelper.ParseDotNotation(flagKey);

            var flag = await ResolveFlagStructureAsync(flagKey, context, cancellationToken).ConfigureAwait(false);
            if (flag == null)
            {
                ConfidenceClientLogger.FlagNotFound(_logger, flagKey, defaultValue, null);
                var result = EvaluationResult.Failure(defaultValue, $"Flag '{baseFlagName}' not found in response");
                TrackEvaluation(null, result.ErrorMessage);
                return result;
            }

            var (value, errorMessage) = DotNotationHelper.ExtractTypedValue(flag, flagKey, defaultValue, _jsonOptions);

            if (errorMessage != null)
            {
                ConfidenceClientLogger.FlagParsingFailed(_logger, flagKey, defaultValue, null);
                var result = EvaluationResult.Failure(defaultValue, errorMessage);
                TrackEvaluation(flag.Reason, errorMessage);
                return result;
            }

            ConfidenceClientLogger.FlagResolved(_logger, flagKey, value, flag.Reason, flag.Variant, null);
            var successResult = EvaluationResult.Success(value, flag.Reason, flag.Variant);
            TrackEvaluation(flag.Reason, null);
            return successResult;
        }
        catch (OperationCanceledException ex)
        {
            ConfidenceClientLogger.FlagResolutionCancelled(_logger, flagKey, defaultValue, ex);
            var result = EvaluationResult.Failure(defaultValue, "Request was cancelled", ex);
            TrackEvaluation(null, result.ErrorMessage);
            return result;
        }
        catch (ConfidenceException ex)
        {
            ConfidenceClientLogger.FlagResolutionFailedConfidence(_logger, flagKey, defaultValue, ex);
            var result = EvaluationResult.Failure(defaultValue, "Failed to communicate with Confidence API", ex);
            TrackEvaluation(null, result.ErrorMessage);
            return result;
        }
    }
}
