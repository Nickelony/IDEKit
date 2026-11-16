using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;

/// <summary>
/// Creates a <see cref="SelectionRangeController"/> that grows and shrinks the selection of an editor.
/// </summary>
/// <remarks>
/// The controller reads the text and the selection of the editor and selects through it, so it must be created and used
/// on the editor's thread.
/// </remarks>
public static class SelectionRangeControllerFactory
{
	/// <summary>
	/// Creates a controller that asks <paramref name="provider"/> for the ranges that enclose the selection
	/// of <paramref name="editor"/>.
	/// </summary>
	/// <param name="editor">The editor whose selection the controller changes.</param>
	/// <param name="documentUri">
	/// The document whose selection the controller grows: the URI that each request carries.
	/// </param>
	/// <param name="provider">The provider the controller asks.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the subscriptions to the editor.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="provider"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// An edit ends the steps of the controller. When the editor replaces its document,
	/// the controller
	/// selects nothing more, so a host recreates it, as <see cref="SelectionRangeController.HandleDocumentReplaced"/> says.
	/// </para>
	/// <para>
	/// <see cref="SelectionRangeController.ExpandAsync"/> resumes on the editor's thread, because it selects
	/// after the provider answered.
	/// </para>
	/// </remarks>
	public static SelectionRangeController Create(CodeEditor editor, DocumentUri documentUri, ISelectionRangeProvider provider)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(provider);

		// The wiring subscribes to the editor, so the thread check comes first and a call from another thread touches nothing.
		editor.Dispatcher.VerifyAccess();

		SelectionRangeController? controller = null;

		void HandleTextChanged(object? sender, EventArgs e) => controller?.HandleTextChanged();

		void HandleDocumentReplaced(object? sender, EventArgs e)
		{
			editor.TextChanged -= HandleTextChanged;
			controller?.HandleDocumentReplaced();
		}

		void Detach()
		{
			editor.DocumentReplaced -= HandleDocumentReplaced;
			editor.TextChanged -= HandleTextChanged;
		}

		var hooks = new SelectionRangeControllerHooks
		{
			GetText = () => editor.Text,
			GetSelection = () => editor.Selection,
			SetSelection = range => editor.SetSelection(range.Offset, range.Length),
			Detach = Detach,
		};

		editor.DocumentReplaced += HandleDocumentReplaced;
		editor.TextChanged += HandleTextChanged;

		controller = new SelectionRangeController(documentUri, provider, hooks);

		return controller;
	}
}
