using System.Text;

namespace Tryit.Logger.Internals;

/// <summary>
/// Represents one queued log record and converts its metadata and message into the persisted text format.
/// </summary>
/// <remarks>
/// Instances are reused through <see cref="LoggerHelper.loggerItemPool"/>. Reset an item after formatting and before
/// returning it to the pool so that data from one record is not retained by the next record.
/// </remarks>
internal class LoggerItem
{
    /// <summary>
    /// Shared builder used to compose a record before copying it into the caller-provided character buffer.
    /// </summary>
    private static readonly StringBuilder stringBuilder = new StringBuilder();

    /// <summary>
    /// Cached two-digit representations used for hour, minute, second, and small thread identifiers.
    /// </summary>
    private static readonly string[] Strings2 = new string[100];

    /// <summary>
    /// Cached three-digit representations used for millisecond timestamps.
    /// </summary>
    private static readonly string[] Strings3 = new string[1000];

    /// <summary>Initializes the cached two- and three-digit strings used for log formatting.</summary>
    static LoggerItem()
    {
        for (int i = 0; i < 100; i++)
        {
            Strings2[i] = $"{i:D2}";
        }

        for (int i = 0; i < 1000; i++)
        {
            Strings3[i] = $"{i:D3}";
        }
    }

    /// <summary>Host label written between the thread metadata and message text.</summary>
    internal string hostName = default!;

    /// <summary>Composite format string used to produce the message text.</summary>
    internal string format = default!;

    /// <summary>Formatting arguments associated with <see cref="format"/>.</summary>
    internal object[] args = default!;

    /// <summary>Severity included in the record and used by the writer threshold.</summary>
    internal LoggerLevel loggerLevel = default!;

    /// <summary>Local timestamp captured when the message was submitted to its writer.</summary>
    internal DateTime currentDateTime = default!;

    /// <summary>Thread name and managed identifier captured at submission time.</summary>
    internal readonly ThreadInfo threadInfo = new ThreadInfo();

    /// <summary>
    /// Clears all record-specific data before this instance is returned to the shared item pool.
    /// </summary>
    /// <remarks>The reusable <see cref="ThreadInfo"/> object is preserved, but its values are reset.</remarks>
    internal void Reset()
    {
        hostName = null!;
        format = null!;
        args = null!;
        loggerLevel = LoggerLevel.Info;
        currentDateTime = DateTime.MinValue;
        threadInfo.threadId = 0;
        threadInfo.threadName = null!;
    }

    /// <summary>
    /// Gets whether the record fields are populated; empty host labels and message formats are valid values.
    /// </summary>
    public bool IsValid => hostName is not null && format is not null;

    /// <summary>
    /// Captures the originating thread metadata for a log record.
    /// </summary>
    public class ThreadInfo
    {
        /// <summary>The thread's name, or null/empty when it has no assigned name.</summary>
        internal string threadName = default!;

        /// <summary>The managed thread identifier captured when the record was created.</summary>
        internal int threadId = default!;
    }

    /// <summary>
    /// Formats this record as a comma-separated timestamp, severity, thread, host, and message string.
    /// </summary>
    /// <param name="charArray">Reusable output buffer; resized when it cannot hold the formatted record.</param>
    /// <param name="charLength">Receives the number of characters written to <paramref name="charArray"/>.</param>
    /// <remarks>
    /// Composite format failures are converted into a visible <c>[ FormatError ]</c> record containing the original
    /// format and argument values. The supplied buffer is reused to avoid allocating a new character array per record.
    /// </remarks>
    public void ToCharArray(ref char[] charArray, out int charLength)
    {
        stringBuilder.Clear();

        stringBuilder.Append(Strings2[currentDateTime.Hour]).Append(':');

        stringBuilder.Append(Strings2[currentDateTime.Minute]).Append(':');

        stringBuilder.Append(Strings2[currentDateTime.Second]).Append('.');

        stringBuilder.Append(Strings3[currentDateTime.Millisecond]).Append(',');

        AppendLoggerLevel(loggerLevel);
        stringBuilder.Append(',');

        if (string.IsNullOrWhiteSpace(threadInfo.threadName))
        {
            if (threadInfo.threadId is >= 0 and < 100)
            {
                stringBuilder.Append(Strings2[threadInfo.threadId]);
            }
            else
            {
                stringBuilder.Append(threadInfo.threadId);
            }

            stringBuilder.Append(',');
        }
        else
        {
            stringBuilder.Append(threadInfo.threadName).Append(',');
        }

        stringBuilder.Append(hostName).Append(',');

        if (args != null && args.Length > 0)
        {
            try
            {
                stringBuilder.AppendFormat(format, args);
            }
            catch
            {
                stringBuilder.Append("[ FormatError ] ").Append(format);

                for (int i = 0, length = args?.Length ?? 0; i < length; i++)
                {
                    stringBuilder.Append(' ').Append(args![i]);
                }
            }
        }
        else
        {
            stringBuilder.Append(format);
        }

        if (stringBuilder.Length > charArray.Length)
        {
            Array.Resize(ref charArray, stringBuilder.Length);
        }

        stringBuilder.CopyTo(0, charArray, 0, charLength = stringBuilder.Length);
    }

    /// <summary>Appends a text label for the log severity to the shared formatter.</summary>
    /// <param name="level">The severity to append.</param>
    private static void AppendLoggerLevel(LoggerLevel level)
    {
        switch (level)
        {
            case LoggerLevel.Trace:
                stringBuilder.Append("Trace");
                break;
            case LoggerLevel.Debug:
                stringBuilder.Append("Debug");
                break;
            case LoggerLevel.Info:
                stringBuilder.Append(" Info");
                break;
            case LoggerLevel.Warn:
                stringBuilder.Append(" Warn");
                break;
            case LoggerLevel.Error:
                stringBuilder.Append("Error");
                break;
            case LoggerLevel.Fatal:
                stringBuilder.Append("Fatal");
                break;
            default:
                stringBuilder.Append(level.ToString().PadLeft(5, ' '));
                break;
        }
    }
}
