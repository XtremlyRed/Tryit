namespace Tryit;

/// <summary>
/// Identifies the severity threshold associated with a log message.
/// </summary>
/// <remarks>
/// Values are single-bit constants, but the Logger implementation compares their numeric values to apply a minimum
/// severity threshold. They are therefore used as ordered levels, not as combinable flags.
/// </remarks>
public enum LoggerLevel
{
    /// <summary>
    /// The most verbose level, intended for detailed execution-flow and diagnostic information.
    /// </summary>
    Trace = 1 << 0,

    /// <summary>
    /// Diagnostic details useful for development and troubleshooting, less verbose than Trace.
    /// </summary>
    Debug = 1 << 1,

    /// <summary>
    /// Routine operational events that describe normal application activity.
    /// </summary>
    Info = 1 << 2,

    /// <summary>
    /// A potential or recoverable problem that may require attention.
    /// </summary>
    Warn = 1 << 3,

    /// <summary>
    /// A failed operation or error condition that prevented an intended action from completing.
    /// </summary>
    Error = 1 << 4,

    /// <summary>
    /// A critical failure with the highest standard severity; this value does not itself terminate the application.
    /// </summary>
    Fatal = 1 << 5,
}
