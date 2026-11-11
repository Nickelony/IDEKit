using Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.SelectionRanges;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.SelectionRanges;

#endif

/// <summary>Creates a <see cref="SelectionRangeController"/> that grows and shrinks the selection of a text editor.</summary>
/// <remarks>
/// The controller reads the text and the selection of the editor and selects through it, so it must be created and used on the editor's thread.
/// </remarks>
public static class SelectionRangeControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the ranges that enclose the selection of <paramref name="editor"/>.
	/// </summary>
	/// <param name="editor">The editor whose selection the controller changes.</param>
	/// <param name="documentUri">The document whose selection the controller grows: the URI that each request carries.</param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the subscriptions to the editor.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns <paramref name="editor"/>.</exception>
	/// <remarks>
	/// <para>
	/// An edit ends the steps of the controller. When the editor replaces its document,
	/// the controller selects nothing more, so a host recreates it, as <see cref="SelectionRangeController.HandleDocumentReplaced"/> says.
	/// </para>
	/// <para>
	/// <see cref="SelectionRangeController.ExpandAsync"/> resumes on the editor's thread, because it selects after the provider answered.
	/// </para>
	/// </remarks>
	public static SelectionRangeController Create(TextEditor editor, DocumentUri documentUri, ISelectionRangeProvider provider)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		// The wiring subscribes to the editor, so the thread check comes first and a call from another thread touches nothing.
		UiDispatcher.From(editor.TextArea.Dispatcher).VerifyAccess();

		SelectionRangeController? controller = null;
		TextDocument? document = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void Attach(TextDocument? next)
		{
			if (document is not null)
				document.TextChanged -= HandleTextChanged;

			document = next;

			if (document is not null)
				document.TextChanged += HandleTextChanged;
		}

		void HandleDocumentChanged(object? sender, EventArgs e)
		{
			Attach(null);
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			editor.TextArea.DocumentChanged -= HandleDocumentChanged;
			Attach(null);
		}

		var hooks = new SelectionRangeControllerHooks
		{
			GetText = () => editor.Document?.Text ?? string.Empty,

			GetSelection = () =>
				editor.TextArea.Selection.IsEmpty ? new TextRange(editor.CaretOffset, length: 0) : new TextRange(editor.SelectionStart, editor.SelectionLength),

			SetSelection = range => editor.Select(range.Offset, range.Length),
			Detach = Detach,
		};

		editor.TextArea.DocumentChanged += HandleDocumentChanged;
		Attach(editor.Document);

		controller = new SelectionRangeController(documentUri, provider, hooks);

		return controller;
	}
}
