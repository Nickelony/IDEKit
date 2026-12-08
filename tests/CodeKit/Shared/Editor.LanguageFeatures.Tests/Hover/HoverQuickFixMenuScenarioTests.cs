using Microsoft.Extensions.Logging;
#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the link of a hovered diagnostic over a real editor and the presenters a host wires: that clicking it opens the
/// code action menu with the quick fixes of that diagnostic, that the menu stays open, and that a second click leaves
/// one menu.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class HoverQuickFixMenuScenarioTests
{
	[TestMethod]
	public void ClickingTheRow_OpensTheCodeActionMenuWithTheQuickFixesOfTheDiagnosticAndKeepsItOpen()
	{
		using var host = new HoverQuickFixTestHost();

		host.ShowRow();
		host.ClickRow();

		Assert.IsFalse(host.Hover.IsOpen);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Menus);

		ContextMenu menu = host.Menus.Single();

		Assert.IsTrue(menu.IsOpen);
		Assert.AreSequenceEqual(["Trim it", "Remove the line"], host.TitlesOf(menu));
		Assert.AreEqual(0, host.CaretOffset);

		// A menu that the dispatcher closes while it drains was opened while the click still held something.
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(menu.IsOpen);
		Assert.HasCount(1, host.Menus);
	}

	[TestMethod]
	public void PressingTheRow_KeepsThePopupOpen()
	{
		using var host = new HoverQuickFixTestHost();

		host.ShowRow();
		host.PressRow();

		Assert.IsTrue(host.Hover.IsOpen, "A press on the row closed the popup, so the release never reached the link.");
	}

	[TestMethod]
	public void ClickingTheRow_ListsTheQuickFixesOfTheDiagnosticAndNotTheActionsOfTheCaret()
	{
		using var host = new HoverQuickFixTestHost();

		host.ShowRow();
		host.ClickRow();

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Menus);

		Assert.AreEqual("Caret action", host.CaretActionTitle);
		Assert.AreSequenceEqual(["Trim it", "Remove the line"], host.TitlesOf(host.Menus.Single()));
		Assert.AreSequenceEqual([HoverQuickFixTestHost.Diagnostic], host.LastRequestedDiagnostics);
	}

	[TestMethod]
	public void ClickingTheRowWhileTheMenuIsOpen_ReplacesTheMenuAndLeavesOneOpen()
	{
		using var host = new HoverQuickFixTestHost();

		host.ShowRow();
		host.ClickRow();

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Menus);

		host.ShowRow();
		host.ClickRow();

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(2, host.Menus);

		Assert.AreEqual(1, host.Menus.Count(static menu => menu.IsOpen));
		Assert.IsFalse(host.Menus[0].IsOpen);
		Assert.IsTrue(host.Menus[1].IsOpen);
		Assert.AreSequenceEqual(["Trim it", "Remove the line"], host.TitlesOf(host.Menus[1]));
	}

	[TestMethod]
	public void ClickingTheRowTwiceBeforeTheMenuOpens_OpensOneMenu()
	{
		using var host = new HoverQuickFixTestHost();

		host.ShowRow();

		object? content = host.Content;

		HoverQuickFixTestHelpers.ClickRow(content);
		HoverQuickFixTestHelpers.ClickRow(content);

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.HasCount(1, host.Menus);
		Assert.IsTrue(host.Menus[0].IsOpen);
	}

	[TestMethod]
	public void ClickingTheRowWhenTheMenuHookThrows_ContainsTheFaultLogsItAndOpensNoMenu()
	{
		using var logger = new RecordingLogger();
		using var host = new HoverQuickFixTestHost(configureMenu: static _ => throw new InvalidOperationException("The menu hook failed."), logger);

		host.ShowRow();
		host.ClickRow();

		DispatcherTestHelpers.PumpUntilIdle();

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(logger.Entries);

		Assert.AreEqual(1014, entry.EventId.Id);
		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.AreEqual("The menu hook failed.", entry.ExceptionMessage);
		Assert.IsFalse(host.Hover.IsOpen);
		Assert.IsFalse(host.Menus.Any(static menu => menu.IsOpen));
	}
}
