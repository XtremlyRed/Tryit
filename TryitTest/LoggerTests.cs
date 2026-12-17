using System.Reflection;
using Tryit;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public sealed class LoggerTests
{
    private static readonly Assembly CoreAssembly = typeof(LoggerFactory).Assembly;

    [TestMethod]
    public void GetLogger_CategoryOverload_ReturnsCachedInstanceForSameHostAndCategory()
    {
        string host = $"logger-host-{Guid.NewGuid():N}";
        string category = $"category-{Guid.NewGuid():N}";

        ILogger first = host.GetLogger(category);
        ILogger second = host.GetLogger(category);

        Assert.AreSame(first, second);
    }

    [TestMethod]
    public void GetLogger_CategoryOverload_SeparatesCategoriesForSameHost()
    {
        string host = $"logger-host-{Guid.NewGuid():N}";

        ILogger first = host.GetLogger($"category-a-{Guid.NewGuid():N}");
        ILogger second = host.GetLogger($"category-b-{Guid.NewGuid():N}");

        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void GetLogger_CategoryAndFileOverloads_UseDistinctCacheEntries()
    {
        using TemporaryDirectory temp = new();
        string host = $"cache-collision-host-{Guid.NewGuid():N}";
        FileInfo fileInfo = new(Path.Combine(temp.Path, "same-identity.log"));

        ILogger categoryLogger = host.GetLogger(fileInfo.FullName);
        ILogger fileLogger = host.GetLogger(fileInfo);

        Assert.AreNotSame(categoryLogger, fileLogger);
    }

    [TestMethod]
    public void GetLogger_FileOverload_CachesByHostAndFullFilePath()
    {
        using TemporaryDirectory temp = new();
        string host = $"logger-host-{Guid.NewGuid():N}";
        FileInfo firstFileInfo = new(Path.Combine(temp.Path, "first.log"));
        FileInfo equivalentFileInfo = new(Path.Combine(temp.Path, ".", "first.log"));

        ILogger first = host.GetLogger(firstFileInfo);
        ILogger same = host.GetLogger(equivalentFileInfo);
        ILogger otherFile = host.GetLogger(new FileInfo(Path.Combine(temp.Path, "second.log")));
        ILogger otherHost = $"other-{Guid.NewGuid():N}".GetLogger(firstFileInfo);

        Assert.AreSame(first, same);
        Assert.AreNotSame(first, otherFile);
        Assert.AreNotSame(first, otherHost);
    }

    [TestMethod]
    public void GetLogger_CategoryOverload_RejectsNullHostAndInvalidCategory()
    {
        Assert.ThrowsException<ArgumentNullException>(() => LoggerFactory.GetLogger<string>(null!, "category"));
        Assert.ThrowsException<ArgumentException>(() => "host".GetLogger((string)null!));
        Assert.ThrowsException<ArgumentException>(() => "host".GetLogger(string.Empty));
        Assert.ThrowsException<ArgumentException>(() => "host".GetLogger(" \t"));
    }

    [TestMethod]
    public void GetLogger_FileOverload_RejectsNullHostAndFileInfo()
    {
        Assert.ThrowsException<ArgumentNullException>(() => LoggerFactory.GetLogger<string>(null!, new FileInfo("log.log")));
        Assert.ThrowsException<ArgumentNullException>(() => LoggerFactory.GetLogger("host", (FileInfo)null!));
    }

    [TestMethod]
    public async Task GetLogger_ConcurrentSameKeyCalls_ReturnOneLoggerInstance()
    {
        string host = $"concurrent-host-{Guid.NewGuid():N}";
        string category = $"concurrent-category-{Guid.NewGuid():N}";

        ILogger[] loggers = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(() => host.GetLogger(category))));

        Assert.IsTrue(loggers.All(logger => ReferenceEquals(loggers[0], logger)));
    }

    [TestMethod]
    public void LoggerItem_ToCharArray_FormatsEverySeverityAndMetadata()
    {
        foreach (LoggerLevel level in Enum.GetValues<LoggerLevel>())
        {
            object item = CreateLoggerItem(hostName: "TestHost", format: "Value: {0}", args: [42], level: level, timestamp: new DateTime(2024, 1, 2, 3, 4, 5, 6), threadName: "unit-thread", threadId: 17);

            (string text, _) = FormatLoggerItem(item, new char[8]);

            Assert.IsTrue(text.StartsWith("03:04:05.006,", StringComparison.Ordinal), text);
            Assert.IsTrue(text.Contains($",{level, 5},unit-thread,TestHost,Value: 42", StringComparison.Ordinal), text);
        }
    }

    [TestMethod]
    public void LoggerItem_ToCharArray_UsesThreadIdWhenThreadNameIsMissing()
    {
        object item = CreateLoggerItem(hostName: "Host", format: "message", args: [], level: LoggerLevel.Info, timestamp: new DateTime(2024, 2, 3, 4, 5, 6, 7), threadName: null, threadId: 9);

        (string text, _) = FormatLoggerItem(item, new char[1]);

        Assert.IsTrue(text.Contains(",09,Host,message", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void LoggerItem_ToCharArray_UsesFormatErrorFallbackForInvalidCompositeFormat()
    {
        object item = CreateLoggerItem(hostName: "Host", format: "Value {1}", args: ["only-one"], level: LoggerLevel.Error, timestamp: DateTime.Today, threadName: "test", threadId: 1);

        (string text, _) = FormatLoggerItem(item, new char[1]);

        Assert.IsTrue(text.EndsWith("[ FormatError ] Value {1} only-one", StringComparison.Ordinal), text);
    }

    [TestMethod]
    public void LoggerItem_ToCharArray_ExpandsDestinationBufferForLongMessages()
    {
        string message = new('x', 4096);
        object item = CreateLoggerItem(hostName: "Host", format: "{0}", args: [message], level: LoggerLevel.Info, timestamp: DateTime.Today, threadName: "test", threadId: 1);

        (string text, char[] buffer) = FormatLoggerItem(item, new char[1]);

        Assert.IsTrue(buffer.Length >= text.Length);
        Assert.IsTrue(text.EndsWith(message, StringComparison.Ordinal));
    }

    [TestMethod]
    public void LoggerItem_IsValid_AllowsEmptyHostAndMessage()
    {
        object item = CreateLoggerItem(hostName: string.Empty, format: string.Empty, args: [], level: LoggerLevel.Info, timestamp: DateTime.Today, threadName: null, threadId: 1);

        Assert.IsTrue((bool)GetProperty(item.GetType(), "IsValid").GetValue(item)!);
    }

    [TestMethod]
    public void LoggerItem_Reset_ClearsMessageAndThreadState()
    {
        object item = CreateLoggerItem(hostName: "Host", format: "message", args: [1], level: LoggerLevel.Fatal, timestamp: DateTime.Now, threadName: "thread", threadId: 123);

        GetMethod(item.GetType(), "Reset").Invoke(item, null);

        Assert.IsFalse((bool)GetProperty(item.GetType(), "IsValid").GetValue(item)!);
        Assert.IsNull(GetField(item.GetType(), "hostName").GetValue(item));
        Assert.IsNull(GetField(item.GetType(), "format").GetValue(item));
        Assert.AreEqual(LoggerLevel.Info, GetField(item.GetType(), "loggerLevel").GetValue(item));
        Assert.AreEqual(DateTime.MinValue, GetField(item.GetType(), "currentDateTime").GetValue(item));
    }

    [TestMethod]
    public void LoggerWriter_RetriesFailedBatchWhenQueueIsEmpty()
    {
        using TemporaryDirectory temp = new();
        Type writerType = GetInternalType("Tryit.Logger.Internals.LoggerWriter");
        object writer = Activator.CreateInstance(
            writerType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            args: [temp.Path, (Func<string>)(() => "retry")],
            culture: null)!;
        byte[] content = System.Text.Encoding.UTF8.GetBytes("retry-token");
        GetField(writerType, "writeErrorContent").SetValue(writer, content);
        GetField(writerType, "hasWritenLength").SetValue(writer, content.Length);
        object?[] parameters = [new byte[16], new char[16], DateTime.Now];

        bool wrote = (bool)GetMethod(writerType, "Write").Invoke(writer, parameters)!;

        Assert.IsTrue(wrote);
        Assert.AreEqual("retry-token", File.ReadAllText(Path.Combine(temp.Path, "retry.1.log")));
    }

    [TestMethod]
    public void LoggerWriter_CleanupExpiredLogFiles_DeletesExpiredRotatedLogsOnly()
    {
        using TemporaryDirectory temp = new();
        DateTime today = new(2025, 6, 20, 0, 0, 0, DateTimeKind.Local);
        string expiredPath = Path.Combine(temp.Path, "2025-06-01.1.log");
        string expiredCustomPath = Path.Combine(temp.Path, "custom.name.2.log");
        string recentPath = Path.Combine(temp.Path, "2025-06-19.1.log");
        string unrelatedPath = Path.Combine(temp.Path, "notes.log");
        File.WriteAllText(expiredPath, "expired");
        File.WriteAllText(expiredCustomPath, "expired custom");
        File.WriteAllText(recentPath, "recent");
        File.WriteAllText(unrelatedPath, "unrelated");
        File.SetLastWriteTimeUtc(expiredPath, today.AddDays(-10).ToUniversalTime());
        File.SetLastWriteTimeUtc(expiredCustomPath, today.AddDays(-10).ToUniversalTime());
        File.SetLastWriteTimeUtc(recentPath, today.AddDays(-1).ToUniversalTime());
        File.SetLastWriteTimeUtc(unrelatedPath, today.AddDays(-30).ToUniversalTime());
        MethodInfo cleanup = GetInternalType("Tryit.Logger.Internals.LoggerWriter").GetMethod("CleanupExpiredLogFiles", BindingFlags.Static | BindingFlags.NonPublic)!;

        cleanup.Invoke(null, [temp.Path, today, 7]);

        Assert.IsFalse(File.Exists(expiredPath));
        Assert.IsFalse(File.Exists(expiredCustomPath));
        Assert.IsTrue(File.Exists(recentPath));
        Assert.IsTrue(File.Exists(unrelatedPath));
    }

    [TestMethod]
    public void LoggerWriter_CleanupExpiredLogFiles_NonPositiveRetentionDisablesDeletion()
    {
        using TemporaryDirectory temp = new();
        DateTime today = new(2025, 6, 20, 0, 0, 0, DateTimeKind.Local);
        string logPath = Path.Combine(temp.Path, "2025-06-01.1.log");
        File.WriteAllText(logPath, "keep");
        File.SetLastWriteTimeUtc(logPath, today.AddDays(-30).ToUniversalTime());
        MethodInfo cleanup = GetInternalType("Tryit.Logger.Internals.LoggerWriter").GetMethod("CleanupExpiredLogFiles", BindingFlags.Static | BindingFlags.NonPublic)!;

        cleanup.Invoke(null, [temp.Path, today, 0]);

        Assert.IsTrue(File.Exists(logPath));
    }

    [TestMethod]
    public void LoggerWriter_RotatesWhenFullDateChangesWithSameDayOfMonth()
    {
        using TemporaryDirectory temp = new();
        Type writerType = GetInternalType("Tryit.Logger.Internals.LoggerWriter");
        object writer = Activator.CreateInstance(
            writerType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            args: [temp.Path, (Func<string>)(() => "date")],
            culture: null)!;
        object?[] initializeParameters = [null, new DateTime(2024, 1, 15)];

        GetMethod(writerType, "FileInitialize").Invoke(writer, initializeParameters);
        bool canReuse = (bool)GetMethod(writerType, "CanUseThisFile").Invoke(writer, [new DateTime(2025, 2, 15)])!;

        Assert.IsFalse(canReuse);
    }

    [TestMethod]
    public async Task Logger_FileTarget_WritesFormattedMessagesAtConfiguredLevels()
    {
        using TemporaryDirectory temp = new();
        string host = $"file-host-{Guid.NewGuid():N}";
        string path = Path.Combine(temp.Path, "application.log");
        ILogger logger = host.GetLogger(new FileInfo(path));
        LoggerLevel minimumLevel = GetLoggerMinimumLevel();

        logger.Trace("trace-token");
        logger.Debug("debug-token");
        logger.Info("info-token {0}", "formatted");
        logger.Warn("warn-token");
        logger.Error("error-token");
        logger.Fatal("fatal-token");
        logger.Log(LoggerLevel.Warn, "log-overload-token");

        (LoggerLevel Level, string Token)[] logCases =
        [
            (LoggerLevel.Trace, "trace-token"),
            (LoggerLevel.Debug, "debug-token"),
            (LoggerLevel.Info, "info-token formatted"),
            (LoggerLevel.Warn, "warn-token"),
            (LoggerLevel.Error, "error-token"),
            (LoggerLevel.Fatal, "fatal-token"),
            (LoggerLevel.Warn, "log-overload-token"),
        ];
        string[] requiredTokens = logCases.Where(entry => entry.Level >= minimumLevel).Select(entry => entry.Token).ToArray();

        string content = await WaitForFileContentAsync(path, requiredTokens);

        foreach ((LoggerLevel level, string token) in logCases)
        {
            Assert.AreEqual(level >= minimumLevel, content.Contains(token, StringComparison.Ordinal), token);
        }

        Assert.IsTrue(content.Contains(host, StringComparison.Ordinal));
    }

    [TestMethod]
    public void Logger_CategoryWriter_UsesConfiguredDirectoryAndCustomFileName()
    {
        using TemporaryDirectory temp = new();
        string category = $"custom-file-category-{Guid.NewGuid():N}";
        IConfiguration configuration = ConfigurationFactory.GetConfiguration(Path.Combine("configs", "logger.json"));
        configuration.Write(category, temp.Path);
        Assert.AreEqual(Path.GetFullPath(temp.Path), Path.GetFullPath(configuration.Read<string>(category)));

        ILogger logger = $"custom-file-host-{Guid.NewGuid():N}".GetLogger(category, () => "custom-name.LOG");
        object loggerWriter = GetField(GetInternalType("Tryit.Logger.Internals.Logger"), "loggerWriter").GetValue(logger)!;
        object?[] parameters = [null, DateTime.Now];

        GetMethod(loggerWriter.GetType(), "FileInitialize").Invoke(loggerWriter, parameters);

        FileInfo fileInfo = (FileInfo)parameters[0]!;
        Assert.AreEqual("custom-name.1.log", fileInfo.Name);
        Assert.IsTrue(Path.GetFullPath(fileInfo.FullName).StartsWith(Path.GetFullPath(temp.Path), StringComparison.OrdinalIgnoreCase));
    }

    [TestMethod]
    public async Task Logger_FileTarget_PreservesUnicodeAndFormatsInvalidMessagesWithoutLosingThem()
    {
        using TemporaryDirectory temp = new();
        string path = Path.Combine(temp.Path, "unicode.log");
        ILogger logger = $"unicode-host-{Guid.NewGuid():N}".GetLogger(new FileInfo(path));

        logger.Info("你好, {0}!", "世界");
        logger.Info("invalid {1}", "argument");

        string content = await WaitForFileContentAsync(path, ["你好, 世界!", "[ FormatError ] invalid {1} argument"]);

        Assert.IsTrue(content.Contains("你好, 世界!", StringComparison.Ordinal));
        Assert.IsTrue(content.Contains("[ FormatError ] invalid {1} argument", StringComparison.Ordinal));
        Assert.IsTrue(content.EndsWith(Environment.NewLine, StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Logger_FileTarget_ConcurrentMessagesAreAllWrittenOnce()
    {
        using TemporaryDirectory temp = new();
        string path = Path.Combine(temp.Path, "concurrent.log");
        ILogger logger = $"write-host-{Guid.NewGuid():N}".GetLogger(new FileInfo(path));
        const int MessageCount = 80;

        await Task.WhenAll(Enumerable.Range(0, MessageCount).Select(i => Task.Run(() => logger.Info("concurrent-{0:D3}", i))));

        string[] expected = Enumerable.Range(0, MessageCount).Select(i => $"concurrent-{i:D3}").ToArray();
        string content = await WaitForFileContentAsync(path, expected);
        string[] lines = content.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        foreach (string token in expected)
        {
            Assert.AreEqual(1, lines.Count(line => line.Contains(token, StringComparison.Ordinal)), token);
        }
    }

    private static object CreateLoggerItem(string hostName, string format, object[] args, LoggerLevel level, DateTime timestamp, string? threadName, int threadId)
    {
        Type itemType = GetInternalType("Tryit.Logger.Internals.LoggerItem");
        object item = Activator.CreateInstance(itemType, nonPublic: true)!;
        GetField(itemType, "hostName").SetValue(item, hostName);
        GetField(itemType, "format").SetValue(item, format);
        GetField(itemType, "args").SetValue(item, args);
        GetField(itemType, "loggerLevel").SetValue(item, level);
        GetField(itemType, "currentDateTime").SetValue(item, timestamp);
        object threadInfo = GetField(itemType, "threadInfo").GetValue(item)!;
        GetField(threadInfo.GetType(), "threadName").SetValue(threadInfo, threadName);
        GetField(threadInfo.GetType(), "threadId").SetValue(threadInfo, threadId);
        return item;
    }

    private static (string Text, char[] Buffer) FormatLoggerItem(object item, char[] buffer)
    {
        object?[] parameters = [buffer, 0];
        GetMethod(item.GetType(), "ToCharArray").Invoke(item, parameters);
        char[] resultBuffer = (char[])parameters[0]!;
        int length = (int)parameters[1]!;
        return (new string(resultBuffer, 0, length), resultBuffer);
    }

    private static LoggerLevel GetLoggerMinimumLevel()
    {
        Type helperType = GetInternalType("Tryit.Logger.Internals.LoggerHelper");
        return (LoggerLevel)GetField(helperType, "MinLoggerLevel", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)!;
    }

    private static Type GetInternalType(string name)
    {
        return CoreAssembly.GetType(name, throwOnError: true)!;
    }

    private static FieldInfo GetField(Type type, string name, BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic)
    {
        return type.GetField(name, flags) ?? throw new MissingFieldException(type.FullName, name);
    }

    private static PropertyInfo GetProperty(Type type, string name)
    {
        return type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingMemberException(type.FullName, name);
    }

    private static MethodInfo GetMethod(Type type, string name)
    {
        return type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? throw new MissingMethodException(type.FullName, name);
    }

    private static async Task<string> WaitForFileContentAsync(string path, IReadOnlyCollection<string> expectedTokens)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        while (!timeout.IsCancellationRequested)
        {
            if (File.Exists(path))
            {
                string content = await File.ReadAllTextAsync(path, timeout.Token);
                if (expectedTokens.All(token => content.Contains(token, StringComparison.Ordinal)))
                {
                    return content;
                }
            }

            await Task.Delay(50, timeout.Token);
        }

        string finalContent = File.Exists(path) ? await File.ReadAllTextAsync(path) : "<log file was not created>";
        Assert.Fail($"The expected log messages were not written before timeout. File content: {finalContent}");
        return finalContent;
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TryitLoggerTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
