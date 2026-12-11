namespace Tryit;

/// <summary>
/// Defines operations for reading, writing, and reloading typed configuration values.
/// </summary>
/// <remarks>
/// Keys may represent paths composed of dot-separated name segments. Implementations may serialize
/// values to a persistent backing store and expose that backing store through the methods defined here.
/// </remarks>
public interface IConfiguration
{
    /// <summary>
    /// Reads and deserializes the configuration value associated with the specified key.
    /// </summary>
    /// <typeparam name="T">The type of the value to read.</typeparam>
    /// <param name="key">A dot-separated configuration key that identifies the value.</param>
    /// <returns>
    /// The deserialized value when the key exists and can be converted to <typeparamref name="T"/>;
    /// otherwise, the implementation's default value for <typeparamref name="T"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, whitespace, or otherwise invalid.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the configuration instance has been disposed.</exception>
    public T Read<T>(string key);

    /// <summary>
    /// Serializes and writes a value to the configuration store under the specified key.
    /// </summary>
    /// <typeparam name="T">The type of the value to write.</typeparam>
    /// <param name="key">A dot-separated configuration key that identifies the destination.</param>
    /// <param name="value">The value to serialize and persist.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, whitespace, or otherwise invalid.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the configuration instance has been disposed.</exception>
    public void Write<T>(string key, T value);

    /// <summary>
    /// Reads an existing configuration value or writes and returns the supplied value when the key is missing.
    /// </summary>
    /// <typeparam name="T">The type of the value to read or write.</typeparam>
    /// <param name="key">A dot-separated configuration key that identifies the value.</param>
    /// <param name="value">The fallback value to persist and return when the key does not exist.</param>
    /// <returns>
    /// The existing deserialized value when the key exists; otherwise, <paramref name="value"/> after it has
    /// been persisted under <paramref name="key"/>.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is null, empty, whitespace, or otherwise invalid.</exception>
    /// <exception cref="ObjectDisposedException">Thrown when the configuration instance has been disposed.</exception>
    public T Read<T>(string key, T value);

    /// <summary>
    /// Reloads the in-memory configuration state from the backing configuration store.
    /// </summary>
    /// <remarks>
    /// Implementations should replace the current configuration snapshot only after the backing store has
    /// been read and validated successfully.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">Thrown when the configuration instance has been disposed.</exception>
    public void Reload();
}