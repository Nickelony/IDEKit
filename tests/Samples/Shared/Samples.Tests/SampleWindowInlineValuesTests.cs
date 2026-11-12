#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleWindowInlineValuesTests
{
	private const string Script = "local a = 1\nlocal b = 2\nprint(a, b)";

	[TestMethod]
	public async Task TheValues_FollowTheCaretLine_AndAreRemovedWhenTurnedOff()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SamplePane pane = window.Workbench.LuaPane();
				SampleInlineValues values = pane.Session.Language.Values ?? throw new InvalidOperationException("The Lua pane shows no values.");

				pane.Editor.Text = Script;
				pane.Editor.TextArea.TextView.EnsureVisualLines();

				window.Workbench.Commands.RunCommand(SampleCommandIds.ToggleInlineValues);

				// The caret on the second line stops the sample there, so the two declarations above it show their values.
				pane.Editor.CaretOffset = Script.IndexOf("local b", StringComparison.Ordinal);

				await SampleTestHost.WaitUntilAsync(() => values.Current.Count == 2, "The values of the two declarations did not arrive.");

				Assert.AreSequenceEqual(["a = 1", "b = 2"], values.Current.Select(value => value.Text));

				// Moving to the last line adds the use of each variable on it, which the sample answers from the declared literal.
				pane.Editor.CaretOffset = Script.Length;

				await SampleTestHost.WaitUntilAsync(() => values.Current.Count == 4, "The values of the uses did not arrive.");

				Assert.AreSequenceEqual(["a = 1", "b = 2", "a = 1", "b = 2"], values.Current.Select(value => value.Text));

				window.Workbench.Commands.RunCommand(SampleCommandIds.ToggleInlineValues);

				Assert.IsEmpty(values.Current);
			}
		);
	}
}
