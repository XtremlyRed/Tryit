using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Tryit.Logger.Internals;

/// <summary>
/// Queues log records and appends them to rotating files under a category-specific directory.
/// </summary>
/// <remarks>
/// The process-wide Logger pump calls <see cref="Write(ref byte[], ref char[], DateTime)"/> to drain this queue.
/// The writer chooses a file name using the optional callback, advances the numeric suffix when the configured
/// size threshold is reached, and retains a failed batch for a later write attempt. Its mutable file and retry
/// state is intended to be accessed by the single background writer loop rather than manipulated concurrently.
/// </remarks>
[DebuggerDisplay("{currentFileInfo?.FullName}")]
internal partial class LoggerWriter : ConcurrentQueue<LoggerItem>
{
    /// <summary>
    /// Date associated with the currently selected file; a change triggers file selection again.
    /// </summary>
    private DateTime currentDataTimeDate = DateTime.Now.Date;

    /// <summary>
    /// Most recent date on which expired category log files were scanned.
    /// </summary>
    private DateTime lastRetentionCleanupDate = DateTime.MinValue;

    /// <summary>
    /// Number of bytes in the last batch that could not be written and must be retried.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private int hasWritenLength = 0;

    /// <summary>
    /// Encoded contents of the last failed batch, retained until a later write attempt.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private byte[] writeErrorContent = [];

    /// <summary>
    /// Optional callback that supplies the base name for each newly selected or rotated log file.
    /// </summary>
    /// <remarks>
    /// The writer removes a trailing <c>.log</c> extension from the callback result, then appends the rotation index
    /// and <c>.log</c>. When absent, the current date in <c>yyyy-MM-dd</c> format is used as the base name.
    /// </remarks>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly Func<string> logFileNameGenerator = null!;

    /// <summary>
    /// Tracks the estimated byte length of the currently selected file for size-based rotation.
    /// </summary>
    private long currentFileSize;

    /// <summary>
    /// Directory in which generated category log files are stored.
    /// </summary>
    private readonly string directoryName = default!;

    /// <summary>
    /// Numeric suffix currently assigned to the generated log file; a non-positive value triggers discovery.
    /// </summary>
    private int maxFileIndex = -1;

    /// <summary>
    /// File selected for the next append operation, refreshed before reuse to detect external deletion.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private FileInfo? currentFileInfo;

    /// <summary>
    /// Creates a writer for a category directory and registers it with the process-wide writer pump.
    /// </summary>
    /// <remarks>
    /// Registration makes the background pump responsible for periodically draining this instance's queue.
    /// The directory is created when a file is selected, rather than eagerly in this constructor.
    /// </remarks>
    /// <param name="directoryName">Directory used for generated log files.</param>
    /// <param name="logFileNameGanerator">
    /// Optional callback for producing a log-file base name; when null, the current date is used.
    /// </param>
    public LoggerWriter(string directoryName, Func<string>? logFileNameGanerator = null)
    {
        logFileNameGenerator = logFileNameGanerator!;

        this.directoryName = directoryName;

        lock (LoggerHelper.LoggerWrites)
        {
            LoggerHelper.LoggerWrites.Add(this);
        }
    }

    /// <summary>
    /// Captures a log record and enqueues it for the background writer loop.
    /// </summary>
    /// <remarks>
    /// Records below <see cref="LoggerHelper.MinLoggerLevel"/> are discarded before a pooled item is acquired.
    /// Accepted records capture the current local timestamp and managed-thread metadata; message formatting is deferred
    /// until the writer drains the queue. This method does not validate the host, format, or argument array.
    /// </remarks>
    /// <param name="hostName">Host label included in the serialized record.</param>
    /// <param name="format">Composite format string used when the record is serialized.</param>
    /// <param name="args">Values supplied to the composite format string; may be empty.</param>
    /// <param name="loggerLevel">Severity compared numerically with the configured minimum level.</param>
    internal void Notify(string hostName, string format, object[] args, LoggerLevel loggerLevel)
    {
        if (loggerLevel < LoggerHelper.MinLoggerLevel)
        {
            return;
        }

        LoggerItem loggerItem = LoggerHelper.loggerItemPool.TryDequeue(out LoggerItem? existItem) ? existItem : new LoggerItem();

        Thread currentThread = Thread.CurrentThread;

        loggerItem.hostName = hostName;
        loggerItem.format = format;
        loggerItem.args = args;
        loggerItem.loggerLevel = loggerLevel;
        loggerItem.currentDateTime = DateTime.Now;
        loggerItem.threadInfo.threadName = currentThread.Name!;
        loggerItem.threadInfo.threadId = currentThread.ManagedThreadId;

        Enqueue(loggerItem);
    }

