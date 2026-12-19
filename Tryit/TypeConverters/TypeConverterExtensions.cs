using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Tryit;

/// <summary>
/// Provides strongly typed conversions between primitive, nullable, and enum types, with optional culture selection
/// and strongly typed custom converter registration.
/// </summary>
public static class TypeConverterExtensions
{
    /// <summary>Maps source and target types to strongly typed custom converters.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    private static readonly ConcurrentDictionary<(Type From, Type To), Delegate> typedConverters = new();

    /// <summary>Starts a strongly typed conversion without routing the source through object.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TypedConversion<TFrom> Typed<TFrom>(this TFrom value)
    {
        return new(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CanBeNull<T>()
    {
        return !typeof(T).IsValueType || Nullable.GetUnderlyingType(typeof(T)) is not null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsNull<T>(T value)
    {
        return !typeof(T).IsValueType ? value is null : Nullable.GetUnderlyingType(typeof(T)) is not null && EqualityComparer<T>.Default.Equals(value, default!);
    }

    private static TTo ConvertTyped<TFrom, TTo>(TFrom from, CultureInfo? culture)
    {
        culture ??= CultureInfo.CurrentCulture;
        if (IsNull(from))
        {
            return CanBeNull<TTo>() ? default! : throw new InvalidCastException($"Cannot convert null to non-nullable type {typeof(TTo)}.");
        }

        if (typedConverters.TryGetValue((typeof(TFrom), typeof(TTo)), out Delegate? registered))
        {
            return ((Func<TFrom, TTo>)registered)(from);
        }

        try
        {
            return TypedConverterCache<TFrom, TTo>.Converter(from, culture);
        }
        catch (FormatException exception)
        {
            throw new InvalidCastException($"Cannot convert {typeof(TFrom)} to {typeof(TTo)} using culture {culture.Name}.", exception);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidCastException($"Cannot convert {typeof(TFrom)} to {typeof(TTo)} using culture {culture.Name}.", exception);
        }
    }

    /// <summary>
    /// Registers a converter function for transforming one type to another within a type conversion mapping.
    /// </summary>
    /// <typeparam name="TFrom">Represents the source type that will be converted from.</typeparam>
    /// <typeparam name="TTo">Represents the target type that will be converted to.</typeparam>
    /// <param name="converter">A function that defines how to convert from the source type to the target type.</param>
    public static void ConvertRegister<TFrom, TTo>(Func<TFrom, TTo> converter)
    {
        if (converter is null)
        {
            throw new ArgumentNullException(nameof(converter));
        }
        typedConverters[(typeof(TFrom), typeof(TTo))] = converter;
    }

    /// <summary>A strongly typed conversion source that infers its input type and lets the caller specify only the target type.</summary>
    public readonly ref struct TypedConversion<TFrom>
    {
        private readonly TFrom value;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal TypedConversion(TFrom value)
        {
            this.value = value;
        }

        /// <summary>Converts the source value to the requested type using the current culture.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TTo ConvertTo<TTo>()
        {
            return ConvertTyped<TFrom, TTo>(value, CultureInfo.CurrentCulture);
        }

        /// <summary>Converts the source value to the requested type using the specified culture.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public TTo ConvertTo<TTo>(CultureInfo? culture)
        {
            return ConvertTyped<TFrom, TTo>(value, culture);
        }
    }

    private static class TypedConverterCache<TFrom, TTo>
    {
        internal static readonly Func<TFrom, CultureInfo, TTo> Converter = Create();

        private static Func<TFrom, CultureInfo, TTo> Create()
        {
            ParameterExpression source = Expression.Parameter(typeof(TFrom), "source");
            ParameterExpression culture = Expression.Parameter(typeof(CultureInfo), "culture");
            Type sourceType = typeof(TFrom);
            Type targetType = typeof(TTo);
            Type sourceCore = Nullable.GetUnderlyingType(sourceType) ?? sourceType;
            Type targetCore = Nullable.GetUnderlyingType(targetType) ?? targetType;

            if (sourceType == targetType)
            {
                return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(Expression.Convert(source, targetType), source, culture).Compile();
            }

            if (sourceType == typeof(string) && targetCore.IsEnum)
            {
                MethodInfo parse = typeof(TypedConverterCache<TFrom, TTo>).GetMethod(nameof(ParseEnum), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(targetCore);
                Expression parsed = Expression.Call(parse, source, culture);
                if (Nullable.GetUnderlyingType(targetType) is not null)
                {
                    parsed = Expression.Convert(parsed, targetType);
                }

                return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(parsed, source, culture).Compile();
            }

            if (sourceType == typeof(string) && targetCore == typeof(bool))
            {
                Expression parsed = Expression.Call(typeof(bool), nameof(bool.Parse), Type.EmptyTypes, source);
                if (Nullable.GetUnderlyingType(targetType) is not null)
                {
                    parsed = Expression.Convert(parsed, targetType);
                }

                return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(parsed, source, culture).Compile();
            }

            if (sourceType == typeof(string) && targetCore == typeof(char))
            {
                Expression parsed = Expression.Call(typeof(TypedConverterCache<TFrom, TTo>), nameof(ParseChar), Type.EmptyTypes, source);
                if (Nullable.GetUnderlyingType(targetType) is not null)
                {
                    parsed = Expression.Convert(parsed, targetType);
                }

                return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(parsed, source, culture).Compile();
            }

            if (targetType == typeof(string) && (IsNumeric(sourceCore) || sourceCore.IsEnum || sourceCore == typeof(bool)))
            {
                bool hasValue = Nullable.GetUnderlyingType(sourceType) is not null;
                Expression value = hasValue ? Expression.Property(source, "Value") : source;
                MethodInfo? toString = IsNumeric(sourceCore) ? sourceCore.GetMethod(nameof(ToString), new[] { typeof(IFormatProvider) }) : sourceCore.GetMethod(nameof(ToString), Type.EmptyTypes);
                if (toString is not null)
                {
                    MethodCallExpression formatted = IsNumeric(sourceCore) ? Expression.Call(value, toString, culture) : Expression.Call(value, toString);
                    Expression body = hasValue ? Expression.Condition(Expression.Property(source, "HasValue"), formatted, Expression.Constant(null, typeof(string))) : formatted;
                    return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(body, source, culture).Compile();
                }
            }

            if (sourceType == typeof(string) && IsNumeric(targetCore))
            {
                MethodInfo? parse = targetCore.GetMethod("Parse", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(IFormatProvider) }, null);
                if (parse is not null)
                {
                    Expression parsed = Expression.Call(parse, source, culture);
                    if (Nullable.GetUnderlyingType(targetType) is not null)
                    {
                        parsed = Expression.Convert(parsed, targetType);
                    }

                    return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(parsed, source, culture).Compile();
                }
            }

            if ((IsNumeric(sourceCore) || sourceCore.IsEnum) && (IsNumeric(targetCore) || targetCore.IsEnum))
            {
                Expression value = source;
                if (sourceCore.IsEnum)
                {
                    value = Expression.Convert(value, Nullable.GetUnderlyingType(sourceType) is null ? Enum.GetUnderlyingType(sourceCore) : typeof(Nullable<>).MakeGenericType(Enum.GetUnderlyingType(sourceCore)));
                }

                value = targetCore.IsEnum ? Expression.ConvertChecked(value, Nullable.GetUnderlyingType(targetType) is null ? Enum.GetUnderlyingType(targetCore) : typeof(Nullable<>).MakeGenericType(Enum.GetUnderlyingType(targetCore))) : Expression.ConvertChecked(value, targetType);
                if (targetCore.IsEnum)
                {
                    value = Expression.Convert(value, targetType);
                }

                return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(value, source, culture).Compile();
            }

            NewExpression exception = Expression.New(typeof(InvalidCastException).GetConstructor(new[] { typeof(string) })!, Expression.Constant($"No strongly typed converter is available from {sourceType} to {targetType}. Register one with ConvertRegister."));
            UnaryExpression throwExpression = Expression.Throw(exception, targetType);
            return Expression.Lambda<Func<TFrom, CultureInfo, TTo>>(throwExpression, source, culture).Compile();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static TEnum ParseEnum<TEnum>(string value, CultureInfo culture)
            where TEnum : struct, Enum
        {
            return Enum.TryParse(value, ignoreCase: true, out TEnum result) ? result : throw new ArgumentException($"'{value}' is not a valid {typeof(TEnum)} value.", nameof(value));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static char ParseChar(string value)
        {
            return value.Length != 1 ? throw new FormatException("A single character is required.") : value[0];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool IsNumeric(Type type)
        {
            return Type.GetTypeCode(type) switch
            {
                TypeCode.Byte or TypeCode.SByte or TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64 or TypeCode.Single or TypeCode.Double or TypeCode.Decimal or TypeCode.Char => true,
                _ => false,
            };
        }
    }
}
