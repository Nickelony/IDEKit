using Avalonia.Controls;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>Verifies that the Problems tab names its counts and that its filter box cuts the list.</summary>
[TestClass]
public sealed class SampleWindowProblemsTabTests
{
	[TestMethod]
	public async Task ProblemsTab_NamesItsCounts_AndTheFilterBoxCutsTheList()
	{
		using var directory = new TemporaryDirectory("sample-avalonia-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				SamplePane settings = window.Workbench.SettingsPane();
				settings.Editor.Text = "{\n  \"tabSize\": 4   \n}";

				await SampleTestHost.WaitUntilAsync(
					() => settings.Session.Language.Diagnostics?.Current.Any(diagnostic => diagnostic.Code == "trailing-whitespace") == true,
					"The trailing-whitespace diagnostic did not arrive."
				);

				window.Workbench.Tabs.ActivePane = settings;

				TabItem tab = window
					.GetVisualDescendants()
					.OfType<TabItem>()
					.Single(candidate => candidate.Header is string header && header.StartsWith("Problems", StringComparison.Ordinal));

				Assert.AreEqual(window.Workbench.Panels.ProblemsTitle, tab.Header);
				Assert.StartsWith("Problems (", (string)tab.Header!);

				TextBox filter = window
					.GetVisualDescendants()
					.OfType<TextBox>()
					.Single(candidate => candidate.PlaceholderText == "Filter the problems");

				// The box raises its text change after the text is set, so the list follows on a later turn of the dispatcher.
				filter.Text = "no problem holds this text";

				await SampleTestHost.WaitUntilAsync(() => window.Workbench.Panels.Problems.Count == 0, "The filter did not cut the list.");

				Assert.EndsWith("; 0 of 1 shown)", (string)tab.Header!);

				filter.Text = string.Empty;

				await SampleTestHost.WaitUntilAsync(
					() => window.Workbench.Panels.Problems.Count == 1,
					"Clearing the filter did not bring the problem back."
				);

				Assert.DoesNotContain("shown", (string)tab.Header!);
			}
		);
	}
}