    /// <summary>
    /// Selects or creates the category log file that should receive records for the supplied timestamp.
    /// </summary>
    /// <remarks>
    /// The initial selection scans the directory for today's highest numeric suffix. Subsequent selections reuse the
    /// current file until the day-of-month changes, the file disappears, or the tracked file size reaches the global
    /// maximum. A newly selected file's directory is created if needed.
    /// </remarks>
    /// <param name="fileInfo">Receives the selected file.</param>
    /// <param name="dateTime">Timestamp used to decide whether the current daily file remains eligible.</param>
    protected virtual void FileInitialize(out FileInfo fileInfo, DateTime dateTime)
    {
        while (true)
        {
            if (CanUseThisFile(dateTime))
            {
                fileInfo = currentFileInfo!;

                return;
            }

            currentFileSize = 0;

            CleanupExpiredFilesIfNeeded(dateTime);

            string fileName = FileNameGenerator();

            if (maxFileIndex <= 0)
            {
                DirectoryInfo directoryInfo = new(directoryName);

                if (directoryInfo.Exists == false)
                {
                    directoryInfo.Create();
                }

                FileBlock[] items = directoryInfo.EnumerateFiles().Select(i => new FileBlock(i)).ToArray();

                DateTime beginTime = new(dateTime.Year, dateTime.Month, dateTime.Day);

                maxFileIndex = items.Where(x => x.CreateTime == beginTime).OrderByDescending(x => x.Index).FirstOrDefault()?.Index ?? 1;

                maxFileIndex = maxFileIndex < 1 ? 1 : maxFileIndex;
            }

            currentFileInfo = fileInfo = new(Path.Combine(directoryName, $"{fileName}.{maxFileIndex}{LoggerHelper.LoggerFileExtension}"));

            if (currentFileInfo.Exists == false)
            {
                currentFileSize = 0;

                currentFileInfo.Directory?.Create();

                return;
            }

            if (currentFileInfo.Exists)
            {
                currentFileSize = currentFileInfo.Length;
            }

            if (currentFileSize >= LoggerHelper.MaxFileSize) // The existing file has reached the configured size limit.
            {
                maxFileIndex++;
            }
        }
    }

    #region write

