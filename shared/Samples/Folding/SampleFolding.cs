using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Folding;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Folding;
#endif

namespace Nickelony.Samples;

/// <summary>Folds one editor's document in a folding margin, over the ranges a folding-range provider answers after each edit settles.</summary>
internal sealed class SampleFolding : IDisposable
{
	private readonly FoldingController _controller;

	private FoldingChevronMargin? _margin;

	/// <param name="editor">The editor whose document the folds hide lines of.</param>
	/// <param name="provider">Answers the folding-range requests.</param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="theme">The colors of the folding margin.</param>
	/// <param name="logger">Receives the controller's contained failures, or <see langword="null"/> to log nothing.</param>
	internal SampleFolding(TextEditor editor, IFoldingRangeProvider provider, DocumentUri documentUri, SampleTheme theme, ILogger? logger = null)
	{
		_controller = FoldingControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			provider,

			configureMargin: margin =>
			{
				_margin = margin;
				ApplyColors(margin, theme);
			},

			logger: logger
		);
	}

	internal void ApplyTheme(SampleTheme theme)
	{
		if (_margin is not null)
			ApplyColors(_margin, theme);
	}

	public void Dispose() => _controller.Dispose();

	private static void ApplyColors(FoldingChevronMargin margin, SampleTheme theme) => SampleVisualPalettes.Create(theme).Apply(margin);
}
