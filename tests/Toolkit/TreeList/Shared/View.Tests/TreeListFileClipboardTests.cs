#if AVALONIA
using Avalonia.Controls;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.IO;
using System.Windows.Controls;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the files clipboard of the toolkit against the clipboard of the operating system or, headless,
/// the one of the test platform.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListFileClipboardTests
{
	[TestMethod]
	public void Constructor_NullOwner_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new TreeListFileClipboard(null!));

	[TestMethod]
	public async Task SetAsync_Null_Throws()
	{
		using ClipboardHost host = new();
		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => host.Clipboard.SetAsync(null!, CancellationToken.None));
	}

	[TestMethod]
	public async Task AFileAndAFolder_ComeBackWithTheCutFlag_AndTheClipboardEmptiesWhenCleared()
	{
		using ClipboardHost host = new();
		using TemporaryDirectory directory = new("clipboard-");

		string file = Path.Combine(directory.Path, "a.txt");
		string folder = Directory.CreateDirectory(Path.Combine(directory.Path, "folder")).FullName;

		File.WriteAllText(file, "x");

		await host.Clipboard.SetAsync(new FileClipboardSnapshot([file, folder], IsCut: true), CancellationToken.None);
		FileClipboardSnapshot? cut = await host.Clipboard.GetAsync(CancellationToken.None);

		await host.Clipboard.SetAsync(new FileClipboardSnapshot([file], IsCut: false), CancellationToken.None);
		FileClipboardSnapshot? copy = await host.Clipboard.GetAsync(CancellationToken.None);

		await host.Clipboard.ClearAsync(CancellationToken.None);
		FileClipboardSnapshot? cleared = await host.Clipboard.GetAsync(CancellationToken.None);

		Assert.IsNotNull(cut);
		Assert.IsTrue(cut.IsCut);

		Assert.AreSequenceEqual([file, folder], [.. cut.Paths], Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);

		Assert.IsNotNull(copy);
		Assert.IsFalse(copy.IsCut);

		Assert.AreSequenceEqual([file], [.. copy.Paths]);

		Assert.IsNull(cleared);
	}

	private sealed class ClipboardHost : IDisposable
	{
#if AVALONIA
		private readonly HostWindow _window = new()
		{
			Width = 200.0,
			Height = 100.0,
			Content = new Border(),
		};

		public ClipboardHost()
		{
			_window.Show();
			Clipboard = new TreeListFileClipboard((Border)_window.Content!);
		}

		public void Dispose() => _window.Dispose();
#else
		public ClipboardHost() => Clipboard = new TreeListFileClipboard(new Border());

		public void Dispose() { }
#endif // AVALONIA

		public TreeListFileClipboard Clipboard { get; }
	}
}
