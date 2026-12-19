using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Serialization;

namespace Tryit.Configure;

/// <summary>
/// Provides thread-safe read and write access to configuration values stored in a JSON file.
/// </summary>
/// <remarks>
/// Keys are interpreted as dot-separated JSON property paths. Values are converted using
/// invariant-culture formatting and type converters, and the in-memory document is synchronized with file updates
/// when automatic monitoring is enabled.
/// </remarks>
[DebuggerDisplay("{GetDebuggerDisplay()}")]
internal class JSONConfiguration : IConfiguration, IDisposable
{
    /// <summary>
    /// Synchronizes reads, updates, reloads, and disposal of the JSON document.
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
    /// Initializes a configuration backed by the specified JSON file.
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
    /// <param name="key">A dot-separated JSON property path.</param>
    /// <returns>
    /// The deserialized value, or the default value of <typeparamref name="T"/> when the key does not exist
    /// or deserialization cannot produce a value.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public T Read<T>(string key)
    {
        ValidateKey(key);
        DisposedCheck();

        using ReaderWriterLockSlimExtensions.ReaderWriterLockSlimToken _ = readerWriterLockSlim.UseReadLock();
        DisposedCheck();

        JSONNode? keyNode = jsonNode.GetKeyNode(key);
        if (keyNode is null || keyNode.Kind is JSONNodeKind.Object or JSONNodeKind.Null || keyNode.Value is null)
        {
            return default!;
        }

        TypeConverter converter = TypeDescriptor.GetConverter(typeof(T));
        return converter.ConvertFromString(null, CultureInfo.InvariantCulture, keyNode.Value) is T target ? target : default!;
    }

    /// <summary>
    /// Reads a configuration value, or creates and returns a default value when the key is missing.
    /// </summary>
    /// <typeparam name="T">The value type to read or write.</typeparam>
    /// <param name="key">A dot-separated JSON property path.</param>
    /// <param name="value">The value to persist and return when the key does not exist.</param>
    /// <returns>
    /// The existing deserialized value, or <paramref name="value"/> after it has been written for a missing key.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public T Read<T>(string key, T value)
    {
        ValidateKey(key);
        DisposedCheck();

        using ReaderWriterLockSlimExtensions.ReaderWriterLockSlimToken _ = readerWriterLockSlim.UseWriteLock();
        DisposedCheck();

        JSONNode? keyNode = jsonNode.GetKeyNode(key);
        if (keyNode is null)
        {
            WriteCore(key, value);
            return value;
        }

        if (keyNode.Kind is JSONNodeKind.Object or JSONNodeKind.Null || keyNode.Value is null)
        {
            return default!;
        }

        TypeConverter converter = TypeDescriptor.GetConverter(typeof(T));
        return converter.ConvertFromString(null, CultureInfo.InvariantCulture, keyNode.Value) is T target ? target : default!;
    }

    /// <summary>
    /// Serializes a value and writes it to the specified configuration key.
    /// </summary>
    /// <typeparam name="T">The value type to serialize.</typeparam>
    /// <param name="key">A dot-separated JSON property path.</param>
    /// <param name="value">The value to serialize and persist.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, or whitespace.</exception>
    /// <exception cref="ObjectDisposedException">Thrown after the configuration instance has been disposed.</exception>
    public void Write<T>(string key, T value)
    {
        ValidateKey(key);
        DisposedCheck();

        using ReaderWriterLockSlimExtensions.ReaderWriterLockSlimToken _ = readerWriterLockSlim.UseWriteLock();
        DisposedCheck();

        WriteCore(key, value);
    }

