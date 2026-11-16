using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>Verifies that a double click on a link of the Output tab opens the file it names.</summary>
[TestClass]
public sealed class SampleWindowOutputLinkTests
{
	[TestMethod]
	public async Task DoubleClick_OnAFileOfTheOutput_OpensItsTabAtTheLine()
	{
		using var directory = new TemporaryDirectory("sample-avalonia-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				const string Line = "lib/util.lua:2:3: error: unexpected symbol";

				// A run brings the Output tab to the front, so the box that holds the text is laid out and under the pointer.
				window.Workbench.OutputLog.Append(Line, reveal: true);

				TextBox box = window
					.GetVisualDescendants()
					.OfType<TextBox>()
					.Single(candidate => candidate.IsReadOnly && candidate.Text?.Contains(Line, StringComparison.Ordinal) == true);

				await SampleTestHost.WaitUntilAsync(
					() => box.IsEffectivelyVisible && box.GetVisualDescendants().OfType<TextPresenter>().Any(),
					"The Output tab was not laid out."
				);

				TextPresenter presenter = box.GetVisualDescendants().OfType<TextPresenter>().First();

				// The point is over the "util" of the path, one character in from where the link starts.
				Rect character = presenter.TextLayout.HitTestTextPosition(Line.IndexOf("util", StringComparison.Ordinal) + 1);

				Point point =
					presenter.TranslatePoint(character.Center, window) ?? throw new InvalidOperationException("The text is not in the window.");

				window.MouseDown(point, MouseButton.Left);
				window.MouseUp(point, MouseButton.Left);
				window.MouseDown(point, MouseButton.Left);
				window.MouseUp(point, MouseButton.Left);

				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");

				await SampleTestHost.WaitUntilAsync(
					() => window.Workbench.Tabs.ActivePane?.FilePath == utilPath,
					"The double click did not open the file of the link."
				);

				SamplePane pane = window.Workbench.Tabs.ActivePane!;

				Assert.AreEqual(TextLineMap.Build(pane.Editor.Text).GetOffset(new TextPosition(1, 2)), pane.Editor.CaretOffset);
			}
		);
	}
}
