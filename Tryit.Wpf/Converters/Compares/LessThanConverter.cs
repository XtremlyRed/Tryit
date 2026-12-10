namespace Tryit.Wpf;

/// <summary>
/// Initializes a new instance of LessThanConverter, setting the comparison mode to LessThan.
/// </summary>
public class LessThanConverter : CompareConverter
{
    /// <summary>
    /// Initializes a LessThanConverter with a comparison mode set to LessThan.
    /// </summary>
    public LessThanConverter()
        : base(CompareMode.LessThan) { }
}


/// <summary>
/// Provides a XAML markup extension that converts values using less-than comparison.
/// </summary>
public class LessThanConverterExtension : CompareConverterExtension<LessThanConverter>
{

}