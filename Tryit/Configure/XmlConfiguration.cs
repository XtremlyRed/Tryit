using System.Diagnostics;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;

namespace Tryit.Configure;

/// <summary>
/// Provides thread-safe read and write access to configuration values stored in an XML file.
/// </summary>
/// <remarks>
/// Keys are interpreted as dot-separated XML element paths. Values are serialized with
/// <see cref="XmlSerializer"/> and the in-memory document is synchronized with file updates
/// when automatic monitoring is enabled.
/// </remarks>
[DebuggerDisplay("{GetDebuggerDisplay()}")]
internal class XmlConfiguration : IConfiguration, IDisposable
{
    /// <summary>
    /// Synchronizes reads, updates, reloads, and disposal of the XML document.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private readonly ReaderWriterLockSlim readerWriterLockSlim = new();

    /// <summary>
    /// Receives file-system change notifications when automatic monitoring is enabled.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private FileSystemWatcher? watcher;

    /// <summary>
    /// Records whether the instance has been disposed. A value greater than zero means disposed.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    internal int status;

    /// <summary>
    /// Contains the configuration document currently visible to readers.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private volatile XDocument xDoc = null!;

    /// <summary>
    /// Stores the fully qualified path of the configuration file.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private string configureFileName;

    /// <summary>
    /// Initializes a configuration backed by the specified XML file.
    /// </summary>
    /// <param name="configPath">The file used to load and persist configuration values.</param>
    /// <param name="autoMonitor">
    /// <see langword="true"/> to automatically reload the document after file changes;
    /// <see langword="false"/> to disable file monitoring.
    /// </param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="configPath"/> is <see langword="null"/>.</exception>
    internal XmlConfiguration(FileInfo configPath, bool autoMonitor = true)
    {
        _ = configPath ?? throw new ArgumentNullException(nameof(configPath));

        configureFileName = configPath.FullName;

        if (configPath.Directory != null && !configPath.Directory.Exists)
        {
            configPath.Directory.Create();
        }

        if (configPath.Exists)
        {
            string xmlText = File.ReadAllText(configureFileName, System.Text.Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(xmlText))
            {
                xDoc = new XDocument(new XElement("root"));
            }
            else
            {
                xDoc = XDocument.Parse(xmlText);

                if (xDoc.Root == null)
                {
                    xDoc = new XDocument(new XElement("root"));
                }
            }
        }
        else
        {
            xDoc = new XDocument(new XElement("root"));
        }

        if (!autoMonitor)
        {
            return;
        }

        watcher = new FileSystemWatcher(configPath.DirectoryName!, configPath.Name)
        {
            IncludeSubdirectories = false,
            EnableRaisingEvents = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        watcher.Changed += Watcher_Changed;
    }

    /// <summary>
    /// Reads and deserializes a configuration value for the specified key.
    /// </summary>
    /// <typeparam name="T">The value type to deserialize.</typeparam>
    /// <param name="key">A dot-separated XML element path.</param>
    /// <returns>
    /// The deserialized value, or the default value of <typeparamref name="T"/> when the key does not exist
    /// or deserialization cannot produce a value.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public T Read<T>(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException($"\"{nameof(key)}\" is null or white space or contains no path segments", nameof(key));
        }

