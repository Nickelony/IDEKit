using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the find bar as a lookless control: its template finds every part, its look comes from keys, and its state
/// lives in the bar.
/// </summary>
[STATestClass]
public sealed class FindBarThemeTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static Brush CreateBrush(Color color) => new SolidColorBrush(color);

	// The background that a box shows: its own on Avalonia, and the frame around it on WPF, where the box itself is transparent.
	private static Brush? SurfaceOf(TextBox box)
	{
#if AVALONIA
		return box.Background;
#else
		DependencyObject? parent = VisualTreeHelper.GetParent(box);

		while (parent is not null and not Border)
			parent = VisualTreeHelper.GetParent(parent);

		return (parent as Border)?.Background;
#endif
	}

	private static Color ResourceColorOf(FindBar bar, object key)
	{
#if AVALONIA
		Assert.IsTrue(bar.TryFindResource(key, bar.ActualThemeVariant, out object? value), "The theme defines the key.");

		return ColorOf((Brush)value!);
#else
		return ColorOf((Brush)bar.FindResource(key));
#endif
	}

	// The contrast ratio of two opaque colors, from their relative luminance as the Web Content Accessibility Guidelines define it.
	private static double ContrastRatio(Color first, Color second)
	{
		double a = RelativeLuminance(first);
		double b = RelativeLuminance(second);

		return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
	}

	private static double RelativeLuminance(Color color)
	{
		static double Linear(byte channel)
		{
			double value = channel / 255.0;

			return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
		}

		return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
	}

	[TestMethod]
	public void Realize_FindsThePartsOfTheDefaultTemplate()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			Assert.IsNotNull(bar.FindBoxPart);
			Assert.IsNotNull(bar.ReplaceBoxPart);
			Assert.IsNotNull(bar.MatchCasePart);
			Assert.IsNotNull(bar.SummaryPart);
			Assert.AreEqual(1, bar.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void TheText_OfTheCounter_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable host = TextBlockStyleTestHelpers.Install();

		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			TextBlockStyleTestHelpers.LayOut(bar);

			Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(bar), "The text takes the foreground of its button from the bar.");
		}
	}

	[TestMethod]
	public void Realize_GivesTheBarAndItsBoxesTheLightValuesOfTheirKeys()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			Assert.AreEqual(Color.FromRgb(0xF3, 0xF3, 0xF3), ColorOf(bar.Background));
			Assert.AreEqual(Color.FromRgb(0x1F, 0x1F, 0x1F), ColorOf(bar.Foreground));
			Assert.AreEqual(Color.FromRgb(0xC8, 0xC8, 0xC8), ColorOf(bar.BorderBrush));
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(SurfaceOf(bar.FindBoxPart!)));
		}
	}

	[TestMethod]
	public void Realize_GivesTheLightQueryBoxAnEdgeOfAtLeastThreeToOneAgainstItsBackdropAndItself()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			Color edge = ResourceColorOf(bar, EditorResourceKeys.FindBarInputBorderBrush);

			Assert.AreEqual(255, edge.A, "The edge is opaque at rest.");

			// Non-text contrast of a boundary, which the box needs against the bar around it and against its own background.
			Assert.IsGreaterThanOrEqualTo(3.0, ContrastRatio(edge, ColorOf(bar.Background)));
			Assert.IsGreaterThanOrEqualTo(3.0, ContrastRatio(edge, ColorOf(SurfaceOf(bar.FindBoxPart!))));
		}
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnTheBar_ChangesThePartWithoutATemplate()
	{
		Brush input = CreateBrush(Color.FromRgb(0x12, 0x34, 0x56));
		Brush background = CreateBrush(Color.FromRgb(0x65, 0x43, 0x21));

		var bar = new FindBar(TestHost.CreateEditor("foo"));

		bar.Resources[EditorResourceKeys.FindBarInputBackground] = input;
		bar.Resources[EditorResourceKeys.FindBarBackground] = background;

		using (TestHost.Realize(bar))
		{
			Assert.AreSame(input, SurfaceOf(bar.FindBoxPart!));
			Assert.AreSame(input, SurfaceOf(bar.ReplaceBoxPart!));
			Assert.AreSame(background, bar.Background);
		}
	}

	[TestMethod]
	public void Realize_AfterTheQueryWasSetOnABarWithoutATemplate_MovesTheQueryIntoTheBoxes()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo bar foo"));

		bar.Query = new FindQuery("foo", MatchCase: true);
		bar.ReplaceText = "baz";
		bar.PreserveCase = true;

		using (TestHost.Realize(bar))
		{
			Assert.AreEqual("foo", bar.FindBoxPart!.Text);
			Assert.AreEqual("baz", bar.ReplaceBoxPart!.Text);
			Assert.IsTrue(bar.MatchCasePart!.IsChecked);
			Assert.AreEqual(new FindQuery("foo", MatchCase: true), bar.Query);
			Assert.IsTrue(bar.PreserveCase);
		}
	}

	[TestMethod]
	public void Open_AndSearching_NeverAppliesTheTemplateAgain()
	{
		TextEditor editor = TestHost.CreateEditor("foo bar foo");
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("foo");

			bar.FindNext();
			bar.FindNext();

			bar.FindPrevious();

			bar.Close();
			bar.Open(showReplace: false);

			Assert.AreEqual(1, bar.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Open_WithShowReplace_RaisesTheStateTheTemplateTriggersOn()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			Assert.IsFalse(bar.IsReplaceVisible);

			bar.Open(showReplace: true);

			Assert.IsTrue(bar.IsReplaceVisible);
		}
	}

	[TestMethod]
	public void Query_WithNoMatch_ShowsTheProblemStateAndTheText()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("zzz");

			Assert.IsTrue(bar.HasProblem);
			Assert.AreEqual("No results", bar.SummaryText);
			Assert.AreEqual("No results", bar.SummaryPart!.Text);

			bar.Query = new FindQuery("foo");

			Assert.IsFalse(bar.HasProblem);
		}
	}
}
