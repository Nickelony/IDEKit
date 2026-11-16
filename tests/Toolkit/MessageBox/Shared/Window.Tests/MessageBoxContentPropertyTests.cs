#if AVALONIA
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Nickelony.Toolkit.SpacedPanels.Wpf;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that each look property of the content reaches the template: the table below names a property,
/// the change that sets it and what the realized template then shows, and one test runs every row.
/// A property without a row fails the completeness test.
/// </summary>
[STATestClass]
public sealed class MessageBoxContentPropertyTests
{
	private static readonly PropertyCase[] s_cases = BuildCases();

	/// <summary>The indexes of the rows, which MSTest turns into one test case each.</summary>
	public static IEnumerable<object[]> CaseIndexes()
	{
		for (int index = 0; index < s_cases.Length; index++)
			yield return [index];
	}

	/// <summary>The name of the property of a row, which the test explorer shows for the case.</summary>
	public static string CaseName(MethodInfo method, object[] data) => s_cases[(int)data[0]].Property;

	[TestMethod]
	[DynamicData(nameof(CaseIndexes), DynamicDataDisplayName = nameof(CaseName))]
	public void Property_ReachesTheTemplate(int index)
	{
		PropertyCase row = s_cases[index];
		var content = new MessageBoxContent { Icon = MessageBoxIcon.Question, Message = "Message" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[] { new("Yes", MessageBoxOutcome.Yes), new("No", MessageBoxOutcome.No) },
			_ => { }
		);

		row.Change(content);

		using IDisposable scope = TestHost.Realize(content);

		row.Verify(content);
	}

	[TestMethod]
	public void EveryLookProperty_HasARowInTheTable()
	{
		string[] properties =
		[
			.. typeof(MessageBoxContent)
				.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
				.Select(property => property.Name)
				.Where(name => name is not "Icon" and not "CornerRadius" and not "HasInput")
				.Order(StringComparer.Ordinal),
		];

		string[] rows = [.. s_cases.Select(row => row.Property).Order(StringComparer.Ordinal)];

		Assert.AreSequenceEqual(properties, rows);
	}

	[TestMethod]
	public void AMeasure_ThatIsNegativeOrNotFinite_Throws()
	{
		var content = new MessageBoxContent();

		foreach (double value in new[] { -1.0, double.NaN, double.PositiveInfinity })
		{
			Assert.Throws<ArgumentException>(() => content.MaxIconWidth = value);
			Assert.Throws<ArgumentException>(() => content.MaxIconHeight = value);
			Assert.Throws<ArgumentException>(() => content.MinButtonWidth = value);
			Assert.Throws<ArgumentException>(() => content.MinButtonHeight = value);
			Assert.Throws<ArgumentException>(() => content.IconToMessageSpacing = value);
			Assert.Throws<ArgumentException>(() => content.ButtonSpacing = value);
			Assert.Throws<ArgumentException>(() => content.MessagePanelToButtonsPanelSpacing = value);
			Assert.Throws<ArgumentException>(() => content.MinInputWidth = value);
			Assert.Throws<ArgumentException>(() => content.MessageToInputSpacing = value);
		}
	}

	[TestMethod]
	public void AMeasure_OfZero_IsValid()
	{
		var content = new MessageBoxContent { MinButtonWidth = 0, ButtonSpacing = 0 };

		Assert.AreEqual(0.0, content.MinButtonWidth);
		Assert.AreEqual(0.0, content.ButtonSpacing);
	}

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	public void MaxTextWidth_ThatIsNotPositive_Throws(double value) =>
		Assert.Throws<ArgumentException>(() => _ = new MessageBoxContent { MaxTextWidth = value });

	[TestMethod]
	public void MaxTextWidth_OfInfinity_NeverWraps()
	{
		var content = new MessageBoxContent { Message = "Text", MaxTextWidth = double.PositiveInfinity };

		using IDisposable scope = TestHost.Realize(content);

		Assert.AreEqual(double.PositiveInfinity, ((TextBlock)content.MessagePart!.Content!).MaxWidth);
	}