    /// <summary>Updates the in-memory node and persists the resulting JSON document; the caller holds the write lock.</summary>
    /// <typeparam name="T">The type used to select the value conversion.</typeparam>
    /// <param name="key">The dot-separated key path to update.</param>
    /// <param name="value">The value to store, or null to write a JSON null.</param>
    private void WriteCore<T>(string key, T value)
    {
        JSONNode keyNode = jsonNode.GetKeyNode(key, true)!;
        keyNode.Children.Clear();

        if (value is null)
        {
            keyNode.Value = null;
            keyNode.Kind = JSONNodeKind.Null;
        }
        else
        {
            TypeConverter converter = TypeDescriptor.GetConverter(typeof(T));
            keyNode.Kind = IsStringLikeType(typeof(T))
                ? JSONNodeKind.String
                : JSONNodeKind.Primitive;
            keyNode.Value = keyNode.Kind == JSONNodeKind.String
                ? Convert.ToString(value, CultureInfo.InvariantCulture)
                : ConvertPrimitiveToString(value, converter);
        }

        string jsonText = JSONNodeHelper.Serialize(jsonNode);
        File.WriteAllText(configureFileName, jsonText, System.Text.Encoding.UTF8);
    }

    /// <summary>Determines whether values of a type are represented as JSON strings.</summary>
    /// <param name="type">The declared value type, including an optional nullable wrapper.</param>
    /// <returns>True for supported string-like types and enums; otherwise false.</returns>
    private static bool IsStringLikeType(Type type)
    {
        Type underlyingType = Nullable.GetUnderlyingType(type) ?? type;
        return underlyingType == typeof(string)
            || underlyingType == typeof(char)
            || underlyingType == typeof(DateTime)
            || underlyingType == typeof(DateTimeOffset)
            || underlyingType == typeof(TimeSpan)
            || underlyingType == typeof(Guid)
            || underlyingType.IsEnum;
    }