    /// <summary>
    /// Serializes the pending queue into UTF-8 and appends the batch to the selected file.
    /// </summary>
    /// <param name="writeBuffer">Reusable byte buffer expanded as needed to hold the encoded batch.</param>
    /// <param name="charBuffer">Reusable character buffer passed to each queued item's formatter.</param>
    /// <param name="dateTime">Current pump time used when selecting a daily or rotated file.</param>
    /// <returns><see langword="false"/> when the queue is empty; otherwise, <see langword="true"/> after a non-empty queue was processed.</returns>
    /// <remarks>
    /// Invalid pooled items are skipped. A failed append is retained in an internal byte buffer for a later attempt;
    /// file I/O exceptions are therefore not propagated from this method. The return value indicates that work was
    /// attempted, not necessarily that all bytes reached disk.
    /// </remarks>
    internal bool Write(ref byte[] writeBuffer, ref char[] charBuffer, DateTime dateTime)
    {
        if (IsEmpty && hasWritenLength == 0)
        {
            return false;
        }

        FileInitialize(out FileInfo? fileInfo, dateTime);

        int offset = 0;

        if (hasWritenLength > 0)
        {
            TryResizeArray(ref writeBuffer, hasWritenLength);

            Buffer.BlockCopy(writeErrorContent, 0, writeBuffer, 0, hasWritenLength);

            offset += hasWritenLength;

            hasWritenLength = 0;
        }

        while (TryDequeue(out LoggerItem? loggerItem))
        {
            if (loggerItem.IsValid == false)
            {
                continue;
            }

            loggerItem.ToCharArray(ref charBuffer, out int charLength);

            loggerItem.Reset();

            LoggerHelper.loggerItemPool.Enqueue(loggerItem);

            TryResizeArray(ref writeBuffer, offset + charLength * 8 + LoggerHelper.NewLineBytes.Length);

            int byteCount = Encoding.UTF8.GetBytes(charBuffer, 0, charLength, writeBuffer, offset);

            offset += byteCount;

            Buffer.BlockCopy(LoggerHelper.NewLineBytes, 0, writeBuffer, offset, LoggerHelper.NewLineBytes.Length);

            offset += LoggerHelper.NewLineBytes.Length;
        }

        try
        {
            int bufferSize = GetBufferSize(offset);

            using FileStream fileStream = new(fileInfo.FullName, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete, bufferSize, FileOptions.SequentialScan);

            fileStream.Write(writeBuffer, 0, offset);

            currentFileSize += offset;
        }
        catch (DirectoryNotFoundException)
        {
            fileInfo.Directory?.Create();

            maxFileIndex = 1;

            currentFileSize = 0;

            TryResizeArray(ref writeErrorContent, offset);

            Buffer.BlockCopy(writeBuffer, 0, writeErrorContent, 0, hasWritenLength = offset);
        }
        catch (Exception)
        {
            TryResizeArray(ref writeErrorContent, offset);

            Buffer.BlockCopy(writeBuffer, 0, writeErrorContent, 0, hasWritenLength = offset);
        }

        return true;

        static void TryResizeArray(ref byte[] writeBuffer, int targetSize)
        {
            if (writeBuffer.Length > targetSize)
            {
                return;
            }

            int currentSize = writeBuffer.Length < 256 ? 256 : writeBuffer.Length;

            while (currentSize < targetSize)
            {
                currentSize *= 2;
            }

            Array.Resize(ref writeBuffer, currentSize);
        }

        static int GetBufferSize(int offset)
        {
            const int DEFAULT_SIZE = 4096;

            int size = DEFAULT_SIZE;

            while (size < offset)
            {
                size = size << 1;
            }

            return size;
        }
    }

    /// <summary>
    /// Determines whether the previously selected file can still be appended to for the supplied date.
    /// </summary>
    /// <param name="dateTime">Timestamp whose day-of-month is compared with the current file state.</param>
    /// <returns><see langword="true"/> when the current file can be reused; otherwise, <see langword="false"/> to select another file.</returns>
    private bool CanUseThisFile(DateTime dateTime)
    {
        if (currentFileInfo is null)
        {
            return false;
        }

        if (currentDataTimeDate != dateTime.Date)
        {
            currentDataTimeDate = dateTime.Date;

            maxFileIndex = 1;

            return false;
        }

        currentFileInfo.Refresh();

        if (currentFileInfo.Exists == false)
        {
            currentFileSize = 0;

            return true;
        }

        if (currentFileSize >= LoggerHelper.MaxFileSize)
        {
            maxFileIndex++;
            return false; // Select a new file after the current file reaches the configured size limit.
        }

        return true;
    }

