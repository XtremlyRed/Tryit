using System.Collections.Concurrent;
using System.Text;

namespace Tryit.Logger.Internals;

/// <summary>
/// Holds process-wide Logger configuration, caches, buffers, and the asynchronous writer pump.
/// </summary>
/// <remarks>
/// The static initialization reads the logging thresholds and starts a long-running background loop.
/// Writers, pooled records, and shared conversion buffers are process-wide so all Logger instances can
/// submit work to the same output pipeline.
/// </remarks>
internal static class LoggerHelper
{
    /// <summary>
    /// Reusable byte buffer used to encode a batch of log records as UTF-8 before file output.
    /// </summary>
    private static byte[] writeBuffer = new byte[2 * 1024];

    /// <summary>
    /// Reusable character buffer used while converting queued records into their textual representation.
    /// </summary>
    private static char[] charBuffer = new char[2 * 1024];

    /// <summary>
    /// File extension appended to each generated Logger output file.
    /// </summary>
    internal const string LoggerFileExtension = ".log";

    /// <summary>
    /// Loads the shared Logger settings and category-specific output paths from this JSON configuration.
    /// </summary>
    internal static readonly IConfiguration LoggerConfiguration = ConfigurationFactory.GetConfiguration(Path.Combine("configs", "logger.json"));

    /// <summary>
    /// Pool of reset <see cref="LoggerItem"/> instances available for reuse by writers.
    /// </summary>
    internal static readonly ConcurrentQueue<LoggerItem> loggerItemPool = new();

    /// <summary>
    /// Caches category writers so categories share their configured directory and file-name policy.
    /// </summary>
    internal static readonly Dictionary<string, LoggerWriter> LoggerWriterMaps = [];

    /// <summary>
    /// Caches logger instances by the identities constructed by <see cref="LoggerFactory"/>.
    /// </summary>
    internal static readonly Dictionary<string, Logger> LoggerMaps = [];

    /// <summary>
    /// UTF-8 encoded platform newline appended after each serialized record.
    /// </summary>
    internal static readonly byte[] NewLineBytes = Encoding.UTF8.GetBytes(Environment.NewLine);

    /// <summary>
    /// Writers polled by the background loop to flush queued records to their respective files.
    /// </summary>
    internal static readonly List<LoggerWriter> LoggerWrites = [];

    /// <summary>
    /// Maximum output-file size in bytes before a writer advances to a new rotation index.
    /// </summary>
    internal static readonly long MaxFileSize;

    /// <summary>
    /// Number of days to retain category log files; non-positive values disable retention cleanup.
    /// </summary>
    internal static readonly int RecordDay;

    /// <summary>
    /// Lowest severity accepted by writers; messages with smaller numeric values are filtered out.
    /// </summary>
    internal static readonly LoggerLevel MinLoggerLevel;

    /// <summary>
    /// Loads process-wide settings and starts the background task that drains registered writers.
    /// </summary>
    static LoggerHelper()
    {
        MaxFileSize = (long)(LoggerConfiguration.Read("max_file_size", 2d).CoerceAtLeast(0.5) * 1024d * 1024d);
        MinLoggerLevel = LoggerConfiguration.Read("min_logger_level", LoggerLevel.Info);
        RecordDay = LoggerConfiguration.Read("record_day", -1);

        ThreadPool.QueueUserWorkItem(static async (u) => await LoopWriteAsync());
    }

    /// <summary>
    /// Repeatedly polls registered writers and asks each one to append its queued records to disk.
    /// </summary>
    /// <remarks>
    /// The loop waits briefly while work is being written and backs off to a longer interval after an idle period.
    /// An exception from one writer is isolated so other writers continue to be serviced.
    /// </remarks>
    /// <returns>A task representing the continuous writer polling loop.</returns>
    private static async Task LoopWriteAsync()
    {
        int counter = 0;

        const int record_Delay = 100;

        int waitInterval = record_Delay;

        for (; ; )
        {
            await Task.Delay(waitInterval).ConfigureAwait(false);

            DateTime dateTime = DateTime.Now;

            bool hasWriten = false;

            List<LoggerWriter> writers = LoggerWrites;

            for (int i = writers.Count - 1; i >= 0; i--)
            {
                try
                {
                    hasWriten |= writers[i].Write(ref writeBuffer, ref charBuffer, dateTime);
                }
                catch
                {
                    // Ignore individual writer failures so other log writers continue processing.
                }
            }

            if (hasWriten)
            {
                waitInterval = record_Delay;
                counter = 0;
                continue;
            }

            counter += record_Delay;

            if (counter > 10_000)
            {
                waitInterval = 3_000;
                counter = 0;
            }
        }
    }
}
