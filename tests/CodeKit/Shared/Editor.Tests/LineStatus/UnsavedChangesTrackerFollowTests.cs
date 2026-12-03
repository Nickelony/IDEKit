using Nickelony.CodeKit.Text;
#if AVALONIA
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[TestClass]
public sealed class UnsavedChangesTrackerFollowTests
{
	private static UnsavedChangesTracker CreateTracker(TextDocument document) => new(() => document);

	[TestMethod]
	public void Follow_ASourceWithSavedText_MakesItTheSavedTextAtOnce()
	{
		var document = new TextDocument("a\nb\nc");
		UnsavedChangesTracker tracker = CreateTracker(document);

		tracker.Follow(new FakeSavedTextSource("a\nb\nc"));

		Assert.IsEmpty(tracker.GetMarkedLineNumbers());
	}

	[TestMethod]
	public void Follow_ASourceWithoutSavedText_LeavesTheSavedTextAlone()
	{
		var document = new TextDocument("a\nb");
		UnsavedChangesTracker tracker = CreateTracker(document);

		tracker.Follow(new FakeSavedTextSource(null));

		// An empty saved text marks every line.
		Assert.AreSequenceEqual([1, 2], [.. tracker.GetMarkedLineNumbers()]);
	}

	[TestMethod]
	public void ANewSavedText_BecomesTheComparedText_AndRaisesChanged()
	{
		var document = new TextDocument("a\nb\nc");
		UnsavedChangesTracker tracker = CreateTracker(document);
		var source = new FakeSavedTextSource("a\nb\nc");
		int changed = 0;

		tracker.Follow(source);
		tracker.Changed += (_, _) => changed++;
		document.Insert(0, "x");

		Assert.AreSequenceEqual([1], [.. tracker.GetMarkedLineNumbers()]);

		// The text of the editor was saved.
		source.Save("xa\nb\nc");

		Assert.IsEmpty(tracker.GetMarkedLineNumbers());
		Assert.IsGreaterThanOrEqualTo(1, changed);
	}

	[TestMethod]
	public void Follow_AnotherSource_ReplacesTheFirstOne()
	{
		var document = new TextDocument("a");

		UnsavedChangesTracker tracker = CreateTracker(document);

		var first = new FakeSavedTextSource("a");
		var second = new FakeSavedTextSource("a");

		tracker.Follow(first);
		tracker.Follow(second);

		first.Save("other");

		Assert.IsEmpty(tracker.GetMarkedLineNumbers());

		second.Save("different");

		Assert.AreSequenceEqual([1], [.. tracker.GetMarkedLineNumbers()]);
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheSource()
	{
		var document = new TextDocument("a");
		UnsavedChangesTracker tracker = CreateTracker(document);
		var source = new FakeSavedTextSource("a");

		tracker.Follow(source);
		tracker.Dispose();

		source.Save("changed");

		Assert.AreEqual(0, source.SubscriberCount);
	}

	[TestMethod]
	public void Follow_InvalidArguments_Throw()
	{
		UnsavedChangesTracker tracker = CreateTracker(new TextDocument("a"));

		Assert.ThrowsExactly<ArgumentNullException>(() => tracker.Follow(null!));

		tracker.Dispose();

		Assert.ThrowsExactly<ObjectDisposedException>(() => tracker.Follow(new FakeSavedTextSource("a")));
	}

	private sealed class FakeSavedTextSource(string? text) : ISavedTextSource
	{
		private EventHandler? _savedTextChanged;

		public ITextSnapshot? SavedText { get; private set; } = text is null ? null : new StringTextSnapshot(text);

		public int SubscriberCount => _savedTextChanged?.GetInvocationList().Length ?? 0;

		public event EventHandler? SavedTextChanged
		{
			add => _savedTextChanged += value;
			remove => _savedTextChanged -= value;
		}

		internal void Save(string newText)
		{
			SavedText = new StringTextSnapshot(newText);
			_savedTextChanged?.Invoke(this, EventArgs.Empty);
		}
	}
}
