using System.Collections.Concurrent;
using System.Diagnostics;
using Tryit.Configure;

namespace Tryit;

/// <summary>
/// Creates and manages cached <see cref="IConfiguration"/> instances for json configuration files.
/// </summary>
/// <remarks>
/// Configurations are cached by the fully qualified path returned by <see cref="FileInfo"/>.
/// Calling <see cref="GetConfiguration(string, bool, bool)"/> with the same normalized path can reuse the
/// existing instance, while an explicit reload or a disposed instance causes a new instance to be created.
/// </remarks>
public static class ConfigurationFactory
{
    /// <summary>
    /// Stores configuration instances indexed by their normalized, fully qualified file path.
    /// </summary>
    /// <remarks>
    /// A concurrent dictionary permits cache lookups and updates to occur safely from multiple threads.
    /// Relative, absolute, and differently spelled paths that resolve to the same <see cref="FileInfo"/>
    /// share the same cached entry.
    /// </remarks>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private static readonly ConcurrentDictionary<string, IConfiguration> configs = new();

    /// <summary>
    /// Gets a cached or newly created configuration instance for the specified json file.
    /// </summary>
    /// <param name="configurationFileName">
    /// The relative or absolute path of the json configuration file. The value cannot be null, empty,
    /// or whitespace, and must end with the <c>.json</c> extension (case-insensitive).
    /// </param>
    /// <param name="autoMonitor">
    /// <see langword="true"/> to enable file-system monitoring and automatic reloads for a newly created instance;
    /// <see langword="false"/> to keep the instance independent of external file-change notifications.
    /// </param>
    /// <param name="reload">
    /// <see langword="true"/> to dispose the cached instance and create a replacement; otherwise,
    /// <see langword="false"/> to reuse a live cached instance when available.
    /// </param>
    /// <returns>
    /// The live <see cref="IConfiguration"/> instance associated with the fully qualified path of
    /// <paramref name="configurationFileName"/>.
    /// </returns>
    /// <remarks>
    /// If no entry exists, or if the cached instance has been disposed, this method creates a new
    /// <see cref="JSONConfiguration"/>. Setting <paramref name="reload"/> also replaces a live instance,
    /// disposing it before the replacement is cached.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="configurationFileName"/> is null, empty, whitespace,
    /// or does not have an <c>.json</c> file extension.
    /// </exception>
    public static IConfiguration GetConfiguration(string configurationFileName, bool autoMonitor = false, bool reload = false)
    {
        if (string.IsNullOrWhiteSpace(configurationFileName))
        {
            throw new ArgumentException("The configuration file name cannot be null, empty, or whitespace.", nameof(configurationFileName));
        }

        // json is the only configuration format supported by this factory.
        FileInfo fileInfo = new(configurationFileName);

        if (fileInfo.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase) == false)
        {
            throw new ArgumentException("The configuration file must use the .json file extension.", nameof(configurationFileName));
        }

        //need create new
        bool needCreateNew = true;

        // Reuse an existing instance only when no entry is present or no explicit replacement is requested.
        if (configs.TryGetValue(fileInfo.FullName, out IConfiguration? config) && config is not null)
        {
            needCreateNew = false;

            // Recreate the instance for an explicit reload, a missing cache entry, or a disposed cached instance.
            if (reload || config is null || (config is JSONConfiguration configuration && configuration.status > 0))
            {
                (config as IDisposable)?.Dispose();

                needCreateNew = true;
            }
        }

        if (needCreateNew)
        {
            configs[fileInfo.FullName] = config = new JSONConfiguration(fileInfo, autoMonitor);
        }

        return config!;
    }

    /// <summary>
    /// Adds cache-related convenience members to <see cref="IConfiguration"/> instances managed by this factory.
    /// </summary>
    /// <param name="configuration">The configuration instance used as the extension receiver.</param>
    extension(IConfiguration configuration)
    {
        /// <summary>
        /// Gets the fully qualified file name associated with the current cached configuration instance.
        /// </summary>
        /// <returns>The normalized cache key for the configuration instance.</returns>
        /// <remarks>
        /// The returned value is the full path used when the instance was inserted into the factory cache.
        /// A configuration not managed by this factory cannot provide a file name through this property.
        /// </remarks>
        /// <exception cref="ArgumentNullException">
        /// Thrown when the extension target is <see langword="null"/>.
        /// </exception>
        /// <exception cref="ArgumentException">
        /// Thrown when the configuration instance is not registered in the factory cache.
        /// </exception>
        public string FileName
        {
            get
            {
                if (configuration is null)
                {
                    throw new ArgumentNullException(nameof(configuration));
                }

                // Search the cache for the matching instance and return the path used as its key.
                foreach (KeyValuePair<string, IConfiguration> item in configs)
                {
                    if (item.Value == configuration)
                    {
                        return item.Key;
                    }
                }

                throw new ArgumentException("invalid configuration");
            }
        }
    }
}
