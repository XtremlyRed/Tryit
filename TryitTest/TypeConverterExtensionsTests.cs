using Tryit;

namespace TryitTest;

[TestClass]
[DoNotParallelize]
public class TypeConverterExtensionsTests
{
    [TestMethod]
    public void ConvertTo_WhenSourceTypeMatchesTargetType_ReturnsOriginalValue()
    {
        int source = 42;
        Assert.AreEqual(source, TypeConverterExtensions.Typed(source).To<int>());
    }

    [TestMethod]
    public void ConvertTo_StringToInt_ConvertsSuccessfully()
    {
        Assert.AreEqual(123, TypeConverterExtensions.Typed("123").To<int>());
    }

    [TestMethod]
    public void ConvertTo_InvalidConversion_ThrowsInvalidCastException()
    {
        Assert.ThrowsException<InvalidCastException>(() => TypeConverterExtensions.Typed("not a number").To<int>());
    }

    [TestMethod]
    public void ConvertTo_WithCustomConverter_UsesRegisteredConverter()
    {
        SourceType source = new() { Value = 42 };
        TypeConverterExtensions.ConvertRegister<SourceType, TargetType>(s => new TargetType { Value = s.Value });
        var result = TypeConverterExtensions.Typed(source).To<TargetType>();
        Assert.AreEqual(source.Value, result.Value);
    }

    [TestMethod]
    public void ConvertTo_NullValue_ReturnsNullForReferenceAndNullableTypes()
    {
        string? referenceSource = null;
        int? nullableSource = null;
        Assert.IsNull(referenceSource.Typed().To<string?>());
        Assert.IsNull(nullableSource.Typed().To<int?>());
    }

    [TestMethod]
    public void ConvertTo_NullValue_ThrowsForNonNullableValueType()
    {
        string? source = null;
        Assert.ThrowsException<InvalidCastException>(() => TypeConverterExtensions.Typed(source).To<int>());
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
        Assert.AreEqual(12L, TypeConverterExtensions.Typed(12).To<long>());
        Assert.AreEqual(12, TypeConverterExtensions.Typed(12L).To<int>());
        Assert.AreEqual(12.5m, TypeConverterExtensions.Typed("12.5").To<decimal>(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual("12.5", TypeConverterExtensions.Typed(12.5m).To<string>(System.Globalization.CultureInfo.InvariantCulture));
        Assert.AreEqual(true, TypeConverterExtensions.Typed("true").To<bool>());
        Assert.AreEqual('x', TypeConverterExtensions.Typed("x").To<char>());
        Assert.AreEqual("True", TypeConverterExtensions.Typed(true).To<string>());
        Assert.AreEqual("x", TypeConverterExtensions.Typed('x').To<string>());
        Assert.AreEqual(TestEnum.Second, TypeConverterExtensions.Typed("second").To<TestEnum>());
        Assert.AreEqual("Second", TypeConverterExtensions.Typed(TestEnum.Second).To<string>());
        Assert.AreEqual(2, TypeConverterExtensions.Typed<TestEnum?>(TestEnum.Second).To<int?>());
        Assert.AreEqual(5L, TypeConverterExtensions.Typed<int?>(5).To<long?>());
        Assert.AreEqual(42, TypeConverterExtensions.Typed(42).To<int>());
    }

    [TestMethod]
    public void ConvertRegister_CustomConverterIsUsed()
    {
        TypeConverterExtensions.ConvertRegister<int, Uri>(value => new Uri($"https://example.com/{value}"));
        Assert.AreEqual(new Uri("https://example.com/8"), TypeConverterExtensions.Typed(8).To<Uri>());
    }

    [TestMethod]
    public void ConvertRegister_NullableSourceAndTarget_UsesUnderlyingTypes()
    {
        TypeConverterExtensions.ConvertRegister<int?, long?>(value => value + 10);
        Assert.AreEqual(15L, TypeConverterExtensions.Typed<int?>(5).To<long?>());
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
        TypeConverterExtensions.ConvertRegister<string, double>(double.Parse);

        // Act
        string stringResult = TypeConverterExtensions.Typed(42).To<string>();
        double doubleResult = TypeConverterExtensions.Typed(stringResult).To<double>();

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
        Task[] tasks = new Task[threadCount];
        bool[] results = new bool[threadCount];

        // Act
        for (int i = 0; i < threadCount; i++)
        {
            int index = i;
            tasks[i] = Task.Run(() =>
            {
                try
                {
                    string result = TypeConverterExtensions.Typed(index).To<string>();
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

    private enum TestEnum
    {
        First = 1,
        Second = 2,
    }

    private enum OtherEnum
    {
        Second = 2,
    }

    private class SourceType
    {
        public int Value { get; set; }
    }

    private class TargetType
    {
        public int Value { get; set; }
    }
}
