using System.Globalization;
using System.Resources;
using Tryit.Wpf;

[assembly: LocationResource(typeof(TryitTest.Localization.Strings), "Test", "App")]
[assembly: LocationResource(typeof(TryitTest.Localization.Strings), "Test")]
[assembly: LocationResource(typeof(TryitTest.Localization.Strings))]

namespace TryitTest.Localization;

internal static class Strings
{
    private static readonly ResourceManager ResourceManager = new("TryitTest.Localization.Strings", typeof(Strings).Assembly);

    internal static CultureInfo? Culture { get; set; }

    /// <summary>
    ///  Greeting item
    /// </summary>
    internal static string? Greeting => ResourceManager.GetString("Greeting", Culture);

    /// <summary>
    /// Farewell item
    /// </summary>
    internal static string? Farewell => ResourceManager.GetString("Farewell", Culture);
}
