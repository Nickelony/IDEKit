using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Notifications;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Context;

/// <summary>
/// Gives <see cref="EditorContextService"/> the text, the caret, the selection and the visible lines
/// of a <see cref="CodeEditor"/>.
/// </summary>
/// <remarks>
/// <see cref="IChangeNotificationSource.Changed"/> is raised for a change of the text, the caret,
/// the selection or the scroll position. The document follows the editor for its lifetime and belongs to the thread
/// of the editor, so <see cref="Dispose"/> detaches it. The URI is fixed when the host passes a <see cref="DocumentUri"/>,
/// and it follows a rename when the host passes a function that returns the current one.
/// </remarks>
public sealed class EditorContextDocument : IEditorContextDocument, IDisposable
{
	private const string OverloadJustification = "The overloads differ in their required URI parameter, a URI or a function that returns one, and share the same optional trailing parameters, so a call binds to one of them.";

	private readonly CodeEditor _editor;
	private readonly Func<DocumentUri> _documentUri;
	private readonly Func<bool> _isActive;
	private readonly Func<bool>? _isDirty;

	private bool _isDisposed;

	/// <param name="editor">The editor whose view the document captures.</param>
	/// <param name="documentUri">The URI the host opened the document with.</param>
	/// <param name="isActive">
	/// Tells whether the user works in this document now; the service calls it on its dispatcher thread, during
	/// <see cref="EditorContextService.Capture"/>.
	/// </param>
	/// <param name="languageId">
	/// The language of the document, or <see langword="null"/> when the host names none.
	/// </param>
	/// <param name="isDirty">
	/// Tells whether the document has unsaved changes, or <see langword="null"/> when the host does not track it, so
	/// <see cref="IsDirty"/> reports <see langword="false"/> and a snapshot reads the document as saved; the
	/// service calls it on its dispatcher thread, during <see cref="EditorContextService.Capture"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="isActive"/>
	/// is <see langword="null"/>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public EditorContextDocument(
		CodeEditor editor,
		DocumentUri documentUri,
		Func<bool> isActive,
		string? languageId = null,
		Func<bool>? isDirty = null
	)
		: this(editor, Constant(documentUri ?? throw new ArgumentNullException(nameof(documentUri))), isActive, languageId, isDirty) { }

	/// <param name="editor">The editor whose view the document captures.</param>
	/// <param name="documentUri">
	/// Returns the URI the host opened the document with now; it is read on each get of <see cref="DocumentUri"/>, so a
	/// document that is renamed or saved under another name keeps its context document. It must not return
	/// <see langword="null"/>: the get then throws <see cref="InvalidOperationException"/>. The service calls it on its
	/// dispatcher thread, during <see cref="EditorContextService.Capture"/>.
	/// </param>
	/// <param name="isActive">
	/// Tells whether the user works in this document now; the service calls it on its dispatcher thread, during
	/// <see cref="EditorContextService.Capture"/>.
	/// </param>
	/// <param name="languageId">
	/// The language of the document, or <see langword="null"/> when the host names none.
	/// </param>
	/// <param name="isDirty">
	/// Tells whether the document has unsaved changes, or <see langword="null"/> when the host does not track it, so
	/// <see cref="IsDirty"/> reports <see langword="false"/> and a snapshot reads the document as saved; the
	/// service calls it on its dispatcher thread, during <see cref="EditorContextService.Capture"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="isActive"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The service polls <see cref="IsActive"/> and <see cref="IsDirty"/> the same way.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public EditorContextDocument(
		CodeEditor editor,
		Func<DocumentUri> documentUri,
		Func<bool> isActive,
		string? languageId = null,
		Func<bool>? isDirty = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(isActive);

		_editor = editor;
		_documentUri = documentUri;
		_isActive = isActive;
		_isDirty = isDirty;

		LanguageId = languageId;

		_editor.TextChanged += HandleEditorChanged;
		_editor.CaretMoved += HandleEditorChanged;
		_editor.SelectionChanged += HandleEditorChanged;
		_editor.ScrollChanged += HandleEditorChanged;
	}

	/// <inheritdoc/>
	public event EventHandler? Changed;

	/// <inheritdoc/>
	public DocumentUri DocumentUri => _documentUri() ?? throw new InvalidOperationException("The URI function of the document returned null.");

	/// <inheritdoc/>
	public string? LanguageId { get; }

	/// <inheritdoc/>
	public bool IsActive => _isActive();

	/// <inheritdoc/>
	public bool IsDirty => _isDirty?.Invoke() ?? false;

	/// <inheritdoc/>
	public EditorViewSnapshot CaptureView()
	{
		string text = _editor.Text;
		int length = text.Length;

		int caret = Math.Clamp(_editor.CaretOffset, 0, length);
		int selectionLength = Math.Clamp(_editor.Selection.Length, 0, length);
		int selectionStart = Math.Clamp(_editor.Selection.Offset, 0, length - selectionLength);

		(int First, int Last)? visible = _editor.VisibleLines;

		return new EditorViewSnapshot(
			text,
			CaretOffset: caret,
			Selection: new TextRange(selectionStart, selectionLength),
			FirstVisibleLineIndex: visible?.First,
			LastVisibleLineIndex: visible?.Last
		);
	}

	/// <summary>Stops following the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;

		_editor.TextChanged -= HandleEditorChanged;
		_editor.CaretMoved -= HandleEditorChanged;
		_editor.SelectionChanged -= HandleEditorChanged;
		_editor.ScrollChanged -= HandleEditorChanged;
	}

	private static Func<DocumentUri> Constant(DocumentUri documentUri) => () => documentUri;

	private void HandleEditorChanged(object? sender, EventArgs e) => Changed?.Invoke(this, EventArgs.Empty);
}