        DisposedCheck();
        XElement? elem = InnerRead(key);
        return elem == null ? default! : DeserializeValue<T>(elem);
    }

    /// <summary>
    /// Serializes a value and writes it to the specified configuration key.
    /// </summary>
    /// <typeparam name="T">The value type to serialize.</typeparam>
    /// <param name="key">A dot-separated XML element path.</param>
    /// <param name="value">The value to serialize and persist.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public void Write<T>(string key, T value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException($"\"{nameof(key)}\" is null or white space or contains no path segments", nameof(key));
        }

        DisposedCheck();
        InnerWrite(key, value);
    }

    /// <summary>
    /// Reads a configuration value, or creates and returns a default value when the key is missing.
    /// </summary>
    /// <typeparam name="T">The value type to read or write.</typeparam>
    /// <param name="key">A dot-separated XML element path.</param>
    /// <param name="value">The value to persist and return when the key does not exist.</param>
    /// <returns>
    /// The existing deserialized value, or <paramref name="value"/> after it has been written for a missing key.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public T Read<T>(string key, T value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException($"\"{nameof(key)}\" is null or white space or contains no path segments", nameof(key));
        }

        DisposedCheck();
        XElement? elem = InnerRead(key);
        if (elem == null)
        {
            InnerWrite(key, value);
            return value;
        }
        return DeserializeValue<T>(elem);
    }

    /// <summary>
    /// Reloads the in-memory XML document from the backing configuration file.
    /// </summary>
    /// <remarks>
    /// The document is replaced atomically only after the file has been read and parsed successfully.
    /// This method is also invoked when the file-system watcher detects a monitored change.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public void Reload()
    {
        DisposedCheck();

        using ReaderWriterLockSlimExtensions.ReaderWriterLockSlimToken _ = readerWriterLockSlim.UseWriteLock();

        string text = File.ReadAllText(configureFileName, System.Text.Encoding.UTF8);

        XDocument doc = string.IsNullOrWhiteSpace(text) //
            ? new XDocument(new XElement("root"))
            : XDocument.Parse(text);

        if (doc.Root == null)
        {
            doc = new XDocument(new XElement("root"));
        }

        xDoc = doc;
    }

    /// <summary>
    /// Stops file monitoring, disposes shared resources, and clears the in-memory configuration state.
    /// </summary>
    /// <remarks>
    /// Disposal is marked before resources are released so concurrent public operations can observe
    /// the disposed state. Subsequent configuration operations throw <see cref="ObjectDisposedException"/>.
    /// </remarks>
    void IDisposable.Dispose()
    {
        Interlocked.Exchange(ref status, 1);

        if (Interlocked.Exchange(ref watcher, null) is FileSystemWatcher w)
        {
            w.Changed -= Watcher_Changed;
            w.Dispose();
        }

        readerWriterLockSlim?.Dispose();

        xDoc = null!;
        configureFileName = null!;
    }

    /// <summary>
    /// Handles a monitored file-system change by waiting briefly and then reloading the document.
    /// </summary>
    /// <param name="sender">The file-system watcher that raised the event.</param>
    /// <param name="e">Information about the configuration file change.</param>
    /// <remarks>
    /// The short delay allows the writer that changed the file to complete its pending file operation.
    /// </remarks>
    private async void Watcher_Changed(object sender, FileSystemEventArgs e)
    {
        await Task.Delay(100);
        Reload();
    }

    /// <summary>
    /// Finds an XML element for a dot-separated configuration key.
    /// </summary>
    /// <param name="key">The configuration key whose XML path should be resolved.</param>
    /// <returns>The matching element, or <see langword="null"/> when any path segment is missing.</returns>
    private XElement? InnerRead(string key)
    {
        string[] nodes = XmlConfigurationHelper.GetKeyNodes(key);

        if (nodes is null || nodes.Length == 0)
        {
            throw new ArgumentException($"invaid key : {key}");
        }

        using ReaderWriterLockSlimExtensions.ReaderWriterLockSlimToken _ = readerWriterLockSlim.UseReadLock();

        XElement current = xDoc.Root!;

        for (int i = 0; i < nodes.Length; i++)
        {
            string nodeName = nodes[i];

            current = current.Element(nodeName)!;

            if (current == null)
            {
                return null;
            }
        }
        return current;
    }

    /// <summary>
    /// Updates an XML element and persists the complete in-memory document to disk.
    /// </summary>
    /// <typeparam name="T">The value type to serialize.</typeparam>
    /// <param name="key">The dot-separated XML element path to create or update.</param>
    /// <param name="value">The value to serialize into the leaf element.</param>
    /// <remarks>
    /// Missing path elements are created in the in-memory document. The configuration is saved while
    /// holding write mode, and a read-only backing file is temporarily made writable before saving.
    /// </remarks>
    private void InnerWrite<T>(string key, T value)
    {
        string[] nodes = XmlConfigurationHelper.GetKeyNodes(key);

        if (nodes is null || nodes.Length == 0)
        {
            throw new ArgumentException($"invaid key : {key}");
        }

        using ReaderWriterLockSlimExtensions.ReaderWriterLockSlimToken _ = readerWriterLockSlim.UseWriteLock();

        XElement current = xDoc.Root!;

        for (int i = 0; i < nodes.Length - 1; i++)
        {
            string name = nodes[i];

            XElement? child = current.Element(name);

            if (child == null)
            {
                child = new XElement(name);

                current.Add(child);
            }

            current = child;
        }

        int index = nodes.Length - 1;

        string leafName = nodes[index];

        XElement leaf = current.Element(leafName) ?? new XElement(leafName);

        XElement serialized = SerializeToXElement(value);

        leaf.RemoveNodes();
        leaf.Add(serialized);

        if (current.Element(leafName) == null)
        {
            current.Add(leaf);
        }

        if (File.Exists(configureFileName))
        {
            FileAttributes attr = File.GetAttributes(configureFileName);
            if (attr.HasFlag(FileAttributes.ReadOnly))
            {
                File.SetAttributes(configureFileName, attr & ~FileAttributes.ReadOnly);
            }
        }

        xDoc.Save(configureFileName);
    }

    /// <summary>
    /// Serializes a value into an XML element suitable for insertion into the configuration document.
    /// </summary>
    /// <typeparam name="T">The value type to serialize.</typeparam>
    /// <param name="value">The value to serialize. <see langword="null"/> values are represented explicitly.</param>
    /// <returns>An XML element containing the serialized value or a null marker.</returns>
    private static XElement SerializeToXElement<T>(T value)
    {
        if (value == null)
        {
            return new XElement("__null");
        }

        XmlSerializer ser = XmlConfigurationHelper.GetSerializer(typeof(T));

        using MemoryStream ms = new();

        using XmlWriter writer = XmlWriter.Create(ms, XmlConfigurationHelper.Settings);

        ser.Serialize(writer, value);

        ms.Position = 0;

        return XElement.Load(ms);
    }

    /// <summary>
    /// Deserializes an XML leaf element into the requested value type.
    /// </summary>
    /// <typeparam name="T">The value type to deserialize.</typeparam>
    /// <param name="leafElement">The XML element containing the serialized value.</param>
    /// <returns>
    /// The deserialized value, or the default value of <typeparamref name="T"/> for an explicit null
    /// marker or a deserialization failure.
    /// </returns>
    private static T DeserializeValue<T>(XElement leafElement)
    {
        try
        {
            // An explicit null marker represents a null or default value.
            XElement? nullElement = leafElement.Element("__null");

            if (nullElement != null)
            {
                return default!;
            }

            XElement? serializedElement = leafElement.Elements().SingleOrDefault();

            if (serializedElement != null)
            {
                XmlSerializer ser = XmlConfigurationHelper.GetSerializer(typeof(T));

                using XmlReader reader = serializedElement.CreateReader();

                return (T)ser.Deserialize(reader)!;
            }

            return DeserializeTextValue<T>(leafElement.Value);
        }
        catch
        {
            // Preserve a JSON-like fallback behavior by returning the default value on deserialization errors.
            return default!;
        }
    }

    private static T DeserializeTextValue<T>(string text)
    {
        if (typeof(T) == typeof(string))
        {
            return (T)(object)text;
        }

        Type valueType = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

        if (valueType.IsEnum)
        {
            return (T)Enum.Parse(valueType, text, ignoreCase: true);
        }

        if (valueType == typeof(int))
        {
            return (T)(object)XmlConvert.ToInt32(text);
        }

        if (valueType == typeof(long))
        {
            return (T)(object)XmlConvert.ToInt64(text);
        }

        if (valueType == typeof(short))
        {
            return (T)(object)XmlConvert.ToInt16(text);
        }

        if (valueType == typeof(byte))
        {
            return (T)(object)XmlConvert.ToByte(text);
        }

        if (valueType == typeof(uint))
        {
            return (T)(object)XmlConvert.ToUInt32(text);
        }

        if (valueType == typeof(ulong))
        {
            return (T)(object)XmlConvert.ToUInt64(text);
        }

        if (valueType == typeof(ushort))
        {
            return (T)(object)XmlConvert.ToUInt16(text);
        }

        if (valueType == typeof(sbyte))
        {
            return (T)(object)XmlConvert.ToSByte(text);
        }

        if (valueType == typeof(bool))
        {
            return (T)(object)XmlConvert.ToBoolean(text);
        }

        if (valueType == typeof(float))
        {
            return (T)(object)XmlConvert.ToSingle(text);
        }

        if (valueType == typeof(double))
        {
            return (T)(object)XmlConvert.ToDouble(text);
        }

        if (valueType == typeof(decimal))
        {
            return (T)(object)XmlConvert.ToDecimal(text);
        }

        if (valueType == typeof(DateTime))
        {
            return (T)(object)XmlConvert.ToDateTime(text, XmlDateTimeSerializationMode.RoundtripKind);
        }

        if (valueType == typeof(DateTimeOffset))
        {
            return (T)(object)XmlConvert.ToDateTimeOffset(text);
        }
        if (valueType == typeof(TimeSpan))
        {
            return (T)(object)XmlConvert.ToTimeSpan(text);
        }
        if (valueType == typeof(Guid))
        {
            return (T)(object)XmlConvert.ToGuid(text); //
        }

        throw new InvalidOperationException($"Unsupported legacy configuration value type: {typeof(T).FullName}");
    }

    /// <summary>
    /// Builds the compact object displayed for this instance in a debugger.
    /// </summary>
    /// <returns>An object containing the backing file name and current XML root.</returns>
    private object GetDebuggerDisplay()
    {
        return new { FileName = Path.GetFileName(configureFileName), XmlRoot = xDoc.Root };
    }

    /// <summary>
    /// Throws if public operations are attempted after this instance has been disposed.
    /// </summary>
    /// <exception cref="ObjectDisposedException">Thrown when the disposal status has been set.</exception>
    private void DisposedCheck()
    {
        if (status > 0)
        {
            throw new ObjectDisposedException(GetType().Name);
        }
    }

    /// <summary>
    /// Provides cached XML key parsing and shared serializer infrastructure used by the configuration.
    /// </summary>
    private static class XmlConfigurationHelper
    {
        /// <summary>
        /// Defines the character that separates XML path segments in a configuration key.
        /// </summary>
        private static readonly char[] splitChars = new char[] { '.' };

        /// <summary>
        /// Caches one serializer instance for each configuration value type.
        /// </summary>
        private static readonly Dictionary<Type, XmlSerializer> serializerTypeMaps = [];

        /// <summary>
        /// Caches the parsed path segments for each configuration key.
        /// </summary>
        private static readonly Dictionary<string, string[]> cachedKeyMaps = [];

        /// <summary>
        /// Defines the writer settings used for serialized configuration values.
        /// </summary>
        internal static bool IsValidKey(string? key)
        {
            return !string.IsNullOrWhiteSpace(key) && key!.Split(splitChars, StringSplitOptions.RemoveEmptyEntries).Length > 0;
        }

        public static readonly XmlWriterSettings Settings = new()
        {
            OmitXmlDeclaration = true,
            Indent = false,
            NamespaceHandling = NamespaceHandling.OmitDuplicates,
        };

        /// <summary>
        /// Returns a cached <see cref="XmlSerializer"/> for the specified value type.
        /// </summary>
        /// <param name="type">The type that the serializer must handle.</param>
        /// <returns>A thread-safe, reusable serializer for <paramref name="type"/>.</returns>
        /// <remarks>
        /// The cache is locked when creating a missing serializer so concurrent calls share one instance.
        /// </remarks>
        public static XmlSerializer GetSerializer(Type type)
        {
            if (serializerTypeMaps.TryGetValue(type, out XmlSerializer? serializer) == false)
            {
                lock (serializerTypeMaps)
                {
                    if (serializerTypeMaps.TryGetValue(type, out serializer) == false)
                    {
                        serializerTypeMaps[type] = serializer = new XmlSerializer(type);
                    }
                }
            }

            return serializer;
        }

        /// <summary>
        /// Splits a configuration key into its individual path segments and caches the result.
        /// </summary>
        /// <param name="keyNode">The full configuration key.</param>
        /// <returns>An array of path segments for the provided key.</returns>
        internal static string[] GetKeyNodes(string keyNode)
        {
            // Return the cached split result when it already exists.
            if (cachedKeyMaps.TryGetValue(keyNode, out string[]? nodes) == false)
            {
                // Lock the non-concurrent cache dictionary before adding new entries.
                lock (cachedKeyMaps)
                {
                    if (cachedKeyMaps.TryGetValue(keyNode, out nodes) == false)
                    {
                        // Split once and save the result so repeated operations can reuse it.
                        cachedKeyMaps[keyNode] = nodes = keyNode!.ToLower().Split(splitChars, StringSplitOptions.RemoveEmptyEntries);
                    }
                }
            }

            return nodes!;
        }
    }
}
