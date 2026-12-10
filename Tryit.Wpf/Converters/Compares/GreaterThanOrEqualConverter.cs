namespace Tryit.Wpf;

/// <summary>
/// Initializes a new instance of the GreaterThanOrEqualConverter class. It sets the comparison mode to
/// GreaterThanOrEqual.
/// </summary>
public class GreaterThanOrEqualConverter : CompareConverter
{
    /// <summary>
    /// Initializes a new instance of the GreaterThanOrEqualConverter class. It sets the comparison mode to
    /// GreaterThanOrEqual.
    /// </summary>
    public GreaterThanOrEqualConverter()
        : base(CompareMode.GreaterThanOrEqual) { }
}


/// <summary>
/// Provides a markup extension for converting values using a greater-than-or-equal comparison.
/// </summary>
public class GreaterThanOrEqualConverterExtension : CompareConverterExtension<GreaterThanOrEqualConverter>
{

}