using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Views;
using Nickelony.CodeKit.Editor.Editing;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// Shows one document in a <see cref="TextEditor"/> and keeps the editor text in step with the document store
/// through the view coordinator.
/// </summary>
/// <remarks>
/// Typing in the editor is a pending edit that the view publishes after the publish delay, and a refresh from the store
/// replaces only the runs of lines that differ, so the caret, the selection and the scroll position stay on their text.
/// The view runs on the dispatcher of the thread that owns the editor, and one editor shows one view.
/// </remarks>
public sealed class EditorDocumentView : DocumentTextViewBase
{
	/// <param name="viewId">The stable identifier of the view, which the coordinator reports in its results.</param>
	/// <param name="editor">The editor the view shows the document in.</param>
	/// <param name="publishDebounceDelay">
	/// How long typing pauses before the view publishes the editor text, or <see langword="null"/> to publish
	/// only when asked.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A view built this way leaves a conflict to the host, as <see cref="DocumentTextViewConflictPolicy.Raise"/> says.
	/// </remarks>
	[SuppressMessage(
		"ApiDesign",
		"RS0027:API with optional parameter(s) should have the most parameters among its public overloads",
		Justification = "The overload with the options record takes it as a required parameter, so a call with two arguments binds only here."
	)]
	public EditorDocumentView(string viewId, TextEditor editor, TimeSpan? publishDebounceDelay = null)
		: base(viewId, UiDispatcher.From((editor ?? throw new ArgumentNullException(nameof(editor))).Dispatcher), publishDebounceDelay)
	{
		Editor = editor;
		Editor.TextChanged += HandleEditorTextChanged;
	}

	/// <param name="viewId">The stable identifier of the view, which the coordinator reports in its results.</param>
	/// <param name="editor">The editor the view shows the document in.</param>
	/// <param name="options">
	/// The publication delay and the conflict policy of the view; <see cref="DocumentTextViewOptions.Default"/>
	/// publishes only when asked and leaves a conflict to the host.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	public EditorDocumentView(string viewId, TextEditor editor, DocumentTextViewOptions options)
		: base(viewId, UiDispatcher.From((editor ?? throw new ArgumentNullException(nameof(editor))).Dispatcher), options)
	{
		Editor = editor;
		Editor.TextChanged += HandleEditorTextChanged;
	}

	/// <summary>The editor the view shows the document in.</summary>
	public TextEditor Editor { get; }

	/// <inheritdoc/>
	protected override bool IsReadOnly
	{
		get => Editor.IsReadOnly;
		set => Editor.IsReadOnly = value;
	}

	/// <inheritdoc/>
	protected override string ReadText() => Editor.Text;

	/// <inheritdoc/>
	protected override void ReplaceText(string text) => Editor.GetCodeEditor().ReplaceText(text);

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (disposing)
			Editor.TextChanged -= HandleEditorTextChanged;

		base.Dispose(disposing);
	}

	private void HandleEditorTextChanged(object? sender, EventArgs e) => HandleTextChanged();
}
