#if AVALONIA
namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Measures the keystroke of a quick pick over a long list: a keystroke replaces the rows of the list, so the list
/// templates its visible containers again, and the count of realized containers must not follow the number of rows.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class QuickPickPresenterPerformanceTests
{
	private const int RowCount = 5000;

	// The list shows ten rows; the virtualizing panel may keep a few more than that around the viewport.
	private const int MaxRealizedRows = 30;

	public required TestContext TestContext { get; set; }

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Typing_OverALongList_RealizesOnlyTheVisibleRows()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.AddRange(Enumerable.Range(0, RowCount).Select(index => ScriptedQuickPickProvider.Item($"item{index:D4}")));

		using var host = new QuickPickPresenterTestHost(provider);

		OpenWithRows(host);

		string[] queries = ["i", "it", "ite", "item", "item1", "item12", "item123", "item12", "item1", "item", "ite", "it", "i"];

		// The first keystrokes warm up the layout and the first templates.
		Type(host, "x");
		Type(host, string.Empty);

		int mostRealized = 0;

		foreach (string query in queries)
		{
			Type(host, query);
			mostRealized = Math.Max(mostRealized, TestQuickPickInput.RealizedRowCount(host.Presenter.List));
		}

		Assert.IsLessThan(MaxRealizedRows, mostRealized, "A keystroke realizes the visible rows, whatever the number of rows.");
	}

	private static void OpenWithRows(QuickPickPresenterTestHost host)
	{
		host.Open();

		host.PumpUntil("the list to hold the first rows", () => host.Presenter.List.Items.Count > 100);
		TestQuickPickInput.UpdateLayout(host.Presenter.List);
	}

	// Types the text, waits for the controller to publish the rows that answer it, and lays the list out, which templates the visible containers.
	// The measure is the count of containers, which a closed session would not change, so a session that the machine dismissed, such as by a
	// change of the foreground window in another process, is opened again instead of failing the measure.
	private void Type(QuickPickPresenterTestHost host, string text)
	{
		if (!host.Controller.State.IsOpen)
		{
			TestContext.WriteLine($"The session was dismissed before '{text}', so the test opens it again. {host.DescribeState()}");
			OpenWithRows(host);
		}

		IReadOnlyList<QuickPickRow> before = host.Controller.State.Rows;

		host.Type(text);

		host.PumpUntil($"the rows that answer '{text}'", () => !ReferenceEquals(host.Controller.State.Rows, before));
		DispatcherTestHelpers.PumpUntilIdle();
		TestQuickPickInput.UpdateLayout(host.Presenter.List);
	}
}
