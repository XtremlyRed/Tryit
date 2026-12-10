namespace Tryit.Wpf;

/// <summary>
/// Initializes a LessThanOrEqualConverter instance, setting the comparison mode to LessThanOrEqual.
/// </summary>
public class LessThanOrEqualConverter : CompareConverter
{
    /// <summary>
    /// Initializes a new instance of the LessThanOrEqualConverter class. It sets the comparison mode to LessThanOrEqual.
    /// </summary>
    public LessThanOrEqualConverter()
        : base(CompareMode.LessThanOrEqual) { }
}


/// <summary>
/// Provides a markup extension for comparing values using a less-than-or-equal-to comparison.
/// </summary>
public class LessThanOrEqualConverterExtension : CompareConverterExtension<LessThanOrEqualConverter>
{

}