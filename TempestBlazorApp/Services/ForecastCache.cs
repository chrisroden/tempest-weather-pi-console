using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tempest.REST;
using Tempest.REST.Models;

namespace TempestBlazorApp.Services;

/// <summary>
/// Caches the latest WeatherFlow forecast and refreshes it on a schedule.
/// Failed fetches retry with backoff; a later failure keeps the last good forecast.
/// </summary>
public sealed class ForecastCache : BackgroundService
{
    private readonly Func<Task<ForecastResponse>> _fetchForecast;
    private readonly ILogger<ForecastCache> _logger;
    private readonly ForecastRefreshSchedule _schedule;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly object _gate = new();
    private ForecastResponse? _latestForecast;
    private DateTimeOffset? _lastUpdatedUtc;

    /// <summary>
    /// Initializes a new instance of the <see cref="ForecastCache"/> class.
    /// </summary>
    /// <param name="restService">REST client used to fetch forecast data.</param>
    /// <param name="configuration">Configuration for refresh interval settings.</param>
    /// <param name="logger">Logger for refresh diagnostics.</param>
    public ForecastCache(TempestRESTService restService, IConfiguration configuration, ILogger<ForecastCache> logger)
        : this(restService.GetForecast, configuration, logger, Task.Delay)
    {
    }

    internal ForecastCache(
        Func<Task<ForecastResponse>> fetchForecast,
        IConfiguration configuration,
        ILogger<ForecastCache> logger,
        Func<TimeSpan, CancellationToken, Task> delayAsync)
    {
        _fetchForecast = fetchForecast;
        _logger = logger;
        _schedule = ForecastRefreshSchedule.FromConfiguration(configuration);
        _delayAsync = delayAsync;
    }

    /// <summary>
    /// Gets a snapshot of the latest cached forecast and update timestamp.
    /// </summary>
    /// <returns>A snapshot of the cached forecast data.</returns>
    public ForecastSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new ForecastSnapshot(_latestForecast, _lastUpdatedUtc);
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var consecutiveFailures = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            var succeeded = await RefreshForecastAsync(stoppingToken);
            consecutiveFailures = succeeded ? 0 : consecutiveFailures + 1;
            var delay = _schedule.GetNextDelay(consecutiveFailures);

            if (!succeeded)
            {
                _logger.LogInformation("Retrying forecast refresh in {Delay}.", delay);
            }

            try
            {
                await _delayAsync(delay, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task<bool> RefreshForecastAsync(CancellationToken stoppingToken)
    {
        try
        {
            stoppingToken.ThrowIfCancellationRequested();
            var forecast = await _fetchForecast();
            lock (_gate)
            {
                _latestForecast = forecast;
                _lastUpdatedUtc = DateTimeOffset.UtcNow;
            }

            return true;
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Forecast refresh failed.");
            return false;
        }
    }
}

/// <summary>
/// Represents a read-only view of the cached forecast data.
/// </summary>
/// <param name="Forecast">The cached forecast, if available.</param>
/// <param name="LastUpdatedUtc">The timestamp of the last successful refresh.</param>
public sealed record ForecastSnapshot(ForecastResponse? Forecast, DateTimeOffset? LastUpdatedUtc)
{
    /// <summary>
    /// Gets an empty snapshot when no data has been cached yet.
    /// </summary>
    public static ForecastSnapshot Empty { get; } = new(null, null);
}
