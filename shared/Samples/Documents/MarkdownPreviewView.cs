using System.IO;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Views;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Nickelony.CodeKit.Editor.Avalonia.Media;
#else
using System.Windows;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Wpf.Media;
#endif

namespace Nickelony.Samples;

/// <summary>Shows a Markdown document rendered, as a second view of the document beside its editor.</summary>
/// <remarks>
/// The preview is read-only, so it never has pending edits and never publishes. The coordinator hands
/// it every new snapshot of the document, whether an editor published it, a reload read it or a language-server
/// edit made it, and the preview renders it again.
/// </remarks>
internal sealed class MarkdownPreviewView : IDocumentView
{
	private string _markdown = string.Empty;
	private SampleTheme _theme;

	/// <param name="viewId">The stable identifier of the view, which the coordinator reports in its results.</param>
	/// <param name="theme">The look of the rendered document.</param>
	internal MarkdownPreviewView(string viewId, SampleTheme theme)
	{
		ViewId = viewId;
		_theme = theme;
	}

	public event EventHandler<ApplyRequestedEventArgs>? ApplyRequested
	{
		add { }
		remove { }
	}

	/// <summary>Raised after a rename gave the document another path, so the tab follows it.</summary>
	internal event EventHandler? DocumentRenamed;

	public string ViewId { get; }

	public DocumentKey? DocumentKey { get; private set; }

	public bool HasPendingEdits => false;

	public bool HasConflict => false;

	/// <summary>The path of the document the preview shows, or <see langword="null"/> before it opens.</summary>
	internal string? FilePath { get; private set; }

	/// <summary>The text of the tab of the preview: the name of the file it shows.</summary>
	internal string Title => FilePath is { } path ? $"Preview {Path.GetFileName(path)}" : "Preview";

	/// <summary>The control the window shows in the tab of the preview.</summary>
	internal Border Content { get; } = new() { Padding = new Thickness(left: 12, top: 8, right: 12, bottom: 8) };

	public ValueTask<DocumentViewOpenResult> OpenAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		Show(snapshot);
		return ValueTask.FromResult(new DocumentViewOpenResult(DocumentViewOpenOutcome.Opened));
	}

	public ValueTask<DocumentViewRefreshResult> RefreshAsync(DocumentSnapshot snapshot, CancellationToken cancellationToken = default)
	{
		Show(snapshot);
		return ValueTask.FromResult(new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Refreshed));
	}

	public ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
		DocumentViewIdentityChange change,
		CancellationToken cancellationToken = default
	)
	{
		Show(change.Snapshot);
		DocumentRenamed?.Invoke(this, EventArgs.Empty);

		return ValueTask.FromResult(new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Updated));
	}

	public ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(DocumentMutationResult result, CancellationToken cancellationToken = default)
	{
		if (result.Snapshot is { } snapshot)
			Show(snapshot);

		return ValueTask.FromResult(new DocumentViewApplyResult(DocumentViewApplyOutcome.Applied));
	}

	public ValueTask CloseAsync(CancellationToken cancellationToken = default)
	{
		DocumentKey = null;
		Content.Child = null;

		return ValueTask.CompletedTask;
	}

	/// <summary>Renders the document again in the colors of the theme.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		_theme = theme;
		Render();
	}

	private void Show(DocumentSnapshot snapshot)
	{
		DocumentKey = snapshot.DocumentKey;
		FilePath = snapshot.DocumentUri.LocalPath;

		// A snapshot whose text did not change, such as the acknowledgment of a save, keeps the rendering and its scroll position.
		string markdown = snapshot.Content;

		if (markdown == _markdown && Content.Child is not null)
			return;

		_markdown = markdown;
		Render();
	}

	// The rendered content is transparent, so the preview paints the editor background behind it.
	private void Render()
	{
		Content.Background = _theme.Background.ToBrush();
		Content.Child = SampleMarkdown.RenderDocument(_markdown, _theme);
	}
}
