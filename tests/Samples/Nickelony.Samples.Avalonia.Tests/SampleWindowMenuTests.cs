using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using AvaloniaEdit;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>
/// Verifies that a screen reader and a drive tool can tell the menu items of the window apart, by the caption
/// without its access key.
/// </summary>
[TestClass]
public sealed class SampleWindowMenuTests
{
	[TestMethod]
	public async Task EveryMenuItem_IsNamedByItsCaptionWithoutTheAccessKey()
	{
		using var directory = new TemporaryDirectory("sample-avalonia-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				List<MenuItem> items = [];

				foreach (ItemsControl menu in MenusOf(window))
					CollectItems(menu, items);

				// The menu bar, the menus of the status bar, the context menu of the explorer and that of an editor all hold items.
				Assert.IsGreaterThan(60, items.Count);

				List<string> misnamed = [];

				foreach (MenuItem item in items)
				{
					string caption = CaptionOf(item);
					string name = ControlAutomationPeer.CreatePeerForElement(item).GetName();

					if (caption.Length == 0 || name != caption)
						misnamed.Add($"'{caption}' is named '{name}'");
				}

				Assert.IsEmpty(misnamed, string.Join("; ", misnamed));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheFileMenu_KeepsExitWhenTheSurfaceWritesTheMenuBarAgain()
	{
		using var directory = new TemporaryDirectory("sample-avalonia-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				Menu menu = window.GetLogicalDescendants().OfType<Menu>().Single();

				Assert.IsTrue(HasExit(menu), "The File menu starts with Exit.");

				window.Workbench.Commands.Surface.Rebuild();
				Dispatcher.UIThread.RunJobs();

				Assert.IsTrue(HasExit(menu), "The File menu written again has Exit.");
				Assert.IsTrue(menu.Items[^1] is MenuItem { Header: "_Layout" }, "The Layout menu stays the last one.");

				return Task.CompletedTask;
			}
		);
	}

	private static bool HasExit(Menu menu) =>
		menu.Items[0] is MenuItem file && file.Items.OfType<MenuItem>().Any(item => item.Header is "E_xit");

	private static IEnumerable<ItemsControl> MenusOf(SampleWindow window)
	{
		yield return window.GetLogicalDescendants().OfType<Menu>().Single();

		foreach (ContextMenu menu in window.StatusMenus)
			yield return menu;

		yield return window.ExplorerView.ContextMenu!;

		// The editor menu lists its commands as it opens, so the request for it comes first, as the menu key makes it.
		TextEditor editor = window.Workbench.LuaPane().Editor;

		editor.RaiseEvent(new ContextRequestedEventArgs());

		yield return editor.ContextMenu!;
	}

	private static void CollectItems(ItemsControl parent, List<MenuItem> items)
	{
		foreach (MenuItem item in parent.Items.OfType<MenuItem>())
		{
			items.Add(item);
			CollectItems(item, items);
		}
	}

	// The caption is the text of the access text that the header is or holds, or the header itself when it is a string, without the underscore
	// before the access key.
	private static string CaptionOf(MenuItem item)
	{
		string? text = item.Header switch
		{
			string header => header,
			AccessText accessText => accessText.Text,
			Control header => header.GetLogicalDescendants().OfType<AccessText>().Single().Text,
			_ => null,
		};

		return (text ?? string.Empty).Replace("_", string.Empty, StringComparison.Ordinal);
	}
}
