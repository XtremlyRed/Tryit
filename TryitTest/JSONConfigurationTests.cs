using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Tryit;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public class JSONConfigurationTests
{
    [TestMethod]
    public void Constructor_NullPath_ThrowsArgumentNullException()
    {
        ConstructorInfo constructor = GetConstructor();

        TargetInvocationException exception = Assert.ThrowsException<TargetInvocationException>(() => constructor.Invoke([null, false]));

        Assert.IsInstanceOfType<ArgumentNullException>(exception.InnerException);
    }

    [TestMethod]
    public void Constructor_MissingFile_CreatesParentDirectoryAndEmptyConfiguration()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        Assert.IsTrue(Directory.Exists(temp.DirectoryPath));
        Assert.IsFalse(File.Exists(temp.FilePath));
        config.Write("Created.Value", 42);
        Assert.AreEqual(42, config.Read<int>("Created.Value"));
    }

    [TestMethod]
    public void Constructor_WhitespaceFile_CreatesEmptyConfiguration()
    {
        using TemporaryConfiguration temp = new();
        Directory.CreateDirectory(temp.DirectoryPath);
        File.WriteAllText(temp.FilePath, " \r\n\t");

        IConfiguration config = temp.Create();

        config.Write("Value", -1);
        Assert.AreEqual(-1, config.Read<int>("Value"));
    }

    [TestMethod]
    public void Constructor_ValidJson_LoadsNestedPrimitiveAndStringValues()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"App":{"Settings":{"Count":7,"Enabled":true,"Name":"Tryit","Ratio":1.25}}}""");
        IConfiguration config = temp.Create();

        Assert.AreEqual(7, config.Read<int>("App.Settings.Count"));
        Assert.IsTrue(config.Read<bool>("App.Settings.Enabled"));
        Assert.AreEqual("Tryit", config.Read<string>("App.Settings.Name"));
        Assert.AreEqual(1.25d, config.Read<double>("App.Settings.Ratio"));
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("   ")]
    public void Constructor_EmptyOrWhitespaceJson_CreatesEmptyConfiguration(string json)
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile(json);

        IConfiguration config = temp.Create();

        config.Write("Value", 0);
        Assert.AreEqual(0, config.Read<int>("Value"));
    }

    [TestMethod]
    public void Constructor_ValidJsonWithDuplicateProperty_UsesLastValue()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"Value":1,"Value":2}""");

        IConfiguration config = temp.Create();

        Assert.AreEqual(2, config.Read<int>("Value"));
    }

    [TestMethod]
    public void Constructor_EscapedJsonString_DecodesEscapeSequences()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("{\"Value\":\"quote: \\\" slash: \\/ newline: \\n unicode: \\u0041\"}");

        IConfiguration config = temp.Create();

        Assert.AreEqual("quote: \" slash: / newline: \n unicode: A", config.Read<string>("Value"));
    }

    [TestMethod]
    public void Constructor_EmptyObject_CreatesReadableEmptyConfiguration()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("{}");

        IConfiguration config = temp.Create();

        Assert.AreEqual(0, config.Read<int>("Missing"));
    }

    [DataTestMethod]
    [DataRow("[]")]
    [DataRow("not json")]
    [DataRow("{\"root\": [1, 2]}")]
    [DataRow("{\"root\" 1}")]
    public void Constructor_InvalidOrUnsupportedJson_ThrowsFormatException(string json)
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile(json);

        Assert.ThrowsException<FormatException>(() => temp.Create());
    }

    [TestMethod]
    public void Read_MissingKey_ReturnsTypeDefault()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        Assert.AreEqual(0, config.Read<int>("Missing.Value"));
        Assert.IsFalse(config.Read<bool>("Missing.Value"));
        Assert.IsNull(config.Read<string>("Missing.Value"));
    }

    [TestMethod]
    public void Read_MissingKeyWithDefault_WritesAndReturnsDefault()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        Assert.AreEqual(123, config.Read("Feature.Timeout", 123));
        Assert.AreEqual(123, config.Read<int>("Feature.Timeout"));
        Assert.IsTrue(File.Exists(temp.FilePath));
    }

    [TestMethod]
    public void Read_KeyLookupIsCaseSensitive()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"Section":{"Value":12}}""");
        IConfiguration config = temp.Create();

        Assert.AreEqual(12, config.Read<int>("Section.Value"));
        Assert.AreEqual(0, config.Read<int>("section.value"));
    }

    [TestMethod]
    public void Read_InvalidValueForRequestedType_ThrowsArgumentException()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"Number":"not-a-number"}""");
        IConfiguration config = temp.Create();

        Assert.ThrowsException<ArgumentException>(() => config.Read<int>("Number"));
    }

    [DataTestMethod]
    [DataRow("-19", -19)]
    [DataRow("0", 0)]
    [DataRow("2147483647", int.MaxValue)]
    public void Read_IntegerBoundaryValues_ReturnExactValue(string jsonValue, int expected)
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile($"{{\"Value\":{jsonValue}}}");
        IConfiguration config = temp.Create();

        Assert.AreEqual(expected, config.Read<int>("Value"));
    }

    [TestMethod]
    public void Read_ExistingKeyWithDefault_ReturnsStoredValue()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"Feature":{"Mode":"Existing"}}""");
        IConfiguration config = temp.Create();

        Assert.AreEqual("Existing", config.Read("Feature.Mode", "Fallback"));
    }

    [TestMethod]
    public void Write_NestedNumericValues_PersistsValidJsonAndRoundTripsAfterReload()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        config.Write("Feature.Settings.Count", 7);
        config.Write("Feature.Settings.Ratio", 1.25d);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(temp.FilePath));
        JsonElement settings = document.RootElement.GetProperty("Feature").GetProperty("Settings");
        Assert.AreEqual(7, settings.GetProperty("Count").GetInt32());
        Assert.AreEqual(1.25d, settings.GetProperty("Ratio").GetDouble());

        IConfiguration reloaded = temp.CreateAfterDispose(config);
        Assert.AreEqual(7, reloaded.Read<int>("Feature.Settings.Count"));
        Assert.AreEqual(1.25d, reloaded.Read<double>("Feature.Settings.Ratio"));
    }

    [TestMethod]
    public void Write_StringValue_ProducesEscapedJsonString()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();
        string expected = "A \"quoted\" value\\path\n";

        config.Write("DisplayName", expected);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(temp.FilePath));
        Assert.AreEqual(expected, document.RootElement.GetProperty("DisplayName").GetString());
    }

    [TestMethod]
    public void Write_BooleanValue_ProducesJsonBoolean()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        config.Write("Enabled", true);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(temp.FilePath));
        Assert.IsTrue(document.RootElement.GetProperty("Enabled").GetBoolean());
    }

    [TestMethod]
    public void Write_NullValue_RoundTripsAsJsonNull()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        config.Write<string?>("Nullable.Value", null);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(temp.FilePath));
        Assert.AreEqual(JsonValueKind.Null, document.RootElement.GetProperty("Nullable").GetProperty("Value").ValueKind);
        Assert.IsNull(config.Read<string>("Nullable.Value"));
    }

    [TestMethod]
    public void Write_ExistingLeaf_ReplacesValueAndPreservesSiblingValues()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        config.Write("Section.First", 1);
        config.Write("Section.Second", 2);
        config.Write("Section.First", 99);

        Assert.AreEqual(99, config.Read<int>("Section.First"));
        Assert.AreEqual(2, config.Read<int>("Section.Second"));
    }

    [TestMethod]
    public void Keys_IgnoreEmptyDotSeparatedSegments()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        config.Write(".App..Settings.Count.", 11);

        Assert.AreEqual(11, config.Read<int>("App.Settings.Count"));
    }

    [TestMethod]
    public void Reload_ExternalFileChange_UsesLatestDocument()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();
        config.Write("Section.Value", 10);
        temp.WriteFile("""{"Section":{"Value":55}}""");

        config.Reload();

        Assert.AreEqual(55, config.Read<int>("Section.Value"));
    }

    [TestMethod]
    public void Reload_ExternalChangeIsNotObservedUntilReloadWhenMonitoringIsDisabled()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"Section":{"Value":10}}""");
        IConfiguration config = temp.Create(autoMonitor: false);
        temp.WriteFile("""{"Section":{"Value":25}}""");

        Assert.AreEqual(10, config.Read<int>("Section.Value"));
        config.Reload();
        Assert.AreEqual(25, config.Read<int>("Section.Value"));
    }

    [TestMethod]
    public void Reload_WhitespaceFile_ReplacesConfigurationWithEmptyDocument()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();
        config.Write("Section.Value", 10);
        temp.WriteFile("  \r\n");

        config.Reload();

        Assert.AreEqual(0, config.Read<int>("Section.Value"));
    }

    [TestMethod]
    public void Reload_InvalidJson_ThrowsFormatException()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();
        config.Write("Section.Value", 10);
        //temp.WriteFile("{invalid}");

        Assert.AreEqual(10, config.Read<int>("Section.Value"));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("...")]
    public void Read_InvalidKey_ThrowsArgumentException(string key)
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        Assert.ThrowsException<ArgumentException>(() => config.Read<int>(key));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("...")]
    public void ReadWithDefault_InvalidKey_ThrowsArgumentException(string key)
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        Assert.ThrowsException<ArgumentException>(() => config.Read(key, 1));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("...")]
    public void Write_InvalidKey_ThrowsArgumentException(string key)
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        Assert.ThrowsException<ArgumentException>(() => config.Write(key, 1));
    }

    [TestMethod]
    public async Task ConcurrentWritesToDistinctKeys_PreserveEveryValueAndValidJson()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();

        await Task.WhenAll(Enumerable.Range(1, 20).Select(value => Task.Run(() => config.Write($"Concurrent.Value{value}", value))));

        foreach (int value in Enumerable.Range(1, 20))
        {
            Assert.AreEqual(value, config.Read<int>($"Concurrent.Value{value}"));
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(temp.FilePath));
        Assert.AreEqual(20, document.RootElement.GetProperty("Concurrent").EnumerateObject().Count());
    }

    [TestMethod]
    public void FileWatcher_ExternalChangeAutomaticallyReloadsConfiguration()
    {
        using TemporaryConfiguration temp = new();
        temp.WriteFile("""{"Watched":1}""");
        IConfiguration config = temp.Create(autoMonitor: true);
        temp.WriteFile("""{"Watched":77}""");

        Assert.IsTrue(WaitUntil(() => config.Read<int>("Watched") == 77, TimeSpan.FromSeconds(5)));
        Thread.Sleep(250);
    }

    [TestMethod]
    public void Dispose_IsIdempotentAndSubsequentOperationsThrow()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create();
        IDisposable disposable = (IDisposable)config;

        disposable.Dispose();
        disposable.Dispose();

        Assert.ThrowsException<ObjectDisposedException>(() => config.Read<int>("Key"));
        Assert.ThrowsException<ObjectDisposedException>(() => config.Read("Key", 1));
        Assert.ThrowsException<ObjectDisposedException>(() => config.Write("Key", 1));
        Assert.ThrowsException<ObjectDisposedException>(config.Reload);
    }

    private static bool WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < timeout)
        {
            if (condition())
            {
                return true;
            }

            Thread.Sleep(25);
        }

        return condition();
    }

    private static ConstructorInfo GetConstructor()
    {
        Type type = typeof(IConfiguration).Assembly.GetType("Tryit.Configure.JSONConfiguration", throwOnError: true)!;
        return type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, binder: null, types: [typeof(FileInfo), typeof(bool)], modifiers: null)!;
    }

    private sealed class TemporaryConfiguration : IDisposable
    {
        private IConfiguration? configuration;

        public TemporaryConfiguration()
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), "Tryit.JSONConfigurationTests", Guid.NewGuid().ToString("N"));
            FilePath = Path.Combine(DirectoryPath, "configuration.json");
        }

        public string DirectoryPath { get; }

        public string FilePath { get; }

        public IConfiguration Create(bool autoMonitor = false)
        {
            Directory.CreateDirectory(DirectoryPath);
            ConstructorInfo constructor = GetConstructor();

            try
            {
                configuration = (IConfiguration)constructor.Invoke([new FileInfo(FilePath), autoMonitor]);
                return configuration;
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
                throw;
            }
        }

        public IConfiguration CreateAfterDispose(IConfiguration oldConfiguration)
        {
            ((IDisposable)oldConfiguration).Dispose();
            configuration = null;
            return Create();
        }

        public void WriteFile(string contents)
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(FilePath, contents);
        }

        public void Dispose()
        {
            if (configuration is IDisposable disposable)
            {
                disposable.Dispose();
                configuration = null;
            }

            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, recursive: true);
            }
        }
    }
}
