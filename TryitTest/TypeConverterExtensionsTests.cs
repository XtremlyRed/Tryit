using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tryit;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public class TypeConverterExtensionsTests
{
    [TestMethod]
    public void ConvertTo_WhenSourceTypeMatchesTargetType_ReturnsOriginalValue()
    {
        var source = 42;
        Assert.AreEqual(source, TypeConverterExtensions.Typed(source).ConvertTo<int>());
    }

    [TestMethod]
    public void ConvertTo_StringToInt_ConvertsSuccessfully()
    {
        Assert.AreEqual(123, TypeConverterExtensions.Typed("123").ConvertTo<int>());
    }

    [TestMethod]
    public void ConvertTo_InvalidConversion_ThrowsInvalidCastException()
    {
        Assert.ThrowsException<InvalidCastException>(() => TypeConverterExtensions.Typed("not a number").ConvertTo<int>());
    }

    [TestMethod]
    public void ConvertTo_WithCustomConverter_UsesRegisteredConverter()
    {
        var source = new SourceType { Value = 42 };
        TypeConverterExtensions.ConvertRegister<SourceType, TargetType>(s => new TargetType { Value = s.Value });
        var result = TypeConverterExtensions.Typed(source).ConvertTo<TargetType>();
        Assert.AreEqual(source.Value, result.Value);
    }

    [TestMethod]
    public void ConvertTo_NullValue_ReturnsNullForReferenceAndNullableTypes()
    {
        string? referenceSource = null;
        int? nullableSource = null;
        Assert.IsNull(TypeConverterExtensions.Typed(referenceSource).ConvertTo<string?>());
        Assert.IsNull(TypeConverterExtensions.Typed(nullableSource).ConvertTo<int?>());
    }

    [TestMethod]
    public void ConvertTo_NullValue_ThrowsForNonNullableValueType()
    {
        string? source = null;
        Assert.ThrowsException<InvalidCastException>(() => TypeConverterExtensions.Typed(source).ConvertTo<int>());
    }

    [TestMethod]
    public void PublicApi_DoesNotExposeObjectParametersOrLegacyConvertToMethods()
    {
        var methods = typeof(TypeConverterExtensions).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        Assert.IsFalse(methods.Any(method => method.Name == "ConvertTo"));
        Assert.IsFalse(methods.Any(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(object))));
    }

    [TestMethod]
    public void ConvertTo_StronglyTypedSource_ConvertsWithoutObjectSourcePath()
    {
        Assert.AreEqual(12L, TypeConverterExtensions.Typed(12).ConvertTo<long>());
        Assert.AreEqual(12, TypeConverterExtensions.Typed(12L).ConvertTo<int>());
        Assert.AreEqual(12.5m, TypeConverterExtensions.Typed("12.5").ConvertTo<decimal>(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual("12.5", TypeConverterExtensions.Typed(12.5m).ConvertTo<string>(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(true, TypeConverterExtensions.Typed("true").ConvertTo<bool>());
        Assert.AreEqual('x', TypeConverterExtensions.Typed("x").ConvertTo<char>());
        Assert.AreEqual("True", TypeConverterExtensions.Typed(true).ConvertTo<string>());
        Assert.AreEqual("x", TypeConverterExtensions.Typed('x').ConvertTo<string>());
        Assert.AreEqual(TestEnum.Second, TypeConverterExtensions.Typed("second").ConvertTo<TestEnum>());
        Assert.AreEqual("Second", TypeConverterExtensions.Typed(TestEnum.Second).ConvertTo<string>());
        Assert.AreEqual((int?)2, TypeConverterExtensions.Typed<TestEnum?>(TestEnum.Second).ConvertTo<int?>());
        Assert.AreEqual(5L, TypeConverterExtensions.Typed<int?>(5).ConvertTo<long?>());
        Assert.AreEqual(42, TypeConverterExtensions.Typed(42).ConvertTo<int>());
    }

    [TestMethod]
    public void ConvertRegister_CustomConverterIsUsed()
    {
        TypeConverterExtensions.ConvertRegister<int, Uri>(value => new Uri($"https://example.com/{value}"));
        Assert.AreEqual(new Uri("https://example.com/8"), TypeConverterExtensions.Typed(8).ConvertTo<Uri>());
    }

    [TestMethod]
    public void ConvertRegister_NullableSourceAndTarget_UsesUnderlyingTypes()
    {
        TypeConverterExtensions.ConvertRegister<int?, long?>(value => value + 10);
        Assert.AreEqual(15L, TypeConverterExtensions.Typed<int?>(5).ConvertTo<long?>());
    }

    [TestMethod]
    public void ConvertRegister_NullConverter_ThrowsArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => TypeConverterExtensions.ConvertRegister<int, string>(null!));
    }

    [TestMethod]
    public void AppendConverter_RegisterMultipleConverters_WorksCorrectly()
    {
        // Arrange
        TypeConverterExtensions.ConvertRegister<int, string>(i => i.ToString());
        TypeConverterExtensions.ConvertRegister<string, double>(s => double.Parse(s));

        // Act
        string stringResult = TypeConverterExtensions.Typed(42).ConvertTo<string>();
        double doubleResult = TypeConverterExtensions.Typed(stringResult).ConvertTo<double>();

        // Assert
        Assert.AreEqual("42", stringResult, "First conversion should work");
        Assert.AreEqual(42.0, doubleResult, "Second conversion should work");
    }

    [TestMethod]
    public void ConvertTo_ConcurrentAccess_HandlesMultipleThreads()
    {
        // Arrange
        TypeConverterExtensions.ConvertRegister<int, string>(i => i.ToString());
        const int threadCount = 10;
        var tasks = new Task[threadCount];
        var results = new bool[threadCount];

        // Act
        for (int i = 0; i < threadCount; i++)
        {
            var index = i;
            tasks[i] = Task.Run(() =>
            {
                try
                {
                    string result = TypeConverterExtensions.Typed(index).ConvertTo<string>();
                    results[index] = result == index.ToString();
                }
                catch
                {
                    results[index] = false;
                }
            });
        }
        Task.WaitAll(tasks);

        // Assert
        CollectionAssert.DoesNotContain(results, false, "All conversions should succeed in concurrent scenario");
    }

    private enum TestEnum { First = 1, Second = 2 }
    private enum OtherEnum { Second = 2 }

    private class SourceType
    {
        public int Value { get; set; }
    }

    private class TargetType
    {
        public int Value { get; set; }
    }
}
