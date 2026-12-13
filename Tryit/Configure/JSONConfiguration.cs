using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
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
internal class JSONConfiguration : IConfiguration, IDisposable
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
    private JSONNode jsonNode = null!;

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
    internal JSONConfiguration(FileInfo configPath, bool autoMonitor = true)
    {
        _ = configPath ?? throw new ArgumentNullException(nameof(configPath));

        configureFileName = configPath.FullName;

        if (configPath.Directory != null && !configPath.Directory.Exists)
        {
            configPath.Directory.Create();
        }

        if (configPath.Exists)
        {
            string jsonText = File.ReadAllText(configureFileName, System.Text.Encoding.UTF8);

            if (string.IsNullOrWhiteSpace(jsonText) == false)
            {
                jsonNode = JSONNodeHelper.Deserialize(jsonText);
            }
        }

        jsonNode ??= new JSONNode(null!);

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

        TypeConverter converter = TypeDescriptor.GetConverter(typeof(T));

        JSONNode? keyNode = jsonNode.GetKeyNode(key);

        if (keyNode is null)
        {
            return default!;
        }

        if (string.IsNullOrWhiteSpace(keyNode.Value!) == false && converter.ConvertFromString(keyNode.Value!) is T target)
        {
            return target; //
        }

        return default!;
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

        TypeConverter converter = TypeDescriptor.GetConverter(typeof(T));

        JSONNode? keyNode = jsonNode.GetKeyNode(key);

        if (keyNode is null || keyNode.Value is null || keyNode.NodeName is null)
        {
            Write(key, value);

            return value;
        }

        if (string.IsNullOrWhiteSpace(keyNode.Value!) == false && converter.ConvertFromString(keyNode.Value!) is T target)
        {
            return target; //
        }

        return default!;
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

        TypeConverter converter = TypeDescriptor.GetConverter(typeof(T));

        JSONNode keyNode = jsonNode.GetKeyNode(key, true)!;

        keyNode!.Value = value is null ? null : converter.ConvertToString(value);

        string jsonText = JSONNodeHelper.Serialize(jsonNode);

        File.WriteAllText(configureFileName, jsonText, System.Text.Encoding.UTF8);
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

        string jsonText = File.ReadAllText(configureFileName, System.Text.Encoding.UTF8);
        jsonNode = null!;

        try
        {
            if (string.IsNullOrWhiteSpace(jsonText) == false)
            {
                jsonNode = JSONNodeHelper.Deserialize(jsonText);
            }
        }
        catch
        {
            jsonNode = new JSONNode(null!);
        }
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
    /// Builds the compact object displayed for this instance in a debugger.
    /// </summary>
    /// <returns>An object containing the backing file name and current XML root.</returns>
    private object GetDebuggerDisplay()
    {
        return new { FileName = Path.GetFileName(configureFileName), Root = jsonNode };
    }

    /// <summary>
    /// Throws if public operations are attempted after the configuration instance has been disposed.
    /// </summary>
    /// <exception cref="ObjectDisposedException">Thrown when the configuration instance has been disposed.</exception>
    private void DisposedCheck()
    {
        if (status > 0)
        {
            throw new ObjectDisposedException(GetType().Name);
        }
    }

    private class JSONNode(string node)
    {
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        public readonly Dictionary<string, JSONNode> Children = [];

        public readonly string NodeName = node;

        public string? Value;

        public JSONNode? GetKeyNode(string jsonNode, bool createNew = false)
        {
            _ = string.IsNullOrWhiteSpace(jsonNode) ? throw new ArgumentException("invalid keys") : 0;
            JSONNode node = JSONNodeHelper.GetNode(this, jsonNode, createNew);
            return node;
        }

        public override bool Equals(object? obj)
        {
            return obj is JSONNode node && NodeName == node.NodeName;
        }

        public override int GetHashCode()
        {
            return NodeName.GetHashCode();
        }

        internal static string Serialize(JSONNode jsonNode)
        {
            return JSONNodeHelper.Serialize(jsonNode);
        }

        public static JSONNode Deserialize(string json)
        {
            return JSONNodeHelper.Deserialize(json);
        }
    }

    private static class JSONNodeHelper
    {
        private static readonly Dictionary<string, string[]> nodeMaps = [];
        private static readonly char[] splitChars = new[] { '.' };

        public static string[] GetKeys(string keyPath)
        {
            if (nodeMaps.TryGetValue(keyPath, out string[]? keys) == false)
            {
                lock (nodeMaps)
                {
                    if (nodeMaps.TryGetValue(keyPath, out keys) == false)
                    {
                        nodeMaps[keyPath] = keys = keyPath.Split(splitChars, StringSplitOptions.RemoveEmptyEntries);
                    }
                }
            }

            return keys;
        }

        internal static JSONNode GetNode(JSONNode current, string jsonNodeKey, bool createNew = false)
        {
            string[] keys = JSONNodeHelper.GetKeys(jsonNodeKey);

            if (createNew == false)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    if (current.Children.TryGetValue(keys[i], out JSONNode? node) == false || node is null)
                    {
                        break;
                    }

                    current = node;
                }
            }
            else
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    if (current.Children.TryGetValue(keys[i], out JSONNode? node) == false)
                    {
                        current.Children[keys[i]] = node = new JSONNode(keys[i]);
                    }

                    current = node;
                }
            }

            return current!;
        }

        internal static string Serialize(JSONNode jsonNode)
        {
            StringBuilder stringBuilder = new();

            stringBuilder.Append('{').AppendLine();

            foreach (KeyValuePair<string, JSONNode> item in jsonNode.Children)
            {
                Write(item.Value, stringBuilder, 1);
            }

            RemoveEndChars(stringBuilder);

            stringBuilder.AppendLine();

            stringBuilder.Append('}');

            return stringBuilder.ToString();

            static void Write(JSONNode jsonNode, StringBuilder stringBuilder, int level)
            {
                string lineWhiteSpace = new('\t', level);

                stringBuilder.Append(lineWhiteSpace);
                stringBuilder.Append('"');
                stringBuilder.Append(jsonNode.NodeName);
                stringBuilder.Append('"');
                stringBuilder.Append(" : ");

                if (jsonNode.Children.Count == 0)
                {
                    stringBuilder.Append(jsonNode.Value ?? "null");
                    stringBuilder.Append(',');
                    stringBuilder.AppendLine();
                    return;
                }

                stringBuilder.Append('{');
                stringBuilder.AppendLine();

                foreach (KeyValuePair<string, JSONNode> item in jsonNode.Children)
                {
                    Write(item.Value, stringBuilder, level + 1);
                }

                RemoveEndChars(stringBuilder);
                stringBuilder.AppendLine();
                stringBuilder.Append(lineWhiteSpace);
                stringBuilder.Append('}');
                stringBuilder.Append(',');
                stringBuilder.AppendLine();
            }

            static void RemoveEndChars(StringBuilder stringBuilder)
            {
                string newLine = Environment.NewLine;

                int charCount = newLine.Length + 1;

                stringBuilder.Remove(stringBuilder.Length - charCount, charCount);
            }
        }

        public static JSONNode Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("json empty");
            }

            JsonBasicParser parser = new(json);

            return parser.ParseRoot();
        }

        private struct JsonBasicParser(string src)
        {
            private readonly string _src = src;

            private int _pos = 0;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private readonly bool HasMore()
            {
                return _pos < _src.Length;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private readonly char Current()
            {
                return _pos < _src.Length ? _src[_pos] : '\0';
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void Advance()
            {
                _pos++;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void SkipWhite()
            {
                while (HasMore() && char.IsWhiteSpace(Current()))
                {
                    Advance();
                }
            }

            public JSONNode ParseRoot()
            {
                SkipWhite();
                if (Current() != '{')
                {
                    throw new FormatException("root must be object");
                }

                Advance();
                JSONNode root = new("root");
                ParseObjectMembers(root);
                SkipWhite();
                if (Current() != '}')
                {
                    throw new FormatException("unclosed root object");
                }

                Advance();
                return root;
            }

            private void ParseObjectMembers(JSONNode parentNode)
            {
                SkipWhite();
                while (HasMore() && Current() != '}')
                {
                    // 解析 key
                    if (Current() != '"')
                    {
                        throw new FormatException("expect key string");
                    }

                    string key = ParseStringLiteral();
                    SkipWhite();
                    if (Current() != ':')
                    {
                        throw new FormatException("expect ':' after key");
                    }

                    Advance();
                    SkipWhite();

                    // 解析 value
                    JSONNode child = new(key);
                    ParseValue(child);
                    parentNode.Children[key] = child;

                    SkipWhite();
                    if (Current() == ',')
                    {
                        Advance();
                        SkipWhite();
                    }
                }
            }

            private void ParseValue(JSONNode node)
            {
                SkipWhite();
                char c = Current();
                if (c == '"')
                {
                    node.Value = ParseStringLiteral();
                }
                else if (c == '{')
                {
                    Advance();
                    ParseObjectMembers(node);
                }
                else
                {
                    node.Value =
                        c == '[' ? throw new FormatException("array is not supported in this model")
                        : c == 't' || c == 'f' || c == 'n' || char.IsDigit(c) || c == '-' ? ParsePrimitiveRaw()
                        : throw new FormatException($"unexpected char {c} at pos {_pos}");
                }
            }

            private string ParseStringLiteral()
            {
                Advance();
                StringBuilder sb = new();
                while (HasMore() && Current() != '"')
                {
                    if (Current() == '\\')
                    {
                        Advance();
                        if (HasMore())
                        {
                            sb.Append(Current());
                            Advance();
                        }
                    }
                    else
                    {
                        sb.Append(Current());
                        Advance();
                    }
                }
                if (!HasMore())
                {
                    throw new FormatException("unclosed string");
                }

                Advance();
                return sb.ToString();
            }

            private unsafe string ParsePrimitiveRaw()
            {
                int start = _pos;

                while (HasMore() && !char.IsWhiteSpace(Current()) && Current() != ',' && Current() != '}' && Current() != ']')
                {
                    Advance();
                }

                int length = _pos - start;

                char* chars = stackalloc char[length];

                for (int i = 0; i < length; i++)
                {
                    chars[i] = _src[i + start];
                }

                return new string(chars, 0, length);
            }
        }
    }
}