    /// <summary>
    /// Obtains the base name used when composing a new daily or rotated log-file path.
    /// </summary>
    /// <returns>The callback result with a trailing <c>.log</c> removed, or today's date when no callback exists.</returns>
    private string FileNameGenerator()
    {
        if (logFileNameGenerator is not null)
        {
            string fileName = logFileNameGenerator();

            return fileName.EndsWith(LoggerHelper.LoggerFileExtension, StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(fileName) : fileName;
        }

        return $"{DateTime.Now:yyyy-MM-dd}";
    }

    #endregion

    /// <summary>Runs retention cleanup at most once per date when retention is enabled.</summary>
    /// <param name="dateTime">The date used to decide whether cleanup is due and calculate the cutoff.</param>
    private void CleanupExpiredFilesIfNeeded(DateTime dateTime)
    {
        int retentionDays = LoggerHelper.RecordDay;

        if (retentionDays <= 0 || lastRetentionCleanupDate == dateTime.Date)
        {
            return;
        }

        CleanupExpiredLogFiles(directoryName, dateTime, retentionDays);

        lastRetentionCleanupDate = dateTime.Date;
    }

    /// <summary>
    /// Removes log files older than the configured retention period from a directory.
    /// </summary>
    /// <param name="directoryPath">The directory containing rotated log files.</param>
    /// <param name="dateTime">The reference date used to calculate the retention cutoff.</param>
    /// <param name="retentionDays">The maximum number of days that a log file is retained.</param>
    internal static void CleanupExpiredLogFiles(string directoryPath, DateTime dateTime, int retentionDays)
    {
        if (retentionDays <= 0)
        {
            return;
        }

        DirectoryInfo directoryInfo = new(directoryPath);
        if (!directoryInfo.Exists)
        {
            return;
        }

        long cutoffTicks = dateTime.Date.ToUniversalTime().Ticks - retentionDays * TimeSpan.TicksPerDay;
        DateTime cutoffUtc = new(Math.Max(0, cutoffTicks), DateTimeKind.Utc);

        foreach (FileInfo fileInfo in directoryInfo.EnumerateFiles("*", SearchOption.TopDirectoryOnly))
        {
            if (!HasLoggerRotationSuffix(fileInfo.Name))
            {
                continue;
            }

            if (fileInfo.LastWriteTimeUtc < cutoffUtc)
            {
                fileInfo.Delete();
            }
        }
    }

    /// <summary>Checks whether a file name ends in a positive rotation index and the log extension.</summary>
    /// <param name="fileName">The file name to examine.</param>
    /// <returns>True for a recognized rotated log filename; otherwise false.</returns>
    private static bool HasLoggerRotationSuffix(string fileName)
    {
        int extensionStart = fileName.Length - LoggerHelper.LoggerFileExtension.Length;
        if (extensionStart <= 1 || string.Compare(fileName, extensionStart, LoggerHelper.LoggerFileExtension, 0, LoggerHelper.LoggerFileExtension.Length, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return false;
        }

        int indexSeparator = fileName.LastIndexOf('.', extensionStart - 1);
        return indexSeparator > 0 && int.TryParse(fileName.Substring(indexSeparator + 1, extensionStart - indexSeparator - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int fileIndex) && fileIndex > 0;
    }

    /// <summary>
    /// Holds the parsed date and rotation index for an existing file in a category directory.
    /// </summary>
    private class FileBlock
    {
        /// <summary>
        /// Gets the file whose name was inspected.
        /// </summary>
        public readonly FileInfo FileInfo;

        /// <summary>
        /// Parses the expected date.index.extension naming pattern when present.
        /// </summary>
        /// <param name="fileInfo">Existing file metadata to inspect.</param>
        public FileBlock(FileInfo fileInfo)
        {
            FileInfo = fileInfo;
            string[] Splits = FileInfo.Name.Split('.');

            if (Splits.Length != 3)
            {
                return;
            }

            CreateTime = DateTime.TryParse(Splits[0], out DateTime dd) ? dd : DateTime.MaxValue;

            CreateTime = new DateTime(CreateTime.Year, CreateTime.Month, CreateTime.Day);

            Index = int.TryParse(Splits[1], out int index) ? index : -1;
        }

        /// <summary>
        /// Gets the date encoded in the file name, or <see cref="DateTime.MaxValue"/> when parsing fails.
        /// </summary>
        public DateTime CreateTime;

        /// <summary>
        /// Gets the numeric rotation suffix, or a negative value when the suffix is invalid.
        /// </summary>
        public int Index;
    }
}

/// <summary>
/// Specializes <see cref="LoggerWriter"/> to append to one caller-specified file without category rotation.
/// </summary>
[DebuggerDisplay("{targetFileInfo?.FullName}")]
internal class TargetFileLoggerWriter : LoggerWriter
{
    /// <summary>
    /// File that receives every record queued by this writer.
    /// </summary>
    private readonly FileInfo targetFileInfo;

    /// <summary>
    /// Creates a direct-file writer and ensures the target directory exists.
    /// </summary>
    /// <param name="fileInfo">Target file to which queued messages will be appended.</param>
    public TargetFileLoggerWriter(FileInfo fileInfo)
        : base(null!, null)
    {
        (targetFileInfo = fileInfo).Directory?.Create();
    }

    /// <summary>
    /// Returns the configured target file without applying daily naming or size-based rotation.
    /// </summary>
    /// <param name="fileInfo">Receives the fixed target file.</param>
    /// <param name="dateTime">Unused for a fixed-file writer.</param>
    protected override void FileInitialize(out FileInfo fileInfo, DateTime dateTime)
    {
        fileInfo = targetFileInfo!;
    }
}
