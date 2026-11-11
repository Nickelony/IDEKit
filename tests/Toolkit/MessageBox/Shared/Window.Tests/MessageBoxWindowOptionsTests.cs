#if AVALONIAMESSAGEBOX
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIAMESSAGEBOX

/// <summary>
/// Verifies the record of the options from one source for both toolkits: the default of every option is the default of the original library
/// of that toolkit, each option rejects a value that cannot work, and a <c>with</c> expression copies without touching the original.
/// </summary>
[STATestClass]
public sealed class MessageBoxWindowOptionsTests
{
	private static readonly MessageBoxWindowOptions s_default = MessageBoxWindowOptions.Default;

	[TestMethod]
	public void Default_EveryOption_HasTheDefaultOfTheOriginalLibrary()
	{
		Dictionary<string, Action<object?>> expected = ExpectedDefaults();

		string[] settings = typeof(MessageBoxWindowOptions)
			.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.Select(property => property.Name)
			.Where(name => name != "EqualityContract")
			.Order(StringComparer.Ordinal)
			.ToArray();

		Assert.AreSequenceEqual(expected.Keys.Order(StringComparer.Ordinal), settings);

		foreach (string setting in settings)
		{
			object? actual = typeof(MessageBoxWindowOptions).GetProperty(setting)!.GetValue(s_default);

			try
			{
				expected[setting](actual);
			}
			catch (AssertFailedException exception)
			{
				throw new AssertFailedException($"The default of {setting} is wrong. {exception.Message}", exception);
			}
		}
	}

	[TestMethod]
	public void Default_TheGlyphGeometriesAreTheFluentIcons()
	{
		Assert.AreEqual(new Rect(x: 4, y: 4, width: 40, height: 40), Rounded(s_default.QuestionPathIconGeometry.Bounds));
		Assert.AreEqual(new Rect(x: 2, y: 2, width: 20, height: 20), Rounded(s_default.ErrorPathIconGeometry.Bounds));
		Assert.AreEqual(new Rect(x: 2, y: 2, width: 24, height: 24), Rounded(s_default.InformationPathIconGeometry.Bounds));
		Assert.IsGreaterThan(18.0, s_default.WarningPathIconGeometry.Bounds.Width);
		Assert.IsGreaterThan(18.0, s_default.WarningPathIconGeometry.Bounds.Height);
	}

	[TestMethod]
	public void Default_IsTheInstanceOfTheDefaultsOfEveryOption() => Assert.AreEqual(new MessageBoxWindowOptions(), s_default);

	[TestMethod]
	public void With_CopiesTheOptionsAndLeavesTheOriginalAlone()
	{
		double buttonSpacing = s_default.ButtonSpacing;

		MessageBoxWindowOptions changed = s_default with { ButtonSpacing = buttonSpacing + 5.0 };

		Assert.AreNotSame(s_default, changed);
		Assert.AreNotEqual(s_default, changed);
		Assert.AreEqual(buttonSpacing, s_default.ButtonSpacing);
		Assert.AreEqual(buttonSpacing + 5.0, changed.ButtonSpacing);
		Assert.AreSame(s_default.Labels, changed.Labels);
	}

	[TestMethod]
	public void ANullReferenceOption_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { Labels = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { QuestionPathIconGeometry = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { ErrorPathIconGeometry = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { WarningPathIconGeometry = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { InformationPathIconGeometry = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { QuestionPathIconBrush = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { ErrorPathIconBrush = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { WarningPathIconBrush = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { InformationPathIconBrush = null! });
#if !AVALONIAMESSAGEBOX
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = s_default with { ButtonsPanelBackground = null! });
#endif // AVALONIAMESSAGEBOX
	}

	[TestMethod]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void AMeasure_ThatIsNegativeOrNotFinite_Throws(double value)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MaxIconWidth = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MaxIconHeight = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MinButtonWidth = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MinButtonHeight = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { IconToMessageSpacing = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { ButtonSpacing = value });
#if AVALONIAMESSAGEBOX
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MessagePanelToButtonsPanelSpacing = value });
#endif // AVALONIAMESSAGEBOX
	}

	[TestMethod]
	public void AMeasure_OfZero_IsValid()
	{
		MessageBoxWindowOptions zero = s_default with { MaxIconWidth = 0.0, MinButtonWidth = 0.0, ButtonSpacing = 0.0 };

		Assert.AreEqual(0.0, zero.MaxIconWidth);
		Assert.AreEqual(0.0, zero.MinButtonWidth);
		Assert.AreEqual(0.0, zero.ButtonSpacing);
	}

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	public void MaxTextWidth_ThatIsNotPositive_Throws(double value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MaxTextWidth = value });

	[TestMethod]
	public void MaxTextWidth_OfInfinity_NeverWraps() =>
		Assert.AreEqual(double.PositiveInfinity, (s_default with { MaxTextWidth = double.PositiveInfinity }).MaxTextWidth);

	[TestMethod]
	public void APadding_WithASideThatIsNegativeOrNotFinite_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { WindowPadding = new Thickness(left: -1.0, top: 0.0, right: 0.0, bottom: 0.0) });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { WindowPadding = new Thickness(left: 0.0, top: double.NaN, right: 0.0, bottom: 0.0) });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { WindowPadding = new Thickness(left: 0.0, top: 0.0, right: double.PositiveInfinity, bottom: 0.0) });
