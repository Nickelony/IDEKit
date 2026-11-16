#if AVALONIA
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Editor.Notifications;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// A line-status source test double with fixed line numbers that also supports bookmark toggling
/// and optional change notifications, so the bookmark and change-marker margin tests share one double.
/// </summary>
internal sealed class StubLineStatusSource : IBookmarkSource, IBookmarkToggler, IChangeNotificationSource
{
	private readonly Func<TextDocument?> _documentProvider;
	private readonly List<int> _lineNumbers;

	/// <summary>Initializes a new instance of the <see cref="StubLineStatusSource"/> class.</summary>
	/// <param name="documentProvider">
	/// Provides the document the fixed
	/// line numbers resolve against, or <see langword="null"/> when no document is current; reads report no lines
	/// in that state.
	/// </param>
	/// <param name="lineNumbers">The one-based line numbers the source reports.</param>
	/// <param name="notifiesChanges">
	/// Whether <see cref="ToggleBookmark"/> raises <see cref="Changed"/>. Defaults to <see langword="true"/>.
	/// </param>
	public StubLineStatusSource(Func<TextDocument?> documentProvider, IReadOnlyList<int> lineNumbers, bool notifiesChanges = true)
	{
		_documentProvider = documentProvider;
		_lineNumbers = [.. lineNumbers];

		NotifiesChanges = notifiesChanges;
	}

	/// <summary>Indicates whether this source raises <see cref="Changed"/> when its bookmarks change.</summary>
	public bool NotifiesChanges { get; }

	/// <summary>The number of times <see cref="ToggleBookmark"/> was called.</summary>
	public int ToggleCalls { get; private set; }

	/// <summary>The number of times <see cref="GetMarkedLineNumbers"/> was called.</summary>
	public int ReadCalls { get; private set; }

	/// <summary>The line number the last <see cref="ToggleBookmark"/> call resolved.</summary>
	public int ToggledLineNumber { get; private set; }

	/// <summary>The number of handlers subscribed to <see cref="Changed"/>.</summary>
	public int ChangedSubscriberCount => Changed?.GetInvocationList().Length ?? 0;

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	public IReadOnlyList<int> GetMarkedLineNumbers()
	{
		ReadCalls++;

		TextDocument? document = _documentProvider();

		// A missing document yields no marks, mirroring the production sources: the read runs inside a
		// margin's render pass and must not throw.
		if (document is null)
			return [];

		// Out-of-range configuration is dropped instead of being reported by the render pass, mirroring
		// how BookmarkTracker.RestoreBookmarks ignores line numbers outside the document.
		return [.. _lineNumbers.Where(lineNumber => lineNumber >= 1 && lineNumber <= document.LineCount)];
	}

	/// <summary>Raises <see cref="Changed"/> as a source does after its marked lines changed.</summary>
	public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

	/// <inheritdoc/>
	public void ToggleBookmark(int documentOffset)
	{
		ToggleCalls++;

		// A toggle needs a document, like the production tracker, which rejects a provider that
		// returns null; only the render-pass read stays tolerant.
		TextDocument document =
			_documentProvider() ?? throw new InvalidOperationException("The test source has no document to toggle a bookmark in.");

		ToggledLineNumber = document.GetLineByOffset(documentOffset).LineNumber;

		if (NotifiesChanges)
			Changed?.Invoke(this, EventArgs.Empty);
	}
}
