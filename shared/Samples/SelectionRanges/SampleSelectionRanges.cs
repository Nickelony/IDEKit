using Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SelectionRanges;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SelectionRanges;
#endif

namespace Nickelony.Samples;

/// <summary>Grows the selection of one editor along the syntax ranges a provider answers, and shrinks it back along the steps it grew.</summary>
internal sealed class SampleSelectionRanges : IDisposable
{
	private readonly SelectionRangeController _controller;

	/// <param name="editor">The editor whose selection changes.</param>
	/// <param name="provider">Answers the selection range requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	internal SampleSelectionRanges(TextEditor editor, ISelectionRangeProvider provider, DocumentUri documentUri) =>
		_controller = SelectionRangeControllerFactory.Create(editor, documentUri, provider);

	/// <summary>Selects the smallest enclosing range that is larger than the selection.</summary>
	/// <returns><see langword="true"/> when the selection grew; otherwise, <see langword="false"/>.</returns>
	internal Task<bool> ExpandAsync() => _controller.ExpandAsync();

	/// <summary>Restores the selection before the last expansion.</summary>
	/// <returns><see langword="true"/> when the selection shrank; otherwise, <see langword="false"/>.</returns>
	internal bool Shrink() => _controller.Shrink();

	public void Dispose() => _controller.Dispose();
}
