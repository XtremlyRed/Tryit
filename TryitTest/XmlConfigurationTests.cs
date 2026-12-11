using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using Tryit;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public class XmlConfigurationTests
{
    public sealed class XmlConfigurationTestValue
    {
        public int Number { get; set; }
        public string Text { get; set; } = string.Empty;
    }

    private static readonly string[] InvalidKeys = [null!, "", " ", "..."];

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("configuration.txt")]
    [DataRow("configuration.json")]
    [DataRow("configuration.xml.txt")]
    [DataRow("configuration")]
    public void ConfigurationFactory_InvalidFileName_ThrowsArgumentException(string fileName)
    {
        Assert.ThrowsException<ArgumentException>(() => ConfigurationFactory.GetConfiguration(fileName));
    }

    [DataTestMethod]
    [DataRow("configuration.xml")]
    [DataRow("configuration.XML")]
    [DataRow("configuration.Xml")]
    public void ConfigurationFactory_XmlExtension_CreatesConfiguration(string fileName)
    {
        string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, fileName);
        IConfiguration? first = null;
        Directory.CreateDirectory(directory);

        try
        {
            first = ConfigurationFactory.GetConfiguration(path, false);
            IConfiguration second = ConfigurationFactory.GetConfiguration(path, false);

            Assert.AreSame(first, second);
        }
        finally
        {
            if (first is IDisposable disposable)
            {
                disposable.Dispose();
            }

            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void Constructor_NullPath_ThrowsArgumentNullException()
    {
        Type type = GetXmlConfigurationType();
        ConstructorInfo constructor = GetConstructor(type);

        TargetInvocationException exception = Assert.ThrowsException<TargetInvocationException>(() => constructor.Invoke([null, false]));

        Assert.IsInstanceOfType<ArgumentNullException>(exception.InnerException);
    }

    [TestMethod]
    public void Constructor_MissingFile_CreatesEmptyRootAndAllowsReadWrite()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        Assert.IsFalse(File.Exists(temp.FilePath));
        Assert.AreEqual(42, config.Read<int>("Missing.Value", 42));
        Assert.IsTrue(File.Exists(temp.FilePath));
        Assert.AreEqual(42, config.Read<int>("Missing.Value"));

        XDocument document = XDocument.Load(temp.FilePath);
        Assert.AreEqual("root", document.Root?.Name.LocalName);
        Assert.IsNotNull(document.Root?.Element("missing")?.Element("value"));
    }

    [TestMethod]
    public void Constructor_WhitespaceFile_CreatesEmptyRootWithoutThrowing()
    {
        using TemporaryConfiguration temp = new();
        File.WriteAllText(temp.FilePath, "  \r\n\t", System.Text.Encoding.UTF8);

        IConfiguration config = temp.Create(false);

        Assert.AreEqual(-1, config.Read<int>("missing", -1));
    }

    [TestMethod]
    public void Constructor_MalformedXmlFile_ThrowsXmlException()
    {
        using TemporaryConfiguration temp = new();
        File.WriteAllText(temp.FilePath, "<root><broken></root>", System.Text.Encoding.UTF8);

        Assert.ThrowsException<XmlException>(() => temp.Create(false));
    }

    [TestMethod]
    public void Read_AndWrite_PrimitiveNestedValues_RoundTrip()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("App.Settings.MaxAttempts", 7);
        config.Write("App.Settings.Enabled", true);
        config.Write("App.Settings.Name", "Tryit");
        config.Write("App.Settings.Ratio", 1.25d);

        Assert.AreEqual(7, config.Read<int>("App.Settings.MaxAttempts"));
        Assert.AreEqual(true, config.Read<bool>("App.Settings.Enabled"));
        Assert.AreEqual("Tryit", config.Read<string>("App.Settings.Name"));
        Assert.AreEqual(1.25d, config.Read<double>("App.Settings.Ratio"));

        XDocument document = XDocument.Load(temp.FilePath);
        Assert.IsNotNull(document.Root?.Element("app")?.Element("settings")?.Element("maxattempts"));
    }

    [TestMethod]
    public void Keys_AreCaseInsensitiveAndTrimEmptyPathSegments()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write(".App..SETTINGS.Count.", 11);

        Assert.AreEqual(11, config.Read<int>("app.settings.count"));
        Assert.AreEqual(11, config.Read<int>("APP.SETTINGS.COUNT"));
    }

    [TestMethod]
    public void Read_MissingPrimitive_ReturnsDefault()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        Assert.AreEqual(0, config.Read<int>("Missing.Value"));
        Assert.IsFalse(config.Read<bool>("Missing.Value"));
        Assert.IsNull(config.Read<string>("Missing.Value"));
    }

    [TestMethod]
    public void ReadOrWrite_MissingKey_WritesDefaultAndReturnsIt()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        Assert.AreEqual(1234, config.Read("Feature.Timeout", 1234));
        Assert.AreEqual(1234, config.Read<int>("Feature.Timeout"));
    }

    [TestMethod]
    public void ReadOrWrite_ExistingKey_ReturnsExistingValueInsteadOfDefault()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Feature.Mode", "Existing");

        Assert.AreEqual("Existing", config.Read("Feature.Mode", "Replacement"));
        Assert.AreEqual("Existing", config.Read<string>("Feature.Mode"));
    }

    [TestMethod]
    public void Write_NullValue_RoundTripsAsDefault()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write<string?>("Nullable.Value", null);

        Assert.IsNull(config.Read<string>("Nullable.Value"));
        Assert.IsNull(config.Read("Nullable.Value", "fallback"));
    }

    [TestMethod]
    public void Write_CustomObject_RoundTrips()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);
        XmlConfigurationTestValue original = new() { Number = 27, Text = "configured" };

        config.Write("Feature.Custom", original);

        XmlConfigurationTestValue value = config.Read<XmlConfigurationTestValue>("Feature.Custom");

        Assert.IsNotNull(value);
        Assert.AreEqual(27, value.Number);
        Assert.AreEqual("configured", value.Text);
    }

    [TestMethod]
    public void Write_Array_RoundTrips()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);
        int[] original = [3, 5, 8, 13];

        config.Write("Feature.Array", original);

        CollectionAssert.AreEqual(original, config.Read<int[]>("Feature.Array"));
    }

    [TestMethod]
    public void Read_MalformedSerializedValue_ReturnsDefault()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        XDocument document = new(new XElement("root", new XElement("feature", new XElement("value", "not-an-integer"))));
        document.Save(temp.FilePath);

        config.Reload();

        Assert.AreEqual(0, config.Read<int>("Feature.Value"));
    }

    [TestMethod]
    public void Write_ExistingLeaf_ReplacesOnlyThatLeafAndPreservesSiblings()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Section.A", 1);
        config.Write("Section.B", 2);
        config.Write("Section.A", 99);

        Assert.AreEqual(99, config.Read<int>("Section.A"));
        Assert.AreEqual(2, config.Read<int>("Section.B"));
    }

    [TestMethod]
    public void Reload_ExternalFileChange_UsesLatestDocument()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Section.Value", 10);
        XDocument external = XDocument.Parse("<root><section><value>55</value></section></root>");
        external.Save(temp.FilePath);

        config.Reload();

        Assert.AreEqual(55, config.Read<int>("Section.Value"));
    }

    [TestMethod]
    public void Reload_WhitespaceFile_ReplacesDocumentWithEmptyRoot()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Section.Value", 10);
        File.WriteAllText(temp.FilePath, "", System.Text.Encoding.UTF8);

        config.Reload();

        Assert.AreEqual(0, config.Read<int>("Section.Value"));
    }

    [TestMethod]
    public void Reload_MalformedFile_ThrowsXmlException()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Section.Value", 10);
        File.WriteAllText(temp.FilePath, "<root><broken></root>", System.Text.Encoding.UTF8);

        Assert.ThrowsException<XmlException>(config.Reload);
        Assert.AreEqual(10, config.Read<int>("Section.Value"));
    }

    [TestMethod]
    public void Write_ReadOnlyFile_MakesItWritableAndPersistsValue()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Section.Value", 1);

        string filePath = temp.FilePath;
        File.SetAttributes(filePath, File.GetAttributes(filePath) | FileAttributes.ReadOnly);

        config.Write("Section.Value", 2);

        Assert.AreEqual(2, config.Read<int>("Section.Value"));
        Assert.IsFalse(File.GetAttributes(filePath).HasFlag(FileAttributes.ReadOnly));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("...")]
    public void InvalidReadKey_ThrowsArgumentException(string key)
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        Assert.ThrowsException<ArgumentException>(() => config.Read<int>(key));
    }

    [DataTestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("...")]
    public void InvalidWriteKey_ThrowsArgumentException(string key)
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        Assert.ThrowsException<ArgumentException>(() => config.Write(key, 1));
    }

    [TestMethod]
    public void ReadAfterDispose_ThrowsObjectDisposedException()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        ((IDisposable)config).Dispose();

        Assert.ThrowsException<ObjectDisposedException>(() => config.Read<int>("Key"));
    }

    [TestMethod]
    public void WriteAndReloadAfterDispose_ThrowObjectDisposedException()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        ((IDisposable)config).Dispose();

        Assert.ThrowsException<ObjectDisposedException>(() => config.Write("Key", 1));
        Assert.ThrowsException<ObjectDisposedException>(config.Reload);
    }

    [TestMethod]
    public async Task ConcurrentReadsAndWrites_PreserveAllUniqueValues()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        Task[] writers = Enumerable.Range(1, 40).Select(i => Task.Run(() => config.Write($"Concurrent.Key{i}", i))).ToArray();

        await Task.WhenAll(writers);

        Task<int>[] readers = Enumerable.Range(1, 40).Select(i => Task.Run(() => config.Read<int>($"Concurrent.Key{i}"))).ToArray();

        int[] values = await Task.WhenAll(readers);

        CollectionAssert.AreEquivalent(Enumerable.Range(1, 40).ToArray(), values);
    }

    [TestMethod]
    public async Task ConcurrentWritesToSameKey_LastWriteWinsWithoutCorruption()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        await Task.WhenAll(Enumerable.Range(1, 50).Select(i => Task.Run(() => config.Write("Shared.Count", i))));

        int result = config.Read<int>("Shared.Count");

        Assert.IsTrue(result is >= 1 and <= 50);
        XDocument document = XDocument.Load(temp.FilePath);
        Assert.AreEqual(1, document.Descendants("count").Count());
    }

    [TestMethod]
    public async Task FileWatcher_AutomaticReloadLoadsExternalChange()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(true);

        XDocument document = XDocument.Parse("<root><watched><value>77</value></watched></root>");
        document.Save(temp.FilePath);

        await Task.Delay(700);

        Assert.AreEqual(77, config.Read<int>("Watched.Value"));
    }

    [TestMethod]
    public void Dispose_ClearsResourcesAndRepeatedDisposeDoesNotThrow()
    {
        using TemporaryConfiguration temp = new();
        IConfiguration config = temp.Create(false);

        config.Write("Section.Value", 12);

        ((IDisposable)config).Dispose();
        ((IDisposable)config).Dispose();

        Assert.ThrowsException<ObjectDisposedException>(() => config.Read<int>("Section.Value"));
    }

    private static Type GetXmlConfigurationType()
    {
        return typeof(IConfiguration).Assembly.GetType("Tryit.Configure.XmlConfiguration", throwOnError: true)!;
    }

    private static ConstructorInfo GetConstructor(Type type)
    {
        return type.GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, binder: null, types: [typeof(FileInfo), typeof(bool)], modifiers: null)!;
    }

    private sealed class TemporaryConfiguration : IDisposable
    {
        private readonly string directory;
        private IConfiguration? configuration;

        public TemporaryConfiguration()
        {
            directory = Path.Combine(Path.GetTempPath(), "Tryit.XmlConfigurationTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            FilePath = Path.Combine(directory, "configuration.xml");
        }

        public string FilePath { get; }

        public IConfiguration Create(bool autoMonitor)
        {
            Type type = GetXmlConfigurationType();
            ConstructorInfo constructor = GetConstructor(type);
            try
            {
                configuration = (IConfiguration)constructor.Invoke([new FileInfo(FilePath), autoMonitor])!;
                return configuration;
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
        }

        public void Dispose()
        {
            if (configuration is IDisposable disposable)
            {
                disposable.Dispose();
            }

            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch { }
        }
    }
}
