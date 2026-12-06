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
	public async Task EachMember_WithACanceledToken_ThrowsBeforeTouchingTheClipboard()
	{
		using ClipboardHost host = new();
		using TemporaryFolder directory = new("clipboard-");

		string file = Path.Combine(directory.Path, "a.txt");
		string other = Path.Combine(directory.Path, "b.txt");

		File.WriteAllText(file, "x");
		File.WriteAllText(other, "y");

		await host.SetAsync(new FileClipboardSnapshot([file], IsCut: false));

		var canceled = new CancellationToken(canceled: true);

		Assert.ThrowsExactly<OperationCanceledException>(() => _ = host.Clipboard.SetAsync(new FileClipboardSnapshot([other], IsCut: true), canceled));
		Assert.ThrowsExactly<OperationCanceledException>(() => _ = host.Clipboard.GetAsync(canceled));
		Assert.ThrowsExactly<OperationCanceledException>(() => _ = host.Clipboard.ClearAsync(canceled));

		FileClipboardSnapshot? kept = await host.GetAsync();

		Assert.IsNotNull(kept);
		Assert.IsFalse(kept.IsCut);
		Assert.AreSequenceEqual([file], [.. kept.FilePaths]);

		await host.ClearAsync();
	}

	[TestMethod]
	public async Task AFileAndAFolder_ComeBackWithTheCutFlag_AndTheClipboardEmptiesWhenCleared()
	{
		using ClipboardHost host = new();
		using TemporaryFolder directory = new("clipboard-");

		string file = Path.Combine(directory.Path, "a.txt");
		string folder = Directory.CreateDirectory(Path.Combine(directory.Path, "folder")).FullName;

		File.WriteAllText(file, "x");

		await host.SetAsync(new FileClipboardSnapshot([file, folder], IsCut: true));
		FileClipboardSnapshot? cut = await host.GetAsync();

		await host.SetAsync(new FileClipboardSnapshot([file], IsCut: false));
		FileClipboardSnapshot? copy = await host.GetAsync();

		await host.ClearAsync();
		FileClipboardSnapshot? cleared = await host.GetAsync();

		Assert.IsNotNull(cut);
		Assert.IsTrue(cut.IsCut);

		Assert.AreSequenceEqual([file, folder], [.. cut.FilePaths], Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);

		Assert.IsNotNull(copy);
		Assert.IsFalse(copy.IsCut);

		Assert.AreSequenceEqual([file], [.. copy.FilePaths]);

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
			try
			{
				_window.Show();
				Clipboard = new TreeListFileClipboard((Border)_window.Content!);
			}
			catch
			{
				// A host that never finishes its construction is never disposed, so the window closes here.
				_window.Dispose();
				throw;
			}
		}

		public void Dispose() => _window.Dispose();
#else
		// The system clipboard has one holder at a time for the whole machine, and the test projects run in processes of their own. An
		// exclusive lock file in the temp folder, which every process of a test run opens, keeps a second process out for as long as a test
		// holds the clipboard, so two processes do not starve each other by retrying in step. The operating system releases the lock when its
		// process ends, so a process that dies inside a test leaves no turn held, and the lock has no thread affinity, so a test that awaits
		// can resume on another thread.
		private static readonly TimeSpan s_turnTimeout = TimeSpan.FromSeconds(60.0);

		private readonly FileStream _machineWideTurn = TakeTurn();

		public ClipboardHost()
		{
			try
			{
				Clipboard = new TreeListFileClipboard(new Border());
			}
			catch
			{
				// A host that never finishes its construction is never disposed, so a constructor that throws would keep the lock until the
				// finalizer of the stream ran, and every other test process would wait for it.
				_machineWideTurn.Dispose();
				throw;
			}
		}

		public void Dispose() => _machineWideTurn.Dispose();

		private static FileStream TakeTurn()
		{
			string path = Path.Combine(Path.GetTempPath(), "Nickelony.Tests.SystemClipboard.lock");
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();

			while (true)
			{
				try
				{
					return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
				}
				catch (IOException exception)
				{
					if (stopwatch.Elapsed >= s_turnTimeout)
						throw new TimeoutException("Another test process kept the system clipboard for a minute.", exception);

					Thread.Sleep(50);
				}
			}
		}
#endif // AVALONIA

		public TreeListFileClipboard Clipboard { get; }

		public Task SetAsync(FileClipboardSnapshot snapshot) => HeldAsync(() => Clipboard.SetAsync(snapshot, CancellationToken.None));

		public Task<FileClipboardSnapshot?> GetAsync() => HeldAsync(() => Clipboard.GetAsync(CancellationToken.None));

		public Task ClearAsync() => HeldAsync(() => Clipboard.ClearAsync(CancellationToken.None));

		// The system clipboard has one holder at a time, and a test run in parallel with another application or test process can find it
		// held, which the clipboard reports as an IOException. The call is asked again until the holder lets go.
		private static async Task HeldAsync(Func<Task> operation)
		{
			await HeldAsync(async () =>
			{
				await operation();
				return true;
			});
		}

		private static async Task<TResult> HeldAsync<TResult>(Func<Task<TResult>> operation)
		{
			var stopwatch = System.Diagnostics.Stopwatch.StartNew();

			while (true)
			{
				try
				{
					return await operation();
				}
				catch (IOException) when (stopwatch.Elapsed < TestPolling.DefaultTimeout)
				{
					// The wait blocks the thread on purpose: the clipboard belongs to the thread of the toolkit, and a test thread that
					// awaits a timer resumes only when a dispatcher pumps it.
					Thread.Sleep(50);
				}
			}
		}
	}
}