#if !AVALONIAMESSAGEBOX
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MessagePanelPadding = new Thickness(left: 0.0, top: 0.0, right: 0.0, bottom: -1.0) });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { ButtonsPanelPadding = new Thickness(double.NaN) });
#endif // AVALONIAMESSAGEBOX
	}

	[TestMethod]
	public void AnEnumOption_ThatIsNotDefined_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { DialogContentOrientation = (Orientation)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { MessagePanelOrientation = (Orientation)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { ButtonsPanelOrientation = (Orientation)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { HorizontalMessagePanelAlignment = (HorizontalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { VerticalMessagePanelAlignment = (VerticalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { HorizontalButtonsPanelAlignment = (HorizontalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { VerticalButtonsPanelAlignment = (VerticalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { HorizontalIconAlignment = (HorizontalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { VerticalIconAlignment = (VerticalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { HorizontalMessageAlignment = (HorizontalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { VerticalMessageAlignment = (VerticalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { WindowStartupLocation = (WindowStartupLocation)99 });
#if AVALONIAMESSAGEBOX
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { HorizontalButtonContentAlignment = (HorizontalAlignment)99 });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = s_default with { VerticalButtonContentAlignment = (VerticalAlignment)99 });
#endif // AVALONIAMESSAGEBOX
	}

	private static Rect Rounded(Rect rect) =>
		new(x: Math.Round(rect.X, 1), y: Math.Round(rect.Y, 1), width: Math.Round(rect.Width, 1), height: Math.Round(rect.Height, 1));

	private static Action<object?> Is(object? expected) => actual => Assert.AreEqual(expected, actual);

	private static Action<object?> IsSolid(byte red, byte green, byte blue)
	{
		return actual =>
		{
#if AVALONIAMESSAGEBOX
			Assert.AreEqual(Color.FromRgb(red, green, blue), ((ISolidColorBrush)actual!).Color);
#else
			Assert.AreEqual(Color.FromRgb(red, green, blue), ((SolidColorBrush)actual!).Color);
			Assert.IsTrue(((SolidColorBrush)actual).IsFrozen, "A brush shared by every window is frozen.");
#endif // AVALONIAMESSAGEBOX
		};
	}

	private static Action<object?> IsGeometry() => actual => Assert.IsNotNull(actual);

	private static Dictionary<string, Action<object?>> ExpectedDefaults()
	{
		Dictionary<string, Action<object?>> expected = new(StringComparer.Ordinal)
		{
			[nameof(MessageBoxWindowOptions.Labels)] = actual => Assert.AreSame(MessageBoxLabels.Default, actual),
			[nameof(MessageBoxWindowOptions.DefaultButtonStyleKey)] = Is(null),
			[nameof(MessageBoxWindowOptions.QuestionPathIconGeometry)] = IsGeometry(),
			[nameof(MessageBoxWindowOptions.ErrorPathIconGeometry)] = IsGeometry(),
			[nameof(MessageBoxWindowOptions.WarningPathIconGeometry)] = IsGeometry(),
			[nameof(MessageBoxWindowOptions.InformationPathIconGeometry)] = IsGeometry(),
			[nameof(MessageBoxWindowOptions.QuestionPathIconBrush)] = IsSolid(64, 128, 255),
			[nameof(MessageBoxWindowOptions.ErrorPathIconBrush)] = IsSolid(255, 64, 64),
			[nameof(MessageBoxWindowOptions.WarningPathIconBrush)] = IsSolid(255, 128, 64),
			[nameof(MessageBoxWindowOptions.InformationPathIconBrush)] = IsSolid(64, 128, 255),
			[nameof(MessageBoxWindowOptions.CustomIcon)] = Is(null),
			[nameof(MessageBoxWindowOptions.QuestionIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.ErrorIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.WarningIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.InformationIconOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.MaxIconWidth)] = Is(32.0),
			[nameof(MessageBoxWindowOptions.MaxIconHeight)] = Is(32.0),
			[nameof(MessageBoxWindowOptions.MaxTextWidth)] = Is(560.0),
			[nameof(MessageBoxWindowOptions.DialogContentOrientation)] = Is(Orientation.Vertical),
			[nameof(MessageBoxWindowOptions.MessagePanelOrientation)] = Is(Orientation.Horizontal),
			[nameof(MessageBoxWindowOptions.ButtonsPanelOrientation)] = Is(Orientation.Horizontal),
			[nameof(MessageBoxWindowOptions.HorizontalMessagePanelAlignment)] = Is(HorizontalAlignment.Center),
			[nameof(MessageBoxWindowOptions.VerticalMessagePanelAlignment)] = Is(VerticalAlignment.Center),
			[nameof(MessageBoxWindowOptions.HorizontalButtonsPanelAlignment)] = Is(HorizontalAlignment.Right),
			[nameof(MessageBoxWindowOptions.VerticalButtonsPanelAlignment)] = Is(VerticalAlignment.Center),
			[nameof(MessageBoxWindowOptions.HorizontalIconAlignment)] = Is(HorizontalAlignment.Center),
			[nameof(MessageBoxWindowOptions.VerticalIconAlignment)] = Is(VerticalAlignment.Center),
			[nameof(MessageBoxWindowOptions.HorizontalMessageAlignment)] = Is(HorizontalAlignment.Center),
			[nameof(MessageBoxWindowOptions.VerticalMessageAlignment)] = Is(VerticalAlignment.Center),
			[nameof(MessageBoxWindowOptions.WindowStartupLocation)] = Is(WindowStartupLocation.CenterOwner),
			[nameof(MessageBoxWindowOptions.ShowInTaskbar)] = Is(false),
			[nameof(MessageBoxWindowOptions.Topmost)] = Is(false),
			[nameof(MessageBoxWindowOptions.WindowStyleOverrideKey)] = Is(null),
			[nameof(MessageBoxWindowOptions.ButtonStyleOverrideKey)] = Is(null),
#if AVALONIAMESSAGEBOX
			[nameof(MessageBoxWindowOptions.WindowPadding)] = Is(new Thickness(20)),
			[nameof(MessageBoxWindowOptions.MinButtonWidth)] = Is(100.0),
			[nameof(MessageBoxWindowOptions.MinButtonHeight)] = Is(0.0),
			[nameof(MessageBoxWindowOptions.IconToMessageSpacing)] = Is(16.0),
			[nameof(MessageBoxWindowOptions.ButtonSpacing)] = Is(8.0),
			[nameof(MessageBoxWindowOptions.ShowTitleBarIcon)] = Is(true),
			[nameof(MessageBoxWindowOptions.MessagePanelToButtonsPanelSpacing)] = Is(20.0),
			[nameof(MessageBoxWindowOptions.HorizontalButtonContentAlignment)] = Is(HorizontalAlignment.Center),
			[nameof(MessageBoxWindowOptions.VerticalButtonContentAlignment)] = Is(VerticalAlignment.Center),
#else
			[nameof(MessageBoxWindowOptions.WindowPadding)] = Is(new Thickness(0)),
			[nameof(MessageBoxWindowOptions.MinButtonWidth)] = Is(75.0),
			[nameof(MessageBoxWindowOptions.MinButtonHeight)] = Is(23.0),
			[nameof(MessageBoxWindowOptions.IconToMessageSpacing)] = Is(12.0),
			[nameof(MessageBoxWindowOptions.ButtonSpacing)] = Is(6.0),
			[nameof(MessageBoxWindowOptions.ShowTitleBarIcon)] = Is(false),
			[nameof(MessageBoxWindowOptions.UsePathIcons)] = Is(false),
			[nameof(MessageBoxWindowOptions.OwnerHandle)] = Is((nint)0),
			[nameof(MessageBoxWindowOptions.PlaysSound)] = Is(true),
			[nameof(MessageBoxWindowOptions.SoundOverride)] = Is(null),
			[nameof(MessageBoxWindowOptions.MessagePanelPadding)] = Is(new Thickness(20)),
			[nameof(MessageBoxWindowOptions.ButtonsPanelPadding)] = Is(new Thickness(12)),
			[nameof(MessageBoxWindowOptions.ButtonsPanelBackground)] = actual => Assert.AreSame(SystemColors.ControlBrush, actual),
#endif // AVALONIAMESSAGEBOX
		};

		return expected;
	}
}
