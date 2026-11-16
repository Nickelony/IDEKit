using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;
using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.LinkedEditing;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.LinkedEditing;
#endif

namespace Nickelony.Samples;

/// <summary>Writes an edit of a name into every linked occurrence of it in one editor, while the user types.</summary>
internal sealed class SampleLinkedEditing : IDisposable
{
	private readonly LinkedEditingController _controller;

	/// <param name="editor">The editor whose caret, text and document the linking follows and edits.</param>
	/// <param name="provider">Answers the linked editing requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleLinkedEditing(TextEditor editor, ILinkedEditingRangeProvider provider, DocumentUri documentUri, ILogger? logger = null) =>
		_controller = LinkedEditingControllerFactory.Create(editor, documentUri, provider, logger: logger);

	/// <summary>Whether the ranges are asked for and an edit is written into them.</summary>
	internal bool IsEnabled
	{
		get => _controller.IsEnabled;
		set => _controller.IsEnabled = value;
	}

	/// <summary>The ranges that an edit is written into now, which a test or an agent reads.</summary>
	internal IReadOnlyList<TextRange> Current => _controller.LinkedRanges;

	public void Dispose() => _controller.Dispose();
}
