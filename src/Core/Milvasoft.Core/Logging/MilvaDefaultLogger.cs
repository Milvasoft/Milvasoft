using Microsoft.Extensions.Logging;
using Milvasoft.Core.Abstractions;

namespace Milvasoft.Core.Logging;

/// <summary>
/// <see cref="IMilvaLogger"/> that writes to <see cref="ILogger"/>. Message templates follow the rules of
/// <c>Microsoft.Extensions.Logging</c>.
/// </summary>
/// <param name="logger">Logger the entries are written to.</param>
public class MilvaDefaultLogger(ILogger<MilvaDefaultLogger> logger) : IMilvaLogger
{
    private readonly ILogger<MilvaDefaultLogger> _logger = logger;

    /// <summary>
    /// Writes the log entry with information level.
    /// </summary>
    /// <param name="logEntry">Log object json string.</param>
    public void Log(string logEntry) => _logger.LogInformation("{LogEntry}", logEntry);

    /// <summary>
    /// Writes the log entry with information level.
    /// </summary>
    /// <param name="logEntry">Log object json string.</param>
    /// <returns></returns>
    public Task LogAsync(string logEntry)
    {
        Log(logEntry);

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void Verbose(string message) => _logger.LogTrace(message);

    /// <inheritdoc/>
    public void Verbose(string messageTemplate, params object[] propertyValues) => _logger.LogTrace(messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Verbose(Exception exception, string messageTemplate) => _logger.LogTrace(exception, messageTemplate);

    /// <inheritdoc/>
    public void Verbose(Exception exception, string messageTemplate, params object[] propertyValues)
        => _logger.LogTrace(exception, messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Debug(string message) => _logger.LogDebug(message);

    /// <inheritdoc/>
    public void Debug(string messageTemplate, params object[] propertyValues) => _logger.LogDebug(messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Debug(Exception exception, string messageTemplate) => _logger.LogDebug(exception, messageTemplate);

    /// <inheritdoc/>
    public void Debug(Exception exception, string messageTemplate, params object[] propertyValues)
        => _logger.LogDebug(exception, messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Information(string message) => _logger.LogInformation(message);

    /// <inheritdoc/>
    public void Information(string messageTemplate, params object[] propertyValues) => _logger.LogInformation(messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Information(Exception exception, string messageTemplate) => _logger.LogInformation(exception, messageTemplate);

    /// <inheritdoc/>
    public void Information(Exception exception, string messageTemplate, params object[] propertyValues)
        => _logger.LogInformation(exception, messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Warning(string message) => _logger.LogWarning(message);

    /// <inheritdoc/>
    public void Warning(string messageTemplate, params object[] propertyValues) => _logger.LogWarning(messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Warning(Exception exception, string messageTemplate) => _logger.LogWarning(exception, messageTemplate);

    /// <inheritdoc/>
    public void Warning(Exception exception, string messageTemplate, params object[] propertyValues)
        => _logger.LogWarning(exception, messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Error(string message) => _logger.LogError(message);

    /// <inheritdoc/>
    public void Error(string messageTemplate, params object[] propertyValues) => _logger.LogError(messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Error(Exception exception, string messageTemplate) => _logger.LogError(exception, messageTemplate);

    /// <inheritdoc/>
    public void Error(Exception exception, string messageTemplate, params object[] propertyValues)
        => _logger.LogError(exception, messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Fatal(string message) => _logger.LogCritical(message);

    /// <inheritdoc/>
    public void Fatal(string messageTemplate, params object[] propertyValues) => _logger.LogCritical(messageTemplate, propertyValues);

    /// <inheritdoc/>
    public void Fatal(Exception exception, string messageTemplate) => _logger.LogCritical(exception, messageTemplate);

    /// <inheritdoc/>
    public void Fatal(Exception exception, string messageTemplate, params object[] propertyValues)
        => _logger.LogCritical(exception, messageTemplate, propertyValues);
}
