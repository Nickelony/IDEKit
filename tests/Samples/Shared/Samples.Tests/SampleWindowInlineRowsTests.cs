using System.IO;
#if AVALONIA
using AvaloniaEdit.Rendering;

namespace Nickelony.Samples.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the rows that a line of the sample editor reserves above its text: a code lens and the removed lines
/// of an inline review.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleWindowInlineRowsTests
{
	private const string Declaration = "local function greet(name)";

	[TestMethod]
	public async Task ALineWithACodeLensAndTheRemovedLinesOfAReview_ReservesARowForEach()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SamplePane pane = window.Workbench.LuaPane();
				SampleCodeLenses lenses = pane.Session.Language.Lenses ?? throw new InvalidOperationException("The Lua pane shows no lenses.");

				await SampleTestHost.WaitUntilAsync(() => lenses.Current.Count > 0, "The lenses did not arrive.");

				TextView textView = pane.Editor.TextArea.TextView;

				int declaration = pane.Editor.Text.IndexOf(Declaration, StringComparison.Ordinal);
				int line = pane.Editor.Document.GetLineByOffset(declaration).LineNumber;

				textView.EnsureVisualLines();

				double lineHeight = textView.DefaultLineHeight;
				double withLens = (textView.GetVisualLine(line) ?? throw new InvalidOperationException("The line is not shown.")).Height;

				Assert.IsGreaterThan(lineHeight * 1.8, withLens, "The lens row is a second row above the declaration.");

				// An outside write that changes the declaration shows the old text of that line as a block above it, where the lens row already stands.
				string written = pane.Editor.Text.Replace(Declaration, "local function greet(name, extra)", StringComparison.Ordinal);

				await SampleTestHost.WaitUntilAsync(() => TryWrite(pane.FilePath, written), "The file could not be written.");

				await SampleTestHost.WaitUntilAsync(
					() => window.Workbench.Reviews.FindOutsideReview(pane.FilePath) is not null,
					"The write opened no review."
				);

				await SampleTestHost.WaitUntilAsync(
					() =>
					{
						textView.EnsureVisualLines();
						return textView.GetVisualLine(line) is { } visual && visual.Height > withLens + (lineHeight * 0.5);
					},

					"The block of the review did not add its row to the line of the lens."
				);

				Assert.AreEqual(
					expected: lineHeight * 3.0,
					actual: textView.GetVisualLine(line)!.Height,
					delta: lineHeight * 0.3,
					message: "A lens row, one removed line and the text stack."
				);
			}
		);
	}

	private static bool TryWrite(string path, string text)
	{
		try
		{
			File.WriteAllText(path, text);
			return true;
		}
		catch (IOException)
		{
			return false;
		}
	}
}
