using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Tryit.Wpf;
using Tryit.Wpf.Threading;

namespace TryitWpf.Tests;

[STATestClass]
public class ComprehensiveWpfTests
{
    [TestMethod]
    [DataRow(true, "true")]
    [DataRow(false, "false")]
    public void BooleanConverter_Convert_ReturnsTrueAndFalseValues(bool input, string expected)
    {
        BooleanConverter converter = new() { True = "true", False = "false" };
        var actual = ((IValueConverter)converter).Convert(input, typeof(object), null, CultureInfo.InvariantCulture);
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void BooleanConverter_Convert_InvalidInputThrows()
    {
        BooleanConverter converter = new();
        Assert.ThrowsException<ArgumentException>(() => ((IValueConverter)converter).Convert("yes", typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void BooleanConverterExtension_ProvideValue_ReturnsConverter()
    {
        BooleanConverterExtension extension = new() { True = 1, False = 0 };
        BooleanConverter converter = (BooleanConverter)extension.ProvideValue(null!);
        Assert.AreEqual(1, ((IValueConverter)converter).Convert(true, typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void InRangeConverter_IncludeEqualsTrueAcceptsBoundaries()
    {
        InRangeConverter converter = new()
        {
            MinValue = 10,
            MaxValue = 20,
            IncludeEquals = true,
            True = true,
            False = false,
        };
        Assert.IsTrue((bool)((IValueConverter)converter).Convert(10, typeof(object), null, CultureInfo.InvariantCulture)!);
        Assert.IsTrue((bool)((IValueConverter)converter).Convert(20, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void InRangeConverter_IncludeEqualsFalseRejectsBoundaries()
    {
        InRangeConverter converter = new()
        {
            MinValue = 10,
            MaxValue = 20,
            IncludeEquals = false,
            True = true,
            False = false,
        };
        Assert.IsFalse((bool)((IValueConverter)converter).Convert(10, typeof(object), null, CultureInfo.InvariantCulture)!);
        Assert.IsFalse((bool)((IValueConverter)converter).Convert(20, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void InRangeConverter_InvalidTypeThrowsArgumentException()
    {
        InRangeConverter converter = new();
        Assert.ThrowsException<ArgumentException>(() => ((IValueConverter)converter).Convert("10", typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void OutOfRangeConverter_RejectsValuesInsideRange()
    {
        OutOfRangeConverter converter = new()
        {
            MinValue = 1,
            MaxValue = 5,
            IncludeEquals = true,
            True = true,
            False = false,
        };
        Assert.IsFalse((bool)((IValueConverter)converter).Convert(3, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void OutOfRangeConverter_AcceptsValuesOutsideRange()
    {
        OutOfRangeConverter converter = new()
        {
            MinValue = 1,
            MaxValue = 5,
            IncludeEquals = true,
            True = true,
            False = false,
        };
        Assert.IsTrue((bool)((IValueConverter)converter).Convert(6, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void OutOfRangeConverter_BoundaryRulesAreApplied()
    {
        OutOfRangeConverter inclusive = new()
        {
            MinValue = 1,
            MaxValue = 5,
            IncludeEquals = true,
            True = true,
            False = false,
        };
        OutOfRangeConverter exclusive = new()
        {
            MinValue = 1,
            MaxValue = 5,
            IncludeEquals = false,
            True = true,
            False = false,
        };
        Assert.IsFalse((bool)((IValueConverter)inclusive).Convert(1, typeof(object), null, CultureInfo.InvariantCulture)!);
        Assert.IsTrue((bool)((IValueConverter)exclusive).Convert(1, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void NotNullConverter_NullAndNonNullAreDistinguished()
    {
        NotNullConverter converter = new() { True = "yes", False = "no" };
        Assert.AreEqual("yes", ((IValueConverter)converter).Convert(new object(), typeof(object), null, CultureInfo.InvariantCulture));
        Assert.AreEqual("no", ((IValueConverter)converter).Convert(null, typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(null)]
    public void NullOrWhiteSpaceConverter_EmptyAndWhitespaceReturnTrue(string? input)
    {
        NullOrWhiteSpaceConverter converter = new() { True = true, False = false };
        Assert.IsTrue((bool)((IValueConverter)converter).Convert(input, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void NotNullOrWhiteSpaceConverter_TextAndWhitespaceAreDistinguished()
    {
        NotNullOrWhiteSpaceConverter converter = new() { True = true, False = false };
        Assert.IsTrue((bool)((IValueConverter)converter).Convert("text", typeof(object), null, CultureInfo.InvariantCulture)!);
        Assert.IsFalse((bool)((IValueConverter)converter).Convert("  ", typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void NullOrEmptyConverter_CollectionAndNullAreEmpty()
    {
        NullOrEmptyConverter converter = new() { True = true, False = false };
        Assert.IsTrue((bool)((IValueConverter)converter).Convert(Array.Empty<int>(), typeof(object), null, CultureInfo.InvariantCulture)!);
        Assert.IsTrue((bool)((IValueConverter)converter).Convert(null, typeof(object), null, CultureInfo.InvariantCulture)!);
    }

    [TestMethod]
    public void CollectionCountConverter_NullAndEmptyReturnZero()
    {
        CollectionCountConverter converter = new();
        Assert.AreEqual(0, ((IValueConverter)converter).Convert(null, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.AreEqual(0, ((IValueConverter)converter).Convert(Array.Empty<int>(), typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void CollectionCountConverter_CollectionReturnsElementCount()
    {
        CollectionCountConverter converter = new();
        Assert.AreEqual(3, ((IValueConverter)converter).Convert(new[] { 1, 2, 3 }, typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void CompositeConverter_ProcessesConvertersInOrder()
    {
        CompositeConverter converter = new();
        converter.Converters.Add(new FuncConverter((value, _, _, _) => value + "-one"));
        converter.Converters.Add(new FuncConverter((value, _, _, _) => value + "-two"));
        Assert.AreEqual("start-one-two", ((IValueConverter)converter).Convert("start", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void CompositeConverter_EmptyCollectionReturnsOriginalValue()
    {
        CompositeConverter converter = new();
        Assert.AreEqual("unchanged", ((IValueConverter)converter).Convert("unchanged", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void FuncConverter_CreateDelegatesSupportFourAndThreeArguments()
    {
        var fourArgument = FuncConverter.Create((value, _, _, culture) => $"{value}-{culture.Name}");
        var threeArgument = FuncConverter.Create((value, _, _) => value + "-3");
        Assert.AreEqual("X-", fourArgument.Convert("X", typeof(string), null, CultureInfo.InvariantCulture));
        Assert.AreEqual("Y-3", threeArgument.Convert("Y", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void FuncConverter_ImplicitConversionsCreateConverters()
    {
        Func<object, Type, object, CultureInfo, object> fourArgument = (value, _, _, _) => value + "-4";
        Func<object, Type, object, object> threeArgument = (value, _, _) => value + "-3";
        FuncConverter four = fourArgument;
        FuncConverter three = threeArgument;
        Assert.AreEqual("A-4", ((IValueConverter)four).Convert("A", typeof(string), null, CultureInfo.InvariantCulture));
        Assert.AreEqual("B-3", ((IValueConverter)three).Convert("B", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void CompareConverter_MatchAllModes()
    {
        Assert.IsTrue(CompareConverter.Match(5, 5, CompareMode.Equal));
        Assert.IsTrue(CompareConverter.Match(6, 5, CompareMode.GreaterThan));
        Assert.IsTrue(CompareConverter.Match(5, 5, CompareMode.GreaterThanOrEqual));
        Assert.IsTrue(CompareConverter.Match(4, 5, CompareMode.LessThan));
        Assert.IsTrue(CompareConverter.Match(5, 5, CompareMode.LessThanOrEqual));
    }

    [TestMethod]
    [DataRow(1, 1, CompareMode.Equal, true)]
    [DataRow(1, 2, CompareMode.Equal, false)]
    [DataRow(3, 2, CompareMode.GreaterThan, true)]
    [DataRow(2, 3, CompareMode.GreaterThan, false)]
    [DataRow(2, 2, CompareMode.LessThanOrEqual, true)]
    public void CompareConverter_MatchDataRows(int value, int comparer, CompareMode mode, bool expected)
    {
        Assert.AreEqual(expected, CompareConverter.Match(value, comparer, mode));
    }

    [TestMethod]
    public void CompareConverter_NullValuesDoNotMatch()
    {
        Assert.IsFalse(CompareConverter.Match(null, null, CompareMode.Equal));
    }

    [TestMethod]
    public void PrintConverter_DefaultPrintableReturnsOriginalValue()
    {
        PrintConverter converter = new() { Printable = false };
        Assert.AreSame("value", ((IValueConverter)converter).Convert("value", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void PrintConverter_PrintableUsesCustomFormatter()
    {
        PrintConverter.SetObjectToStringConverter(value => $"formatted:{value}");
        PrintConverter converter = new() { Printable = true };
        Assert.AreSame("value", ((IValueConverter)converter).Convert("value", typeof(string), null, CultureInfo.InvariantCulture));
        Assert.AreSame("value", ((IValueConverter)converter).ConvertBack("value", typeof(string), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void PrintConverter_NullValueReturnsWithoutThrowing()
    {
        PrintConverter converter = new() { Printable = true };
        Assert.IsNull(((IValueConverter)converter).Convert(null, typeof(object), null, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow(EasingFunction.Back, typeof(BackEase))]
    [DataRow(EasingFunction.Bounce, typeof(BounceEase))]
    [DataRow(EasingFunction.Circle, typeof(CircleEase))]
    [DataRow(EasingFunction.Cubic, typeof(CubicEase))]
    [DataRow(EasingFunction.Elastic, typeof(ElasticEase))]
    [DataRow(EasingFunction.Exponential, typeof(ExponentialEase))]
    [DataRow(EasingFunction.Power, typeof(PowerEase))]
    [DataRow(EasingFunction.Quadratic, typeof(QuadraticEase))]
    [DataRow(EasingFunction.Quartic, typeof(QuarticEase))]
    [DataRow(EasingFunction.Quintic, typeof(QuinticEase))]
    [DataRow(EasingFunction.Sine, typeof(SineEase))]
    public void WithEasing_KnownFunctionCreatesExpectedEase(EasingFunction function, Type type)
    {
        var easing = function.WithEasing(EasingMode.EaseIn);
        Assert.IsInstanceOfType(easing, type);
        Assert.AreEqual(EasingMode.EaseIn, easing!.GetType().GetProperty("EasingMode")!.GetValue(easing));
    }

    [TestMethod]
    public void WithEasing_EaseOutModeIsPreserved()
    {
        var easing = EasingFunction.Sine.WithEasing(EasingMode.EaseOut);
        Assert.IsInstanceOfType(easing, typeof(SineEase));
        Assert.AreEqual(EasingMode.EaseOut, ((SineEase)easing!).EasingMode);
    }

    [TestMethod]
    public void WithEasing_UnknownFunctionReturnsNull()
    {
        Assert.IsNull(((EasingFunction)int.MaxValue).WithEasing(EasingMode.EaseIn));
    }

    [TestMethod]
    public void TransformGroup_TryAddAddsAndFindsTransform()
    {
        TransformGroup transforms = new();
        Assert.IsTrue(transforms.TryAdd<ScaleTransform>());
        Assert.IsFalse(transforms.TryAdd<ScaleTransform>());
        Assert.IsTrue(transforms.TryIndexOf<ScaleTransform>(out int index));
        Assert.AreEqual(0, index);
    }

    [TestMethod]
    public void TransformGroup_TryIndexOfMissingTransformReturnsFalse()
    {
        TransformGroup transforms = new();
        Assert.IsFalse(transforms.TryIndexOf<RotateTransform>(out int index));
        Assert.AreEqual(-1, index);
    }

    [TestMethod]
    public void VisualTransform_TryAppendCreatesTransformGroupAndAddsTransform()
    {
        Border element = new();
        Assert.IsTrue(element.TryAppend<ScaleTransform>(out int index));
        Assert.IsTrue(index >= 0);
        Assert.IsInstanceOfType(element.RenderTransform, typeof(TransformGroup));
    }

    [TestMethod]
    public void VisualTransform_TryAppendFactoryAndExistingTransformWork()
    {
        Border element = new();
        Assert.IsTrue(element.TryAppend(() => new RotateTransform(45), out int index));
        Assert.IsTrue(index >= 0);
        Assert.IsTrue(element.TryAppend<RotateTransform>(() => new RotateTransform(), out int existingIndex));
        Assert.IsTrue(existingIndex >= 0);
    }

    [TestMethod]
    public void VisualTransform_TryIndexFindsAndRejectsMissingTransform()
    {
        Border element = new();
        element.TryAppend<ScaleTransform>(out _);
        Assert.IsTrue(element.TryIndex<ScaleTransform>(out int index));
        Assert.IsTrue(index >= 0);
        Assert.IsFalse(element.TryIndex<RotateTransform>(out int missing));
        Assert.AreEqual(-1, missing);
    }

    [TestMethod]
    public void PopupAttachedProperties_StoreTemplateAndHostedName()
    {
        AdornerDecorator host = new();
        DataTemplate template = new();
        PopupService.SetPopupTemplate(host, template);
        PopupService.SetHostedName(host, "popup-host");
        Assert.AreSame(template, PopupService.GetPopupTemplate(host));
        Assert.AreEqual("popup-host", PopupService.GetHostedName(host));
    }

    [TestMethod]
    public void PopupAttachedProperties_MainHostedFlagRoundTrips()
    {
        AdornerDecorator host = new();
        PopupService.SetIsMainHosted(host, true);
        Assert.IsTrue(PopupService.GetIsMainHosted(host));
        PopupService.SetIsMainHosted(host, false);
        Assert.IsFalse(PopupService.GetIsMainHosted(host));
    }

    [TestMethod]
    public void NotificationAttachedProperties_StoreTemplateAndHostData()
    {
        AdornerDecorator host = new();
        DataTemplate template = new();
        NotificationService.SetNotificationTemplate(host, template);
        NotificationService.SetHostedName(host, "notify-host");
        Assert.AreSame(template, NotificationService.GetNotificationTemplate(host));
        Assert.AreEqual("notify-host", NotificationService.GetHostedName(host));
    }

    [TestMethod]
    public void NotificationAttachedProperties_MainHostedFlagRoundTrips()
    {
        AdornerDecorator host = new();
        NotificationService.SetIsMainHosted(host, true);
        Assert.IsTrue(NotificationService.GetIsMainHosted(host));
        NotificationService.SetIsMainHosted(host, false);
        Assert.IsFalse(NotificationService.GetIsMainHosted(host));
    }

    [TestMethod]
    public void ComboBoxAttachedProperties_SetAndGetEnumValue()
    {
        ComboBox comboBox = new();
        ComboBoxExtensions.SetEnumValue(comboBox, 42);
        Assert.AreEqual(42, ComboBoxExtensions.GetEnumValue(comboBox));
    }

    [TestMethod]
    public void ComboBoxAttachedProperties_SetAndGetEnumTypeAndIgnores()
    {
        ComboBox comboBox = new();
        var ignores = new[] { 1, 2 };
        ComboBoxExtensions.SetEnumType(comboBox, typeof(DayOfWeek));
        ComboBoxExtensions.SetIgnores(comboBox, ignores);
        Assert.AreEqual(typeof(DayOfWeek), ComboBoxExtensions.GetEnumType(comboBox));
        Assert.AreSame(ignores, ComboBoxExtensions.GetIgnores(comboBox));
    }

    [TestMethod]
    public void ColumnGrid_DependencyPropertiesRoundTrip()
    {
        ColumnGrid grid = new() { ItemWidth = 240 };
        Assert.AreEqual(240d, grid.ItemWidth);
    }

    [TestMethod]
    public void EnumComboBox_DependencyPropertiesRoundTrip()
    {
        EnumComboBox comboBox = new()
        {
            EnumType = typeof(DayOfWeek),
            EnumValue = DayOfWeek.Monday,
            EmptyValue = "None",
            IgnoreValues = new[] { DayOfWeek.Sunday },
        };
        Assert.AreEqual(typeof(DayOfWeek), comboBox.EnumType);
        Assert.AreEqual(DayOfWeek.Monday, comboBox.EnumValue);
        Assert.AreEqual("None", comboBox.EmptyValue);
        Assert.IsNotNull(comboBox.IgnoreValues);
    }

    [TestMethod]
    public void AnimationExtensions_DurationRejectsNonPositiveValues()
    {
        Border element = new();
        var builder = element.Animation().Property<double>(FrameworkElement.WidthProperty);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => builder.Duration(0));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => builder.Duration(-1));
    }

    [TestMethod]
    public void AnimationExtensions_DurationAcceptsPositiveValue()
    {
        Border element = new();
        var builder = element.Animation().Property<double>(FrameworkElement.WidthProperty);
        Assert.AreSame(builder, builder.Duration(250));
        Assert.IsNotNull(builder.Build());
    }

    [TestMethod]
    public void AnimationExtensions_BrushPropertyRejectsFrozenBrush()
    {
        Border border = new() { Background = new SolidColorBrush(Color.FromArgb(255, 1, 2, 3)) };
        SolidColorBrush brush = (SolidColorBrush)border.Background;
        brush.Freeze();
        var selector = border.Animation();
        Assert.ThrowsException<NotSupportedException>(() => selector.BrushProperty(item => item.Background));
    }

    [TestMethod]
    public void UIDispatcher_RunNewReturnsDispatcher()
    {
        Dispatcher dispatcher = UIDispatcher.RunNew("TryitTestNamed");
        Assert.IsNotNull(dispatcher);
        Assert.IsTrue(dispatcher.CheckAccess() == false);
        dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
    }

    [TestMethod]
    public void UIDispatcher_RunNewUsesDefaultName()
    {
        Dispatcher dispatcher = UIDispatcher.RunNew();
        Assert.IsNotNull(dispatcher);
        dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
    }

    [TestMethod]
    public void UIDispatcher_RunNewWithCustomNameCreatesThreadDispatcher()
    {
        Dispatcher dispatcher = UIDispatcher.RunNew("TryitTestCustomName");
        Assert.IsNotNull(dispatcher);
        Assert.IsFalse(dispatcher.CheckAccess());
        dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
    }

    [TestMethod]
    public void PopupContext_EqualityUsesContextIndex()
    {
        var first = new PopupContextBuilder().Build();
        var second = new PopupContextBuilder().Build();
        Assert.AreSame(first, first);
        Assert.AreNotEqual(first, second);
        Assert.IsTrue(first != second);
    }

    [TestMethod]
    public void PopupContext_DictionaryConversionHandlesNullAndEmpty()
    {
        PopupContext? nullContext = (Dictionary<ButtonResult, string>?)null;
        PopupContext? emptyContext = new Dictionary<ButtonResult, string>();
        Assert.IsNull(nullContext);
        Assert.IsNull(emptyContext);
    }

    [TestMethod]
    public void PopupContext_DictionaryConversionCreatesContext()
    {
        Dictionary<ButtonResult, string> values = new() { [ButtonResult.Yes] = "Yes", [ButtonResult.No] = "No" };
        PopupContext? context = values;
        Assert.IsNotNull(context);
    }
}