	[TestMethod]
	public void APadding_WithASideThatIsNegativeOrNotFinite_Throws()
	{
		var content = new MessageBoxContent();

		Assert.Throws<ArgumentException>(() => content.MessagePanelPadding = new Thickness(left: 1, top: -1, right: 1, bottom: 1));
		Assert.Throws<ArgumentException>(() => content.ButtonsPanelPadding = new Thickness(double.NaN));
	}

	[TestMethod]
	public void AnEnumProperty_ThatIsNotDefined_Throws()
	{
		var content = new MessageBoxContent();

		Assert.Throws<ArgumentException>(() => content.Icon = (MessageBoxIcon)99);
		Assert.Throws<ArgumentException>(() => content.DialogContentOrientation = (Orientation)99);
		Assert.Throws<ArgumentException>(() => content.HorizontalMessagePanelAlignment = (HorizontalAlignment)99);
		Assert.Throws<ArgumentException>(() => content.VerticalButtonContentAlignment = (VerticalAlignment)99);
	}

	[TestMethod]
	public void TheDefaults_AreTheOnesEachToolkitHasAlwaysHad()
	{
		var content = new MessageBoxContent();

		Assert.AreEqual(32.0, content.MaxIconWidth);
		Assert.AreEqual(32.0, content.MaxIconHeight);
		Assert.AreEqual(560.0, content.MaxTextWidth);
		Assert.AreEqual(Orientation.Vertical, content.DialogContentOrientation);
		Assert.AreEqual(Orientation.Horizontal, content.MessagePanelOrientation);
		Assert.AreEqual(Orientation.Horizontal, content.ButtonsPanelOrientation);
		Assert.AreEqual(HorizontalAlignment.Right, content.HorizontalButtonsPanelAlignment);
		Assert.AreEqual(VerticalAlignment.Center, content.VerticalButtonsPanelAlignment);
		Assert.AreEqual(new Thickness(20), content.MessagePanelPadding);
		Assert.AreEqual(new Thickness(12), content.ButtonsPanelPadding);
		Assert.AreEqual(MessageBoxIcon.None, content.Icon);
		Assert.IsNull(content.IconImage);
		Assert.AreEqual(12.0, content.MessageToInputSpacing);
		Assert.IsFalse(content.HasInput);

#if AVALONIA
		Assert.AreEqual(320.0, content.MinInputWidth);
		Assert.AreEqual(100.0, content.MinButtonWidth);
		Assert.AreEqual(0.0, content.MinButtonHeight);
		Assert.AreEqual(16.0, content.IconToMessageSpacing);
		Assert.AreEqual(8.0, content.ButtonSpacing);
#else
		Assert.AreEqual(280.0, content.MinInputWidth);
		Assert.AreEqual(75.0, content.MinButtonWidth);
		Assert.AreEqual(23.0, content.MinButtonHeight);
		Assert.AreEqual(12.0, content.IconToMessageSpacing);
		Assert.AreEqual(6.0, content.ButtonSpacing);
#endif // AVALONIA
	}

