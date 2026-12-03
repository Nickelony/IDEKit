using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>Navigates a <see cref="CodeEditor"/> to a place that explains a diagnostic.</summary>
public static class CodeEditorDiagnosticExtensions
{
	/// <summary>
	/// Selects the related place of a diagnostic in the editor, or hands a place in another document to the host.
	/// </summary>
	/// <param name="editor">The editor that shows <paramref name="documentUri"/>.</param>
	/// <param name="documentUri">The URI of the document the editor shows, which the diagnostic belongs to.</param>
	/// <param name="relatedInformation">The place to go to.</param>
	/// <param name="tryNavigateToOtherDocument">
	/// Opens a place that lies in another document and returns whether it did, or <see langword="null"/> when the host
	/// opens no other document. It runs on the editor's thread.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the editor selected the place
	/// or <paramref name="tryNavigateToOtherDocument"/> opened it; otherwise, <see langword="false"/> when the editor
	/// has no document, or the place lies in another document and no callback opened it.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/>, <paramref name="documentUri"/> or <paramref name="relatedInformation"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="editor"/>.
	/// </exception>
	/// <remarks>
	/// A place in the document of the editor moves the caret to its start and selects its range,
	/// clamped to the text the editor shows now, and focuses the editor. The provider spells such a place with the URI
	/// of the diagnostic, so the comparison is the URI equality; a host with a looser identity handles the place
	/// itself through <paramref name="tryNavigateToOtherDocument"/>.
	/// </remarks>
	public static bool NavigateToRelatedInformation(
		this CodeEditor editor,
		DocumentUri documentUri,
		DiagnosticRelatedInformation relatedInformation,
		Func<DiagnosticRelatedInformation, bool>? tryNavigateToOtherDocument = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(relatedInformation);

		editor.Dispatcher.VerifyAccess();

		if (relatedInformation.DocumentUri != documentUri)
			return tryNavigateToOtherDocument?.Invoke(relatedInformation) ?? false;

		if (!editor.HasDocument)
			return false;

		NavigationLocation location = editor.CreateRangeLocation(
			documentUri,
			startLineNumber: relatedInformation.Range.Start.Line + 1,
			startColumnNumber: relatedInformation.Range.Start.Character + 1,
			endLineNumber: relatedInformation.Range.End.Line + 1,
			endColumnNumber: relatedInformation.Range.End.Character + 1
		);

		editor.ApplyLocation(location);
		return true;
	}
}
