using System.IO;
using Nickelony.CodeKit.Editor.Output;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers how a character of the Output tab finds its link and how following the link opens a file or reports
/// a web address.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class SampleOutputLinksTests
{
	[TestMethod]
	public async Task FindTarget_OnTheCharactersOfALink_NamesTheFileAndItsZeroBasedPosition()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				const string Link = "lib/util.lua:2:3";

				string output = $"first line\r\n{Link}: error: unexpected symbol\r\nlast line\r\n";
				int start = output.IndexOf(Link, StringComparison.Ordinal);

				var target = (OutputFileTarget)window.Workbench.OutputLinks.FindTarget(output, start + 4)!;

				Assert.AreEqual(Path.Combine(directory.Path, "lib", "util.lua"), target.DocumentUri.LocalPath);
				Assert.AreEqual(new TextPosition(1, 2), target.Position);

				// The first and the last character of the link lead to it, and the characters on each side of it do not.
				Assert.IsNotNull(window.Workbench.OutputLinks.FindTarget(output, start));
				Assert.IsNotNull(window.Workbench.OutputLinks.FindTarget(output, start + Link.Length - 1));
				Assert.IsNull(window.Workbench.OutputLinks.FindTarget(output, start - 1));
				Assert.IsNull(window.Workbench.OutputLinks.FindTarget(output, start + Link.Length));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task FindTarget_OnALineWithNoLinkOrOutsideTheText_IsNull()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				SampleOutputLinks links = window.Workbench.OutputLinks;

				Assert.IsNull(links.FindTarget("view.toggleTheme -> Completed\r\n", 3));
				Assert.IsNull(links.FindTarget("lib/missing.lua:1:1: error\r\n", 3));
				Assert.IsNull(links.FindTarget("lib/util.lua:1:1\r\n", -1));
				Assert.IsNull(links.FindTarget("lib/util.lua:1:1\r\n", 1000));

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task FollowAsync_AFileWithALineAndColumn_OpensItWithTheCaretThere()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");
				string output = "first line\r\nlib/util.lua:2:3: error: unexpected symbol\r\n";

				Assert.IsTrue(await window.Workbench.OutputLinks.FollowAsync(output, output.IndexOf("util", StringComparison.Ordinal)));

				SamplePane pane = window.Workbench.Tabs.ActivePane!;

				Assert.AreEqual(utilPath, pane.FilePath);
				Assert.AreEqual(TextLineMap.Build(pane.Editor.Text).GetOffset(new TextPosition(1, 2)), pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task FollowAsync_AStackFrame_OpensTheFileAtItsLine()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				string utilPath = Path.Combine(directory.Path, "lib", "util.lua");
				string output = $"   at Greeter.Run() in {utilPath}:line 3\r\n";

				Assert.IsTrue(await window.Workbench.OutputLinks.FollowAsync(output, output.IndexOf("util.lua", StringComparison.Ordinal)));

				SamplePane pane = window.Workbench.Tabs.ActivePane!;

				Assert.AreEqual(utilPath, pane.FilePath);
				Assert.AreEqual(TextLineMap.Build(pane.Editor.Text).GetOffset(new TextPosition(2, 0)), pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task FollowAsync_AWebAddress_ReportsItAndOpensNoTab()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				int tabs = window.Workbench.Tabs.Panes.Count;
				string output = "see https://example.com/docs, then retry\r\n";

				Assert.IsTrue(await window.Workbench.OutputLinks.FollowAsync(output, output.IndexOf("example", StringComparison.Ordinal)));
				Assert.AreEqual("Web address: https://example.com/docs", window.Workbench.StatusBar.Message);
				Assert.HasCount(tabs, window.Workbench.Tabs.Panes);
			}
		);
	}

	[TestMethod]
	public async Task FollowAsync_AFileTheStoreCannotOpen_ReportsItAndReturnsFalse()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				string binaryPath = Path.Combine(directory.Path, "model.bin");
				await File.WriteAllBytesAsync(binaryPath, [0x00, 0x01, 0x02, 0x00, 0xFF], TestContext.CancellationToken);

				string output = $"wrote {binaryPath}\r\n";

				Assert.IsFalse(await window.Workbench.OutputLinks.FollowAsync(output, output.IndexOf("model", StringComparison.Ordinal)));
				Assert.Contains("could not open", window.Workbench.StatusBar.Message);
			}
		);
	}

	[TestMethod]
	public async Task FollowAsync_OnTextThatIsNoLink_ReturnsFalse()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,
			async window => Assert.IsFalse(await window.Workbench.OutputLinks.FollowAsync("view.toggleTheme -> Completed\r\n", 3))
		);
	}

	public required TestContext TestContext { get; set; }
}
