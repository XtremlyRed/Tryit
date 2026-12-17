using System.ComponentModel;
using System.Runtime.CompilerServices;
using Tryit.Logger.Internals;

namespace Tryit;

/// <summary>
/// Creates and caches loggers associated with host identities, categories, or explicit files.
/// </summary>
/// <remarks>
/// Category loggers share a writer per category and use the host/category pair as their logger identity.
/// File-targeted loggers use a host/file-path identity and write directly to the requested file.
/// Messages from either kind of logger are queued for asynchronous processing by the Logger subsystem.
/// </remarks>
public static class LoggerFactory
{
    /// <summary>
    /// Gets the cached logger for the combination of the host identity and the specified category.
    /// </summary>
    /// <typeparam name="T">The type of the host value used to derive the log record's host label.</typeparam>
    /// <param name="host">A non-null host object, type, or scalar value identifying the log source.</param>
    /// <param name="category">A non-empty category used to select the shared category writer and its configured directory.</param>
    /// <returns>The same cached <see cref="ILogger"/> for subsequent requests with the same host identity and category.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="category"/> is null, empty, or whitespace.</exception>
    public static ILogger GetLogger<T>(this T host, string category)
        where T : notnull
    {
        _ = host ?? throw new ArgumentNullException(nameof(host));

        _ = string.IsNullOrWhiteSpace(category) ? throw new ArgumentException("invalid category") : 0;

        return GetLogger(host, category, null);
    }

    /// <summary>
    /// Gets or creates a category logger and optionally supplies a generator for its log file base name.
    /// </summary>
    /// <remarks>
    /// The cache identity includes both the derived host label and the category. The first logger created
    /// for a category determines the writer and file-name generator used by that category's shared output.
    /// The generator is called when the writer selects a new or rotated file, not for each message.
    /// </remarks>
    /// <typeparam name="T">The type of the host value used to derive the log record's host label.</typeparam>
    /// <param name="host">A non-null host object, type, or scalar value identifying the log source.</param>
    /// <param name="category">A non-empty category used to select the shared writer and configured output directory.</param>
    /// <param name="logFileNameGanerator">
    /// An optional callback returning a file base name. A trailing <c>.log</c> extension is removed before
    /// the writer appends its rotation index and the final <c>.log</c> extension.
    /// </param>
    /// <returns>The cached or newly created logger for this host/category pair.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="host"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="category"/> is null, empty, or whitespace.</exception>
    public static ILogger GetLogger<T>(this T host, string category, Func<string>? logFileNameGanerator)
        where T : notnull
    {
        _ = host ?? throw new ArgumentNullException(nameof(host));

        _ = string.IsNullOrWhiteSpace(category) ? throw new ArgumentException("invalid category") : 0;

        GetHostName(host, out string? hostName);

        string identity = $"category:{hostName.Length}:{hostName}{category}";
        lock (LoggerHelper.LoggerMaps)
        {
            if (!LoggerHelper.LoggerMaps.TryGetValue(identity, out Logger.Internals.Logger? logger))
            {
                LoggerWriter loggerWriter = GetWriter(category, logFileNameGanerator);
                LoggerHelper.LoggerMaps[identity] = logger = new Tryit.Logger.Internals.Logger(hostName, loggerWriter);
            }

            return logger;
        }
    }

    /// <summary>
    /// Gets a logger that appends records directly to the specified file instead of a category directory.
    /// </summary>
    /// <remarks>
    /// The logger is cached by the derived host label and <see cref="FileInfo"/>. The target directory
    /// is created by the file writer when the logger is first requested.
    /// </remarks>
    /// <typeparam name="T">The type of the host value used to derive the log record's host label.</typeparam>
    /// <param name="host">A non-null host object, type, or scalar value identifying the log source.</param>
    /// <param name="fileInfo">The target log file; its full path participates in the logger cache identity.</param>
    /// <returns>The cached or newly created logger for this host and target file.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="host"/> or <paramref name="fileInfo"/> is null.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static ILogger GetLogger<T>(this T host, FileInfo fileInfo)
        where T : notnull
    {
        _ = host ?? throw new ArgumentNullException(nameof(host));

        _ = fileInfo ?? throw new ArgumentNullException(nameof(fileInfo));

        GetHostName(host, out string? hostName);

        string identity = $"file:{hostName.Length}:{hostName}{fileInfo.FullName}";
        lock (LoggerHelper.LoggerMaps)
        {
            if (!LoggerHelper.LoggerMaps.TryGetValue(identity, out Logger.Internals.Logger? logger))
            {
                TargetFileLoggerWriter loggerWriter = new(fileInfo);
                LoggerHelper.LoggerMaps[identity] = logger = new Tryit.Logger.Internals.Logger(hostName, loggerWriter);
            }

            return logger;
        }
    }

    /// <summary>
    /// Gets the shared writer for a category, creating it from the configured directory if necessary.
    /// </summary>
    /// <param name="category">The category used both as the writer-cache key and configuration key.</param>
    /// <param name="logFileNameGanerator">The optional file-name callback used when a new writer is created.</param>
    /// <returns>The cached or newly created category writer.</returns>
    private static LoggerWriter GetWriter(string category, Func<string>? logFileNameGanerator)
    {
        lock (LoggerHelper.LoggerWriterMaps)
        {
            if (!LoggerHelper.LoggerWriterMaps.TryGetValue(category, out LoggerWriter? loggerWriter))
            {
                string directoryName = LoggerHelper.LoggerConfiguration.Read(category, Path.Combine("..", "logs", category));
                LoggerHelper.LoggerWriterMaps[category] = loggerWriter = new LoggerWriter(directoryName, logFileNameGanerator);
            }

            return loggerWriter;
        }
    }

    /// <summary>
    /// Converts the supplied host value into the label stored in each log record.
    /// </summary>
    /// <typeparam name="T">The host value type.</typeparam>
    /// <param name="host">The non-null host object to identify.</param>
    /// <param name="hostName">Receives the host string, numeric value, type name, or runtime type name.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetHostName<T>(T host, out string hostName)
        where T : notnull
    {
        _ = host ?? throw new ArgumentNullException(nameof(host));

        hostName = host switch
        {
            string hostString => hostString!,
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => host.ToString()!,
            Type type => type.Name!,
            _ => host?.GetType()?.Name! ?? "unknown",
        };
    }
}