	private static PropertyCase[] BuildCases()
	{
		return
		[
			Row(
				nameof(MessageBoxContent.Message),
				c => c.Message = "Changed",
				c => Assert.AreEqual("Changed", ((TextBlock)c.MessagePart!.Content!).Text)
			),

			Row(
				nameof(MessageBoxContent.IconImage),
				c => c.IconImage = MessageBoxWindowTestHelpers.CreateImage(),
				c => Assert.IsNotNull(c.IconPicturePart!.Source)
			),

			Row(nameof(MessageBoxContent.MaxIconWidth), c => c.MaxIconWidth = 40, c => Assert.AreEqual(40.0, c.IconHostPart!.Width)),
			Row(nameof(MessageBoxContent.MaxIconHeight), c => c.MaxIconHeight = 41, c => Assert.AreEqual(41.0, c.IconHostPart!.Height)),

			Row(
				nameof(MessageBoxContent.MinButtonWidth),
				c => c.MinButtonWidth = 111,
				c => Assert.IsTrue(c.Buttons.All(button => button.MinWidth == 111.0))
			),

			Row(
				nameof(MessageBoxContent.MinButtonHeight),
				c => c.MinButtonHeight = 33,
				c => Assert.IsTrue(c.Buttons.All(button => button.MinHeight == 33.0))
			),

			Row(
				nameof(MessageBoxContent.MaxTextWidth),
				c => c.MaxTextWidth = 222,
				c => Assert.AreEqual(222.0, ((TextBlock)c.MessagePart!.Content!).MaxWidth)
			),

			Row(
				nameof(MessageBoxContent.IconToMessageSpacing),
				c => c.IconToMessageSpacing = 7,
				c => Assert.AreEqual(7.0, SpacingOf(ParentOf(c.IconHostPart!)))
			),

			Row(nameof(MessageBoxContent.ButtonSpacing), c => c.ButtonSpacing = 9, c => Assert.AreEqual(9.0, SpacingOf(c.ButtonsPart!))),

			Row(
				nameof(MessageBoxContent.MessagePanelToButtonsPanelSpacing),
				c => c.MessagePanelToButtonsPanelSpacing = 11,
				c => Assert.AreEqual(11.0, SpacingOf(ParentOf(ParentOf(c.IconHostPart!))))
			),

			Row(
				nameof(MessageBoxContent.MinInputWidth),
				c => c.MinInputWidth = 123,

				c =>
				{
					Assert.AreEqual(123.0, c.InputPart!.MinWidth);
					Assert.AreEqual(123.0, c.InputMessagePart!.MaxWidth);
				}
			),

			Row(
				nameof(MessageBoxContent.MessageToInputSpacing),
				c => c.MessageToInputSpacing = 5,
				c => Assert.AreEqual(5.0, SpacingOf(ParentOf(c.MessagePart!)))
			),

			Row(
				nameof(MessageBoxContent.MessagePanelPadding),
				c => c.MessagePanelPadding = new Thickness(left: 1, top: 2, right: 3, bottom: 4),
				c => Assert.AreEqual(new Thickness(left: 1, top: 2, right: 3, bottom: 4), ParentOf(c.IconHostPart!).Margin)
			),

			Row(
				nameof(MessageBoxContent.ButtonsPanelPadding),
				c => c.ButtonsPanelPadding = new Thickness(left: 5, top: 6, right: 7, bottom: 8),
				c => Assert.AreEqual(new Thickness(left: 5, top: 6, right: 7, bottom: 8), ((Border)ParentOf(c.ButtonsPart!)).Padding)
			),

			Row(
				nameof(MessageBoxContent.ButtonsPanelBackground),
				c => c.ButtonsPanelBackground = new SolidColorBrush(Colors.Magenta),
				c => Assert.AreEqual(Colors.Magenta, ColorOf(((Border)ParentOf(c.ButtonsPart!)).Background))
			),

			Row(
				nameof(MessageBoxContent.DialogContentOrientation),
				c => c.DialogContentOrientation = Orientation.Horizontal,
				c => Assert.AreEqual(Orientation.Horizontal, OrientationOf(ParentOf(ParentOf(c.IconHostPart!))))
			),

			Row(
				nameof(MessageBoxContent.MessagePanelOrientation),
				c => c.MessagePanelOrientation = Orientation.Vertical,
				c => Assert.AreEqual(Orientation.Vertical, OrientationOf(ParentOf(c.IconHostPart!)))
			),

			Row(
				nameof(MessageBoxContent.ButtonsPanelOrientation),
				c => c.ButtonsPanelOrientation = Orientation.Vertical,
				c => Assert.AreEqual(Orientation.Vertical, OrientationOf(c.ButtonsPart!))
			),

			Row(
				nameof(MessageBoxContent.HorizontalMessagePanelAlignment),
				c => c.HorizontalMessagePanelAlignment = HorizontalAlignment.Left,
				c => Assert.AreEqual(HorizontalAlignment.Left, ParentOf(c.IconHostPart!).HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxContent.VerticalMessagePanelAlignment),
				c => c.VerticalMessagePanelAlignment = VerticalAlignment.Top,
				c => Assert.AreEqual(VerticalAlignment.Top, ParentOf(c.IconHostPart!).VerticalAlignment)
			),

			Row(
				nameof(MessageBoxContent.HorizontalButtonsPanelAlignment),
				c => c.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
				c => Assert.AreEqual(HorizontalAlignment.Left, c.ButtonsPart!.HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxContent.VerticalButtonsPanelAlignment),
				c => c.VerticalButtonsPanelAlignment = VerticalAlignment.Bottom,
				c => Assert.AreEqual(VerticalAlignment.Bottom, c.ButtonsPart!.VerticalAlignment)
			),

			Row(
				nameof(MessageBoxContent.HorizontalIconAlignment),
				c => c.HorizontalIconAlignment = HorizontalAlignment.Right,
				c => Assert.AreEqual(HorizontalAlignment.Right, c.IconHostPart!.HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxContent.VerticalIconAlignment),
				c => c.VerticalIconAlignment = VerticalAlignment.Top,
				c => Assert.AreEqual(VerticalAlignment.Top, c.IconHostPart!.VerticalAlignment)
			),

			Row(
				nameof(MessageBoxContent.HorizontalMessageAlignment),
				c => c.HorizontalMessageAlignment = HorizontalAlignment.Left,
				c => Assert.AreEqual(HorizontalAlignment.Left, ParentOf(c.MessagePart!).HorizontalAlignment)
			),

			Row(
				nameof(MessageBoxContent.VerticalMessageAlignment),
				c => c.VerticalMessageAlignment = VerticalAlignment.Bottom,
				c => Assert.AreEqual(VerticalAlignment.Bottom, ParentOf(c.MessagePart!).VerticalAlignment)
			),

			Row(
				nameof(MessageBoxContent.HorizontalButtonContentAlignment),
				c => c.HorizontalButtonContentAlignment = HorizontalAlignment.Left,
				c => Assert.IsTrue(c.Buttons.All(button => button.HorizontalContentAlignment == HorizontalAlignment.Left))
			),

			Row(
				nameof(MessageBoxContent.VerticalButtonContentAlignment),
				c => c.VerticalButtonContentAlignment = VerticalAlignment.Top,
				c => Assert.IsTrue(c.Buttons.All(button => button.VerticalContentAlignment == VerticalAlignment.Top))
			),
		];
	}

	private static PropertyCase Row(string property, Action<MessageBoxContent> change, Action<MessageBoxContent> verify) =>
		new(property, change, verify);

	private static Element ParentOf(Element element)
	{
#if AVALONIA
		return (Element)element.GetVisualParent()!;
#else
		return (Element)VisualTreeHelper.GetParent(element);
#endif // AVALONIA
	}

	private static double SpacingOf(Element panel)
	{
#if AVALONIA
		return ((StackPanel)panel).Spacing;
#else
		return ((SpacedStackPanel)panel).Spacing;
#endif // AVALONIA
	}

	private static Orientation OrientationOf(Element panel)
	{
#if AVALONIA
		return ((StackPanel)panel).Orientation;
#else
		return ((SpacedStackPanel)panel).Orientation;
#endif // AVALONIA
	}

	private static Color ColorOf(object? brush)
	{
#if AVALONIA
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIA
	}

	private sealed record PropertyCase(string Property, Action<MessageBoxContent> Change, Action<MessageBoxContent> Verify);
}
