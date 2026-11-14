using Nickelony.CodeKit.Editor.Brackets;
using Nickelony.CodeKit.Editor.Scanning;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Brackets;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Brackets;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif

namespace Nickelony.Samples;

/// <summary>Colors the brackets of one editor by nesting depth and highlights the bracket pair at the caret, in the colors of the active theme.</summary>
internal sealed class SampleBracketPairs : IDisposable
{
	private readonly TextEditor _editor;
	private readonly BracketPairColorizer _colorizer;

	/// <param name="editor">The editor control whose text view shows the bracket colors.</param>
	/// <param name="kind">The language of the document, which decides what its strings and comments hold.</param>
	internal SampleBracketPairs(TextEditor editor, SampleDocumentKind kind)
	{
		_editor = editor;

		_colorizer = new BracketPairColorizer(editor.TextArea)
		{
			Comments = SyntaxOf(kind),
			Pairs = PairsOf(kind),
			// The library starts with both features off.
			IsPairColoringEnabled = true,
			IsMatchHighlightEnabled = true,
		};
	}

	/// <summary>Gives the colorizer the colors of the theme.</summary>
	internal void ApplyTheme(SampleTheme theme) => SampleVisualPalettes.Create(theme).Apply(_colorizer);

	/// <summary>Follows a rename to another language, whose strings and comments hold other brackets.</summary>
	internal void ApplyKind(SampleDocumentKind kind)
	{
		_colorizer.Comments = SyntaxOf(kind);
		_colorizer.Pairs = PairsOf(kind);
	}

	/// <summary>Runs the colorizer after the other transformers of the text view, so its colors win over theirs.</summary>
	internal void MoveToEnd()
	{
		var transformers = _editor.TextArea.TextView.LineTransformers;

		if (transformers.Remove(_colorizer))
			transformers.Add(_colorizer);
	}

	public void Dispose() => _colorizer.Dispose();

	// A language with a configuration file brackets as the file says, and the others take the round, square and curly pairs.
	private static IReadOnlyList<BracketPair> PairsOf(SampleDocumentKind kind) =>
		SampleLanguages.Shared.ConfigurationOf(kind) is { Brackets.Count: > 0 } configuration ? configuration.Brackets : BracketOperations.StandardPairs;

	private static CommentSyntax SyntaxOf(SampleDocumentKind kind)
	{
		if (SampleEditingFeatures.CodeSyntaxOf(kind) is { } syntax)
			return syntax;

		// A settings file has no comments, but its strings can hold brackets.
		return kind == SampleDocumentKind.Json ? new CommentSyntax(null, null, StringLiteralStyles.DoubleQuoted) : default;
	}
}
