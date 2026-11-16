using Nickelony.Toolkit.Commands;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the editing comforts of the Edit, Transform, Navigate and View menus: new lines, text transforms,
/// cut to the end of a line, the matching bracket and the zoom, run through the command runner with no window open.
/// </summary>
[STATestClass]
public sealed class SampleComfortCommandTests
{
	private static Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id, SamplePane pane) =>
		workbench.Commands.Runner.RunAsync(CommandRunRequest.Create(id, new DocumentArguments(pane.FilePath)));

	private static Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id) =>
		workbench.Commands.Runner.RunAsync(new CommandRunRequest(id));

	private static void AssertCompleted(CommandRunResult result) => Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);

	private static TAnswer Read<TAnswer>(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.ReadValue<TAnswer>() ?? throw new AssertFailedException("The command answered nothing.");
	}

	[TestMethod]
	public async Task InsertLineBelow_AfterABlockOpener_StartsAnIndentedLineAndPutsTheCaretOnIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "if x then\nend";
				pane.Editor.CaretOffset = 9;

				ChangedDocument changed = Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.InsertLineBelow, pane));

				Assert.AreEqual("if x then\n    \nend", pane.Editor.Text);
				Assert.AreEqual(14, pane.Editor.CaretOffset);
				Assert.AreEqual(pane.Editor.Text.Length, changed.TextLength);
			}
		);
	}

	[TestMethod]
	public async Task InsertLineAbove_BeforeAnIndentedLine_StartsALineAtThatIndentation()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "  a()\n  b()";
				pane.Editor.CaretOffset = 8;

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.InsertLineAbove, pane));

				Assert.AreEqual("  a()\n  \n  b()", pane.Editor.Text);
				Assert.AreEqual(8, pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task ToggleCase_ChangesTheWordAtTheCaretAsOneUndoStep()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local value = 1";
				pane.Editor.Document.UndoStack.ClearAll();
				pane.Editor.CaretOffset = 8;

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.ToggleCase, pane));
				Assert.AreEqual("local VALUE = 1", pane.Editor.Text);

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.ToggleCase, pane));
				Assert.AreEqual("local value = 1", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task Transforms_ChangeTheTextAsOneUndoStepEach()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				(string Id, string Text, int Start, int Length, string Expected)[] cases =
				[
					(SampleCommandIds.SortLinesAscending, "b\na\nc", 0, 5, "a\nb\nc"),
					(SampleCommandIds.SortLinesDescending, "b\na\nc", 0, 5, "c\nb\na"),
					(SampleCommandIds.ReverseLines, "a\nb\nc", 0, 5, "c\nb\na"),
					(SampleCommandIds.RemoveDuplicateLines, "a\nb\na", 0, 5, "a\nb"),
					(SampleCommandIds.TrimLineWhitespace, "a \nb\t", 0, 5, "a\nb"),
					(SampleCommandIds.ConvertToTitleCase, "foo_bar", 0, 7, "Foo Bar"),
					(SampleCommandIds.ConvertToCamelCase, "foo_bar", 0, 7, "fooBar"),
					(SampleCommandIds.ConvertToSnakeCase, "fooBar", 0, 6, "foo_bar"),
					(SampleCommandIds.ConvertToKebabCase, "fooBar", 0, 6, "foo-bar"),
					(SampleCommandIds.SwapCharacters, "abcd", 2, 0, "acbd"),
					(SampleCommandIds.SwapWords, "foo bar", 3, 0, "bar foo"),
				];

				foreach ((string id, string text, int start, int length, string expected) in cases)
				{
					pane.Editor.Text = text;
					pane.Editor.Document.UndoStack.ClearAll();
					pane.Editor.Select(start, length);

					Read<ChangedDocument>(await RunAsync(workbench, id, pane));
					Assert.AreEqual(expected, pane.Editor.Text, id);

					pane.Editor.Document.UndoStack.Undo();
					Assert.AreEqual(text, pane.Editor.Text, id);
				}
			}
		);
	}

	[TestMethod]
	public async Task CutToLineEnd_RemovesTheRestOfTheLine()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "abc def\nghi";
				pane.Editor.CaretOffset = 3;

				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.CutToLineEnd, pane));
				Assert.AreEqual("abc\nghi", pane.Editor.Text);

				// At the end of a line the line break goes, so the next line joins it.
				Read<ChangedDocument>(await RunAsync(workbench, SampleCommandIds.CutToLineEnd, pane));
				Assert.AreEqual("abcghi", pane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task GoToMatchingBracket_MovesTheCaretToThePartnerAndAnswersTheSelection()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "print((1 + 2) * 3)";
				pane.Editor.CaretOffset = 5;

				SelectionReading reading = Read<SelectionReading>(await RunAsync(workbench, SampleCommandIds.GoToMatchingBracket, pane));

				Assert.AreEqual(17, pane.Editor.CaretOffset);
				Assert.AreEqual(17, reading.CaretOffset);
				Assert.AreEqual(0, reading.Length);
			}
		);
	}

	[TestMethod]
	public async Task GoToMatchingBracket_WhereTheCaretTouchesNoBracket_IsUnavailable()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local x = 1";
				pane.Editor.CaretOffset = 6;

				CommandRunResult result = await RunAsync(workbench, SampleCommandIds.GoToMatchingBracket, pane);

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, result.Message);
				Assert.AreEqual(6, pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task Zoom_ChangesTheFontOfEveryEditorAndResetGivesTheSettingsSizeBack()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane lua = workbench.LuaPane();
				SamplePane settings = workbench.SettingsPane();

				workbench.Tabs.ActivePane = lua;

				double size = workbench.Tabs.Settings.FontSize;

				AssertCompleted(await RunAsync(workbench, SampleCommandIds.ZoomIn));

				Assert.AreEqual(size + 1.0, lua.Editor.FontSize);
				Assert.AreEqual(size + 1.0, settings.Editor.FontSize);

				AssertCompleted(await RunAsync(workbench, SampleCommandIds.ZoomOut));
				AssertCompleted(await RunAsync(workbench, SampleCommandIds.ZoomOut));

				Assert.AreEqual(size - 1.0, lua.Editor.FontSize);

				AssertCompleted(await RunAsync(workbench, SampleCommandIds.ResetZoom));

				Assert.AreEqual(size, lua.Editor.FontSize);
				Assert.AreEqual(size, settings.Editor.FontSize);
			}
		);
	}

	[TestMethod]
	public async Task TogglePasteReindent_TurnsTheReindentationOfEveryEditorOffAndOn()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				Assert.IsTrue(workbench.Tabs.PasteReindentEnabled);
				Assert.IsTrue(workbench.LuaPane().Session.Editing.IsPasteReindentEnabled);

				AssertCompleted(await RunAsync(workbench, SampleCommandIds.TogglePasteReindent));

				Assert.IsFalse(workbench.Tabs.PasteReindentEnabled);
				Assert.IsFalse(workbench.LuaPane().Session.Editing.IsPasteReindentEnabled);
				Assert.IsFalse(workbench.SettingsPane().Session.Editing.IsPasteReindentEnabled);

				AssertCompleted(await RunAsync(workbench, SampleCommandIds.TogglePasteReindent));

				Assert.IsTrue(workbench.LuaPane().Session.Editing.IsPasteReindentEnabled);
			}
		);
	}
}
