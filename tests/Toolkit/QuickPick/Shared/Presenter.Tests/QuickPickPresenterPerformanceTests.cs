using System.Diagnostics;

#if AVALONIAQUICKPICK
namespace Nickelony.Toolkit.QuickPick.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.QuickPick.Wpf.Tests;

#endif // AVALONIAQUICKPICK

/// <summary>
/// Measures the keystroke of a quick pick over a long list: a keystroke replaces the rows of the list, so the list templates
/// its visible containers again, and the count of realized containers must not follow the number of rows.
/// </summary>
[STATestClass]
#if !AVALONIAQUICKPICK
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class QuickPickPresenterPerformanceTests
{
	private const int RowCount = 5000;

	// The list shows ten rows; the virtualizing panel may keep a few more than that around the viewport.
	private const int MaxRealizedRows = 30;

	// A generous bound for a development machine under load: the measure is a smoke check that the cost stays near the visible rows.
	private static readonly TimeSpan s_keystrokeBudget = TimeSpan.FromMilliseconds(250.0);

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public void Typing_OverALongList_RealizesOnlyTheVisibleRowsAndStaysWithinTheBudget()
	{
		var provider = new ScriptedQuickPickProvider();

		provider.Items.AddRange(Enumerable.Range(0, RowCount).Select(index => ScriptedQuickPickProvider.Item($"item{index:D4}")));

		using var host = new QuickPickPresenterTestHost(provider);

		host.Open();

		DispatcherTestHelpers.PumpUntil(() => host.Presenter.List.Items.Count > 100);
		TestQuickPickInput.UpdateLayout(host.Presenter.List);

		string[] queries = ["i", "it", "ite", "item", "item1", "item12", "item123", "item12", "item1", "item", "ite", "it", "i"];

		// The first keystrokes warm up the layout and the first templates.
		Type(host, "x");
		Type(host, string.Empty);

		var elapsed = new List<TimeSpan>();
		int mostRealized = 0;

		foreach (string query in queries)
		{
			long start = Stopwatch.GetTimestamp();

			Type(host, query);

			elapsed.Add(Stopwatch.GetElapsedTime(start));
			mostRealized = Math.Max(mostRealized, TestQuickPickInput.RealizedRowCount(host.Presenter.List));
		}

		TimeSpan slowest = elapsed.Max();

		Assert.IsLessThan(MaxRealizedRows, mostRealized, "A keystroke realizes the visible rows, whatever the number of rows.");
		Assert.IsLessThan(s_keystrokeBudget, slowest, "A keystroke over a long list stays near the cost of the visible rows.");
	}

	// Types the text, waits for the controller to publish the rows that answer it, and lays the list out, which templates the visible containers.
	private static void Type(QuickPickPresenterTestHost host, string text)
	{
		IReadOnlyList<QuickPickRow> before = host.Controller.State.Rows;

		host.Type(text);

		DispatcherTestHelpers.PumpUntil(() => !ReferenceEquals(host.Controller.State.Rows, before));
		DispatcherTestHelpers.PumpUntilIdle();
		TestQuickPickInput.UpdateLayout(host.Presenter.List);
	}
}
