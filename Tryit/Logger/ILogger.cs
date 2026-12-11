using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Tryit;

/// <summary>
/// Defines methods for submitting formatted log messages at standard or caller-selected severity levels.
/// </summary>
/// <remarks>
/// Format strings use .NET composite formatting, with optional values supplied through the corresponding
/// <c>parameters</c> array. Implementations may queue messages and write them asynchronously; returning from
/// a logging method does not necessarily mean that the record has already reached its destination.
/// </remarks>
public interface ILogger
{
    /// <summary>
    /// Submits a detailed diagnostic message at <see cref="LoggerLevel.Trace"/> severity.
    /// </summary>
    /// <remarks>
    /// Trace is the most verbose standard severity and is commonly disabled by a higher configured minimum level.
    /// Implementations may defer formatting and output until the message is processed.
    /// </remarks>
    /// <param name="format">Composite format string for the message, such as <c>"Received {0} items"</c>.</param>
    /// <param name="parameters">Values substituted into the indexed format items; omit them when the message has no placeholders.</param>
    void Trace(string format, params object[] parameters);

    /// <summary>
    /// Submits a diagnostic message at <see cref="LoggerLevel.Debug"/> severity.
    /// </summary>
    /// <remarks>
    /// Debug records provide implementation details useful during development or investigation and may be filtered
    /// by the configured minimum severity.
    /// </remarks>
    /// <param name="format">Composite format string for the diagnostic message.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when none are used.</param>
    void Debug(string format, params object[] parameters);

    /// <summary>
    /// Submits a routine application event at <see cref="LoggerLevel.Info"/> severity.
    /// </summary>
    /// <remarks>
    /// Use this level for useful operational events that are not warnings or failures. Formatting arguments are
    /// interpreted as .NET composite format items such as <c>{0}</c> and <c>{1}</c>.
    /// </remarks>
    /// <param name="format">Composite format string for the routine event, such as <c>"Loaded {0} records"</c>.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are present.</param>
    void Info(string format, params object[] parameters);

    /// <summary>
    /// Submits a message about a potential or recoverable issue at <see cref="LoggerLevel.Warn"/> severity.
    /// </summary>
    /// <remarks>
    /// A warning indicates an unexpected condition that may require attention but does not necessarily mean that
    /// the current operation failed. The configured minimum severity may filter the record.
    /// </remarks>
    /// <param name="format">Composite format string describing the warning condition.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    void Warn(string format, params object[] parameters);

    /// <summary>
    /// Submits a message describing a failed operation at <see cref="LoggerLevel.Error"/> severity.
    /// </summary>
    /// <remarks>
    /// Error records are subject to the configured minimum severity. Implementations may preserve malformed composite
    /// formatting as a diagnostic fallback rather than propagating a formatting exception.
    /// </remarks>
    /// <param name="format">Composite format string describing the failed operation.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    void Error(string format, params object[] parameters);

    /// <summary>
    /// Submits a critical message at <see cref="LoggerLevel.Fatal"/> severity.
    /// </summary>
    /// <remarks>
    /// Fatal identifies a high-severity event; calling this method does not itself terminate the process or force
    /// a synchronous flush to storage.
    /// </remarks>
    /// <param name="format">Composite format string describing the critical event.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    void Fatal(string format, params object[] parameters);

    /// <summary>
    /// Submits a formatted message using the caller-selected severity.
    /// </summary>
    /// <remarks>
    /// This member is hidden from normal IntelliSense because the named severity methods are preferred for common use.
    /// It is useful when the severity is determined dynamically. Implementations may filter the message according to
    /// their minimum-level configuration.
    /// </remarks>
    /// <param name="loggerLevel">Severity assigned to the record and compared with the configured minimum level.</param>
    /// <param name="format">Composite format string used to construct the message text.</param>
    /// <param name="parameters">Values substituted into indexed format items; may be empty when no placeholders are used.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    void Log(LoggerLevel loggerLevel, string format, params object[] parameters);
}