    /// <summary>Formats a non-string-like value for JSON using invariant culture.</summary>
    /// <typeparam name="T">The declared value type.</typeparam>
    /// <param name="value">The value to format.</param>
    /// <param name="converter">The fallback converter for types without a specialized formatter.</param>
    /// <returns>The formatted primitive value.</returns>
    private static string ConvertPrimitiveToString<T>(T value, TypeConverter converter)
    {
        Type type = Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T);

        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => Convert.ToBoolean(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture).ToLowerInvariant(),
            TypeCode.Double => SerializeFiniteNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture), "R"),
            TypeCode.Single => SerializeFiniteNumber(Convert.ToSingle(value, CultureInfo.InvariantCulture), "R"),
            TypeCode.Decimal or TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or
            TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64 =>
                Convert.ToString(value, CultureInfo.InvariantCulture)!,
            _ => converter.ConvertToString(null, CultureInfo.InvariantCulture, value)!,
        };
    }

    /// <summary>Formats a finite double using invariant culture.</summary>
    /// <param name="value">The number to format.</param>
    /// <param name="format">The numeric format string.</param>
    /// <returns>The formatted number.</returns>
    /// <exception cref="FormatException">The value is NaN or infinite.</exception>
    private static string SerializeFiniteNumber(double value, string format)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new FormatException("JSON cannot represent NaN or infinity.");
        }

        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a finite single-precision number using invariant culture.</summary>
    /// <param name="value">The number to format.</param>
    /// <param name="format">The numeric format string.</param>
    /// <returns>The formatted number.</returns>
    /// <exception cref="FormatException">The value is NaN or infinite.</exception>
    private static string SerializeFiniteNumber(float value, string format)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            throw new FormatException("JSON cannot represent NaN or infinity.");
        }

        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>Validates that a configuration key contains at least one path segment.</summary>
    /// <param name="key">The dot-separated key to validate.</param>
    /// <exception cref="ArgumentException">The key contains no path segments.</exception>
    private void ValidateKey(string key)
    {
        if (JSONNodeHelper.GetKeys(key).Length == 0)
        {
            throw new ArgumentException($"\"{nameof(key)}\" is null or white space or contains no path segments", nameof(key));
        }
    }

    /// <summary>
    /// Reloads the in-memory JSON document from the backing configuration file.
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
        DisposedCheck();

        string jsonText = File.ReadAllText(configureFileName, System.Text.Encoding.UTF8);
        JSONNode newNode = string.IsNullOrWhiteSpace(jsonText) ? new JSONNode(null!) : JSONNodeHelper.Deserialize(jsonText);

        jsonNode = newNode;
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
        if (Interlocked.Exchange(ref status, 1) != 0)
        {
            return;
        }

        if (Interlocked.Exchange(ref watcher, null) is FileSystemWatcher w)
        {
            w.Changed -= Watcher_Changed;
            w.Dispose();
        }

        using (readerWriterLockSlim.UseWriteLock())
        {
            configureFileName = null!;
            jsonNode = new JSONNode(null!);
        }

        readerWriterLockSlim.Dispose();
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
        if (status > 0)
        {
            return;
        }

        try
        {
            Reload();
        }
        catch (FormatException)
        {
            // Preserve the last valid snapshot when a temporary external write is incomplete.
        }
        catch (IOException)
        {
            // Preserve the last valid snapshot while the external writer closes the file.
        }
        catch (UnauthorizedAccessException)
        {
            // Preserve the last valid snapshot while the file is temporarily inaccessible.
        }
    }

    /// <summary>
    /// Builds the compact object displayed for this instance in a debugger.
    /// </summary>
    /// <returns>An object containing the backing file name and current JSON root.</returns>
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

    /// <summary>Identifies the JSON value represented by a node.</summary>
    private enum JSONNodeKind
    {
        /// <summary>A JSON object containing named child nodes.</summary>
        Object,
        /// <summary>A JSON string value.</summary>
        String,
        /// <summary>A JSON number or Boolean value.</summary>
        Primitive,
        /// <summary>A JSON null value.</summary>
        Null,
    }

    /// <summary>Stores a named JSON value and its child object members.</summary>
    /// <param name="node">The name assigned to this node.</param>
    private class JSONNode(string node)
    {
        /// <summary>
        /// Gets the child nodes keyed by JSON property name.
        /// </summary>
        [DebuggerBrowsable(DebuggerBrowsableState.Never)]
        public readonly Dictionary<string, JSONNode> Children = [];

        /// <summary>
        /// Gets the property name represented by this node.
        /// </summary>
        public readonly string NodeName = node;

        /// <summary>
        /// Gets or sets the primitive string value of this node.
        /// </summary>
        public string? Value;

        /// <summary>
        /// Gets or sets the JSON node kind.
        /// </summary>
        public JSONNodeKind Kind;

        /// <summary>
        /// Resolves a dotted JSON key path and optionally creates missing object nodes.
        /// </summary>
        /// <param name="jsonNode">The dotted key path to resolve.</param>
        /// <param name="createNew">Whether missing nodes should be created.</param>
        /// <returns>The resolved node, or a null-like value when the path cannot be resolved and creation is disabled.</returns>
        public JSONNode? GetKeyNode(string jsonNode, bool createNew = false)
        {
            _ = string.IsNullOrWhiteSpace(jsonNode) ? throw new ArgumentException("invalid keys") : 0;
            JSONNode node = JSONNodeHelper.GetNode(this, jsonNode, createNew);
            return node;
        }

        /// <summary>
        /// Determines whether this node has the same name as another JSON node.
        /// </summary>
        /// <param name="obj">The object to compare with this node.</param>
        /// <returns><see langword="true"/> when the object is a JSON node with the same name; otherwise, <see langword="false"/>.</returns>
        public override bool Equals(object? obj)
        {
            return obj is JSONNode node && NodeName == node.NodeName;
        }

        /// <summary>
        /// Returns a hash code based on the node name.
        /// </summary>
        /// <returns>A hash code for the node name.</returns>
        public override int GetHashCode()
        {
            return NodeName.GetHashCode();
        }

        /// <summary>
        /// Serializes a JSON node to its JSON text representation.
        /// </summary>
        /// <param name="jsonNode">The node to serialize.</param>
        /// <returns>The serialized JSON text.</returns>
        internal static string Serialize(JSONNode jsonNode)
        {
            return JSONNodeHelper.Serialize(jsonNode);
        }

        /// <summary>
        /// Deserializes JSON text through the JSON node helper.
        /// </summary>
        /// <param name="json">The JSON text to parse.</param>
        /// <returns>The parsed root JSON node.</returns>
        public static JSONNode Deserialize(string json)
        {
            return JSONNodeHelper.Deserialize(json);
        }
    }

    /// <summary>Resolves JSON key paths and serializes and parses the node tree.</summary>
    private static class JSONNodeHelper
    {
        /// <summary>Separators used to split configuration key paths.</summary>
        private static readonly char[] splitChars = ['.'];

        /// <summary>
        /// Splits a dotted key path into individual property names.
        /// </summary>
        /// <param name="keyPath">The dotted key path to split.</param>
        /// <returns>The non-empty property names in the key path.</returns>
        public static string[] GetKeys(string keyPath)
        {
            return string.IsNullOrWhiteSpace(keyPath) ? [] : keyPath.Split(splitChars, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>
        /// Resolves or creates nodes along a dotted key path.
        /// </summary>
        /// <param name="current">The node from which the path starts.</param>
        /// <param name="jsonNodeKey">The dotted key path to resolve.</param>
        /// <param name="createNew">Whether missing nodes should be created.</param>
        /// <returns>The resolved node, or a null-like value when the path cannot be resolved and creation is disabled.</returns>
        internal static JSONNode GetNode(JSONNode current, string jsonNodeKey, bool createNew = false)
        {
            string[] keys = GetKeys(jsonNodeKey);
            if (keys.Length == 0)
            {
                return createNew ? current : null!;
            }

            if (createNew == false)
            {
                for (int i = 0; i < keys.Length; i++)
                {
                    if (current.Children.TryGetValue(keys[i], out JSONNode? node) == false)
                    {
                        return null!;
                    }

                    current = node;
                    if (i < keys.Length - 1 && current.Kind is not JSONNodeKind.Object)
                    {
                        return null!;
                    }
                }

                return current;
            }

            for (int i = 0; i < keys.Length; i++)
            {
                if (current.Children.TryGetValue(keys[i], out JSONNode? node) == false)
                {
                    node = new JSONNode(keys[i]) { Kind = JSONNodeKind.Object };
                    current.Children[keys[i]] = node;
                }
                else if (i < keys.Length - 1 && node.Kind is not JSONNodeKind.Object)
                {
                    node.Children.Clear();
                    node.Value = null;
                    node.Kind = JSONNodeKind.Object;
                }

                current = node;
            }

            return current;
        }

        /// <summary>
        /// Creates a string representation for a JSON node by walking its object structure.
        /// </summary>
        /// <param name="jsonNode">The root node to serialize.</param>
        /// <returns>The serialized JSON text.</returns>
        internal static string Serialize(JSONNode jsonNode)
        {
            StringBuilder stringBuilder = new();
            AppendObject(jsonNode, stringBuilder, 0);
            return stringBuilder.ToString();

            static void AppendObject(JSONNode parent, StringBuilder output, int level)
            {
                if (parent.Children.Count == 0)
                {
                    output.Append("{}");
                    return;
                }

                output.Append('{').AppendLine();
                int index = 0;
                foreach (KeyValuePair<string, JSONNode> item in parent.Children)
                {
                    output.Append(' ', (level + 1) * 2);
                    AppendString(output, item.Key);
                    output.Append(": ");
                    AppendValue(item.Value, output, level + 1);
                    if (++index < parent.Children.Count)
                    {
                        output.Append(',');
                    }
                    output.AppendLine();
                }
                output.Append(' ', level * 2);
                output.Append('}');
            }

            static void AppendValue(JSONNode node, StringBuilder output, int level)
            {
                if (node.Kind == JSONNodeKind.Object || node.Children.Count != 0)
                {
                    AppendObject(node, output, level);
                    return;
                }

                switch (node.Kind)
                {
                    case JSONNodeKind.String:
                        AppendString(output, node.Value);
                        break;
                    case JSONNodeKind.Null:
                        output.Append("null");
                        break;
                    default:
                        output.Append(node.Value ?? "null");
                        break;
                }
            }

            static void AppendString(StringBuilder output, string? value)
            {
                output.Append('"');
                foreach (char c in value ?? string.Empty)
                {
                    switch (c)
                    {
                        case '"':
                            output.Append("\\\"");
                            break;
                        case '\\':
                            output.Append("\\\\");
                            break;
                        case '\b':
                            output.Append("\\b");
                            break;
                        case '\f':
                            output.Append("\\f");
                            break;
                        case '\n':
                            output.Append("\\n");
                            break;
                        case '\r':
                            output.Append("\\r");
                            break;
                        case '\t':
                            output.Append("\\t");
                            break;
                        default:
                            if (char.IsControl(c))
                            {
                                output.Append("\\u");
                                output.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                output.Append(c);
                            }
                            break;
                    }
                }
                output.Append('"');
            }
        }

        /// <summary>
        /// Parses JSON text into a root JSON node.
        /// </summary>
        /// <param name="json">The JSON text to parse.</param>
        /// <returns>The parsed root JSON node.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="json"/> is empty or whitespace.</exception>
        public static JSONNode Deserialize(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("json empty");
            }

            JsonBasicParser parser = new(json);

            return parser.ParseRoot();
        }

        /// <summary>Parses supported JSON object, string, Boolean, number and null values.</summary>
        /// <param name="src">The JSON text to parse.</param>
        private struct JsonBasicParser(string src)
        {
            /// <summary>The source JSON text being parsed.</summary>
            private readonly string _src = src;

            /// <summary>The index of the next character to parse in the source text.</summary>
            private int _pos = 0;

            /// <summary>Checks whether the parser has unconsumed source characters.</summary>
            /// <returns>True if the current position is within the source text; otherwise false.</returns>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private readonly bool HasMore()
            {
                return _pos < _src.Length;
            }

            /// <summary>Reads the character at the current parser position.</summary>
            /// <returns>The current character, or a null character at the end of the source.</returns>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private readonly char Current()
            {
                return _pos < _src.Length ? _src[_pos] : '\0';
            }

            /// <summary>Advances the parser position by one character.</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void Advance()
            {
                _pos++;
            }

            /// <summary>Advances past consecutive whitespace characters.</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private void SkipWhite()
            {
                while (HasMore() && char.IsWhiteSpace(Current()))
                {
                    Advance();
                }
            }

            /// <summary>
            /// Parses the root object of the supplied JSON text.
            /// </summary>
            /// <returns>The parsed root JSON node.</returns>
            public JSONNode ParseRoot()
            {
                SkipWhite();
                if (Current() != '{')
                {
                    throw new FormatException("root must be object");
                }

                Advance();
                JSONNode root = new("root") { Kind = JSONNodeKind.Object };
                ParseObjectMembers(root);
                if (Current() != '}')
                {
                    throw new FormatException("unclosed root object");
                }

                Advance();
                SkipWhite();
                if (HasMore())
                {
                    throw new FormatException("unexpected content after root object");
                }

                return root;
            }

            /// <summary>Parses object members into the parent node, stopping at its closing brace.</summary>
            /// <param name="parentNode">The object node that receives parsed members.</param>
            private void ParseObjectMembers(JSONNode parentNode)
            {
                SkipWhite();
                if (Current() == '}')
                {
                    return;
                }

                while (HasMore())
                {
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

                    JSONNode child = new(key) { Kind = JSONNodeKind.Object };
                    ParseValue(child);
                    parentNode.Children[key] = child;

                    SkipWhite();
                    if (Current() == '}')
                    {
                        return;
                    }

                    if (Current() != ',')
                    {
                        throw new FormatException("expect ',' between object members");
                    }

                    Advance();
                    SkipWhite();
                    if (Current() == '}')
                    {
                        throw new FormatException("trailing comma is not allowed");
                    }
                }

                throw new FormatException("unclosed object");
            }

            /// <summary>Parses the next JSON value and populates the supplied node.</summary>
            /// <param name="node">The node to populate with the parsed kind and value.</param>
            private void ParseValue(JSONNode node)
            {
                SkipWhite();
                char c = Current();
                if (c == '"')
                {
                    node.Kind = JSONNodeKind.String;
                    node.Value = ParseStringLiteral();
                }
                else if (c == '{')
                {
                    Advance();
                    node.Kind = JSONNodeKind.Object;
                    ParseObjectMembers(node);
                    if (Current() != '}')
                    {
                        throw new FormatException("unclosed object");
                    }
                    Advance();
                }
                else
                {
                    if (c == '[')
                    {
                        throw new FormatException("array is not supported in this model");
                    }

                    if (c == 't' || c == 'f' || c == 'n' || char.IsDigit(c) || c == '-')
                    {
                        string raw = ParsePrimitiveRaw();
                        if (raw == "null")
                        {
                            node.Kind = JSONNodeKind.Null;
                            node.Value = null;
                        }
                        else if (raw is "true" or "false")
                        {
                            node.Kind = JSONNodeKind.Primitive;
                            node.Value = raw;
                        }
                        else if (IsValidJsonNumber(raw))
                        {
                            node.Kind = JSONNodeKind.Primitive;
                            node.Value = raw;
                        }
                        else
                        {
                            throw new FormatException($"invalid primitive '{raw}'");
                        }
                    }
                    else
                    {
                        throw new FormatException($"unexpected char {c} at pos {_pos}");
                    }
                }
            }

            /// <summary>Parses a quoted JSON string, decoding its escape sequences.</summary>
            /// <returns>The decoded string content.</returns>
            private string ParseStringLiteral()
            {
                Advance();
                StringBuilder sb = new();
                while (HasMore())
                {
                    char c = Current();
                    if (c == '"')
                    {
                        Advance();
                        return sb.ToString();
                    }

                    if (c != '\\')
                    {
                        if (char.IsControl(c))
                        {
                            throw new FormatException("unescaped control character in string");
                        }
                        sb.Append(c);
                        Advance();
                        continue;
                    }

                    Advance();
                    if (!HasMore())
                    {
                        throw new FormatException("unclosed string escape");
                    }

                    c = Current();
                    Advance();
                    switch (c)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > _src.Length)
                            {
                                throw new FormatException("invalid unicode escape");
                            }
                            if (!int.TryParse(_src.Substring(_pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int codePoint))
                            {
                                throw new FormatException("invalid unicode escape");
                            }
                            sb.Append((char)codePoint);
                            _pos += 4;
                            break;
                        default:
                            throw new FormatException($"invalid escape sequence \\{c}");
                    }
                }

                throw new FormatException("unclosed string");
            }

            /// <summary>Reads a primitive token up to whitespace or a JSON delimiter.</summary>
            /// <returns>The unvalidated token text.</returns>
            private string ParsePrimitiveRaw()
            {
                int start = _pos;
                while (HasMore() && !char.IsWhiteSpace(Current()) && Current() != ',' && Current() != '}' && Current() != ']')
                {
                    Advance();
                }

                return _src.Substring(start, _pos - start);
            }

            /// <summary>Checks whether a token follows the parser's JSON number grammar.</summary>
            /// <param name="value">The primitive token to validate.</param>
            /// <returns>True if the token is a valid number; otherwise false.</returns>
            private static bool IsValidJsonNumber(string value)
            {
                if (value.Length == 0)
                {
                    return false;
                }

                int i = 0;
                if (value[i] == '-')
                {
                    i++;
                    if (i == value.Length)
                    {
                        return false;
                    }
                }

                if (value[i] == '0')
                {
                    i++;
                }
                else if (value[i] >= '1' && value[i] <= '9')
                {
                    while (i < value.Length && char.IsDigit(value[i])) i++;
                }
                else
                {
                    return false;
                }

                if (i < value.Length && value[i] == '.')
                {
                    i++;
                    int fractionStart = i;
                    while (i < value.Length && char.IsDigit(value[i])) i++;
                    if (i == fractionStart)
                    {
                        return false;
                    }
                }

                if (i < value.Length && (value[i] == 'e' || value[i] == 'E'))
                {
                    i++;
                    if (i < value.Length && (value[i] == '+' || value[i] == '-')) i++;
                    int exponentStart = i;
                    while (i < value.Length && char.IsDigit(value[i])) i++;
                    if (i == exponentStart)
                    {
                        return false;
                    }
                }

                return i == value.Length;
            }
        }
    }
}
