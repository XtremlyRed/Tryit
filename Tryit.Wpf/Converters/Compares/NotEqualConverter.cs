namespace Tryit.Wpf;

/// <summary>
/// Initializes a new instance of NotEqualConverter, setting the comparison mode to NotEqual.
/// </summary>
public class NotEqualConverter : CompareConverter
{
    /// <summary>
    /// Initializes a NotEqualConverter with a comparison mode set to NotEqual. This sets up the converter for not-equal
    /// comparisons.
    /// </summary>
    public NotEqualConverter()
        : base(CompareMode.NotEqual) { }
}


/// <summary>
/// Provides a markup extension that creates a converter for checking whether two values are not equal.
/// </summary>
public class NotEqualConverterExtension : CompareConverterExtension<NotEqualConverter>
{

}