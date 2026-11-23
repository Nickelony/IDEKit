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
	public void TheText_OfTheButtonsAndTheCounter_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable host = HostTextBlockStyle.Install();

		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
#if AVALONIA
			DispatcherTestHelpers.PumpUntilIdle();
#else
			// A control that no window shows applies the template of a nested control only when that control is realized as well.
			for (int pass = 0; pass < 2; pass++)
			{
				foreach (FrameworkElement part in TestHost.FindVisualDescendants<FrameworkElement>(bar).ToArray())
					_ = part.ApplyTemplate();
			}

			bar.Measure(new Size(800.0, 600.0));
			bar.Arrange(new Rect(0.0, 0.0, 800.0, 600.0));
			bar.UpdateLayout();
#endif // AVALONIA

			Assert.IsTrue(TestHost.FindVisualDescendants<TextBlock>(bar).Any(static block => block.GetType() == typeof(TextBlock)), "The buttons draw their glyphs as text.");
			Assert.IsEmpty(HostTextBlockStyle.Offenders(bar), "The text takes the foreground of its button from the bar.");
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
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(bar.FindBoxPart!.Background));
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
			Assert.AreSame(input, bar.FindBoxPart!.Background);
			Assert.AreSame(input, bar.ReplaceBoxPart!.Background);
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
