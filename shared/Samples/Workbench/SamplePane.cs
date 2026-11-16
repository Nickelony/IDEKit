#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Documents.Views.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Documents.Views.Wpf;
using Nickelony.CodeKit.Editor.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>
/// One editor tab of the sample, the file it shows and the session that wires the editor features to it.
/// </summary>
/// <param name="Editor">The editor control.</param>
/// <param name="Session">The session that wires the editor features to <paramref name="Editor"/>.</param>
/// <param name="View">
/// The view through which the document store keeps <paramref name="Editor"/> in step with the file
/// and with every other view of it.
/// </param>
/// <param name="Instance">
/// Which view of the document the pane is: the first one, or a later one that a split opened.
/// </param>
internal sealed record SamplePane(TextEditor Editor, SampleEditorSession Session, EditorDocumentView View, int Instance = 1)
{
	/// <summary>
	/// The local path of the file the editor shows, or the URI of its untitled document, which follows a rename
	/// and a save as.
	/// </summary>
	internal string FilePath => Session.DocumentId;

	/// <summary>The editor contract over <see cref="Editor"/>, which the features of the sample take.</summary>
	internal TextEditorAdapter CodeEditor => Editor.GetCodeEditor();

	/// <summary>Whether the editor shows a document that has no file yet.</summary>
	internal bool IsUntitled => SampleDocuments.IsUntitled(FilePath);

	/// <summary>
	/// The file name or the name of the untitled document, which the tab header shows, with the number of the view
	/// for a split.
	/// </summary>
	internal string Title => Instance == 1 ? SampleDocuments.DisplayNameOf(FilePath) : $"{SampleDocuments.DisplayNameOf(FilePath)} ({Instance})";
}
