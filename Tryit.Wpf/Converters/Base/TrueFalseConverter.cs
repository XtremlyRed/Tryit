namespace Tryit.Wpf;

/// <summary>
/// Abstract class for converting between true/false values and a specified type. It provides properties for defining
/// true and false representations.
/// </summary>
/// <typeparam name="T">Specifies the type that will be converted to and from true/false values.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class TrueFalseConverter<T> : ValueConverterBase<T, object>, IValueConverter
{
    /// <summary>
    /// Represents a property that can hold a value indicating true. The value can be null.
    /// </summary>
    public object? True { get; set; }

    /// <summary>
    /// Represents a property that can hold a nullable object value. It is typically used to indicate a false state or
    /// condition.
    /// </summary>
    public object? False { get; set; }
}


/// <summary>
/// Provides a base markup extension for configuring true and false values in a converter.
/// </summary>
/// <typeparam name="TConverter">The type of converter created by the markup extension.</typeparam>
/// <typeparam name="T">The converter value type.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class TrueFalseConverterExtension<TConverter, T> : MarkupExtension
    where TConverter : TrueFalseConverter<T>, new()
{
    /// <summary>
    /// Represents a property that can hold a value indicating true. The value can be null.
    /// </summary>
    public object? True { get; set; }

    /// <summary>
    /// Represents a property that can hold a nullable object value. It is typically used to indicate a false state or
    /// condition.
    /// </summary>
    public object? False { get; set; }



    /// <summary>
    /// Returns the current instance of the object.
    /// </summary>
    /// <param name="serviceProvider">Provides access to services that can be used to retrieve additional information or functionality.</param>
    /// <returns>Returns the instance of the object itself.</returns>
    public sealed override object ProvideValue(IServiceProvider serviceProvider)
    {
        return ProvideValue();
    }

    /// <summary>
    /// Returns the current instance of the object.
    /// </summary>
    /// <returns>Returns the instance of the object itself.</returns>
    protected virtual TConverter ProvideValue()
    {
        return new TConverter()
        {
            True = True,
            False = False,
        };
    }
}
