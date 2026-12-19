using System.ComponentModel;
using System.Diagnostics;

namespace Tryit.Logger.Internals;

/// <summary>
/// Adapts the public <see cref="ILogger"/> contract to a specific host identity and queued file writer.
/// </summary>
/// <remarks>
/// Each call forwards the host name, format string, arguments, and severity to the associated
/// <see cref="LoggerWriter"/>. Formatting and file I/O are performed later by the writer pipeline;
/// these methods do not synchronously flush a message to disk.
/// </remarks>
/// <param name="hostName">The host label attached to records from this logger.</param>
/// <param name="loggerWriter">The writer that queues the records.</param>
[DebuggerDisplay("[ Source : {hostName} ]  [ Path : {loggerWriter} ]")]
[EditorBrowsable(EditorBrowsableState.Never)]
internal partial class Logger(string hostName, LoggerWriter loggerWriter) : ILogger
{
    /// <summary>
    /// Gets the stable host label written into every log record emitted by this logger.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly string hostName = hostName;

    /// <summary>
    /// Receives log records from this logger and queues them for asynchronous file output.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly LoggerWriter loggerWriter = loggerWriter;

    /// <summary>
    /// Queues a diagnostic message at <see cref="LoggerLevel.Debug"/> severity.
    /// </summary>
    /// <remarks>
    /// The record is subject to the configured minimum severity and is written asynchronously by the shared writer loop.
    /// Use this level for troubleshooting details that are useful during development but may be too verbose for routine operation.
    /// </remarks>
    /// <param name="format">Composite format string for the diagnostic message.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when none are used.</param>
    public void Debug(string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, LoggerLevel.Debug);
    }

    /// <summary>
    /// Queues a message describing an operation error at <see cref="LoggerLevel.Error"/> severity.
    /// </summary>
    /// <remarks>
    /// The message is formatted by the writer when the queued record is processed and may be filtered by the configured minimum severity.
    /// </remarks>
    /// <param name="format">Composite format string describing the failed operation.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when none are used.</param>
    public void Error(string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, LoggerLevel.Error);
    }

    /// <summary>
    /// Queues a critical message at <see cref="LoggerLevel.Fatal"/> severity.
    /// </summary>
    /// <remarks>
    /// This method records the severity but does not terminate the application or force an immediate disk flush.
    /// The configured minimum severity still determines whether the record is accepted.
    /// </remarks>
    /// <param name="format">Composite format string describing the critical event.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when none are used.</param>
    public void Fatal(string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, LoggerLevel.Fatal);
    }

    /// <summary>
    /// Queues a routine application event at <see cref="LoggerLevel.Info"/> severity.
    /// </summary>
    /// <remarks>
    /// Informational records are formatted and persisted asynchronously unless excluded by the configured minimum severity.
    /// </remarks>
    /// <param name="format">Composite format string for the routine event.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    public void Info(string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, LoggerLevel.Info);
    }

    /// <summary>
    /// Queues the most detailed diagnostic message level, <see cref="LoggerLevel.Trace"/>.
    /// </summary>
    /// <remarks>
    /// Trace records are often filtered when the configured minimum severity is higher than Trace.
    /// Accepted records are formatted later by the writer pipeline.
    /// </remarks>
    /// <param name="format">Composite format string for the detailed diagnostic message.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    public void Trace(string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, LoggerLevel.Trace);
    }

    /// <summary>
    /// Queues a message about a potential or recoverable issue at <see cref="LoggerLevel.Warn"/> severity.
    /// </summary>
    /// <remarks>
    /// The record is processed asynchronously and is subject to the configured minimum severity.
    /// </remarks>
    /// <param name="format">Composite format string describing the potential or recoverable issue.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    public void Warn(string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, LoggerLevel.Warn);
    }

    /// <summary>
    /// Queues a formatted message using the explicitly supplied severity level.
    /// </summary>
    /// <remarks>
    /// This overload exposes the full <see cref="LoggerLevel"/> range for callers that select a severity dynamically.
    /// Formatting is deferred to the writer, which emits a fallback record if composite formatting fails.
    /// </remarks>
    /// <param name="loggerLevel">Severity assigned to the record and compared with the configured minimum level.</param>
    /// <param name="format">Composite format string used to construct the message text.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    public void Log(LoggerLevel loggerLevel, string format, params object[] parameters)
    {
        loggerWriter.Notify(this.hostName, format, parameters, loggerLevel);
    }
}
