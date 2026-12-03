using System.Collections.Concurrent;
using Nickelony.CodeKit.Editor.Overview;
using TextMateSharp.Grammars;
using TextMateSharp.Registry;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.TextMate.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.TextMate.Wpf;
#endif

namespace Nickelony.Samples;

/// <summary>Highlights source code with the TextMate grammar of a language and the token rules of the theme.</summary>
internal sealed class TextMateHighlighter : ISampleHighlighter
{
	// The grammars are immutable and costly to load, so every editor and code block of the sample shares them.
	private static readonly ConcurrentDictionary<string, IGrammar> s_grammars = new(StringComparer.Ordinal);

	private readonly TextMateHighlightingSession _session;

	/// <param name="editor">The editor whose text the highlighting colors.</param>
	/// <param name="languageId">The TextMate language identifier of the grammar, such as "lua".</param>
	/// <param name="theme">The theme whose token rules color the text.</param>
	internal TextMateHighlighter(TextEditor editor, string languageId, SampleTheme theme)
		: this(editor, s_grammars.GetOrAdd(languageId, LoadGrammar), theme) { }

	/// <param name="editor">The editor whose text the highlighting colors.</param>
	/// <param name="grammar">
	/// The grammar of the language, for example one that a grammar file of the sample languages gave.
	/// </param>
	/// <param name="theme">The theme whose token rules color the text.</param>
	internal TextMateHighlighter(TextEditor editor, IGrammar grammar, SampleTheme theme) =>
		_session = TextMateHighlightingSession.Start(editor.TextArea.TextView, grammar, theme.TokenTheme);

	/// <summary>The colors of every line, which the minimap paints.</summary>
	internal ILineColorSource ColorSource => _session;

	/// <summary>
	/// The one-based numbers of the lines that begin inside a string, or <see langword="null"/> until the grammar
	/// has read the whole text.
	/// </summary>
	internal IReadOnlySet<int>? LineNumbersInsideStrings => _session.GetLineNumbersInsideStrings();

	public void ApplyTheme(SampleTheme theme) => _session.Theme = theme.TokenTheme;

	public void Dispose() => _session.Dispose();

	private static IGrammar LoadGrammar(string languageId)
	{
		var registryOptions = new RegistryOptions(ThemeName.DarkPlus);
		return new Registry(registryOptions).LoadGrammar(registryOptions.GetScopeByLanguageId(languageId));
	}
}
