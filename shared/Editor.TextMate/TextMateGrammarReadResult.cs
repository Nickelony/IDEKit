using System.Diagnostics.CodeAnalysis;
using TextMateSharp.Grammars;
#if AVALONIA

namespace Nickelony.CodeKit.TextMate.Avalonia;

#else

namespace Nickelony.CodeKit.TextMate.Wpf;

#endif

/// <summary>The outcome of reading a TextMate grammar file: the grammar, or the failure that stopped the read.</summary>
public sealed class TextMateGrammarReadResult
{
	internal TextMateGrammarReadResult(IGrammar? grammar, Exception? exception, string? message)
	{
		Grammar = grammar;
		Exception = exception;
		Message = message;
	}

	/// <summary>The grammar that the file holds, or <see langword="null"/> when the read failed.</summary>
	public IGrammar? Grammar { get; }

	/// <summary>The exception that stopped the read, or <see langword="null"/> when the read succeeded.</summary>
	public Exception? Exception { get; }

	/// <summary>A sentence that names the file and says why the read failed, or <see langword="null"/> when it succeeded.</summary>
	public string? Message { get; }

	/// <summary>Whether the read produced a grammar.</summary>
	[MemberNotNullWhen(true, nameof(Grammar))]
	[MemberNotNullWhen(false, nameof(Exception))]
	[MemberNotNullWhen(false, nameof(Message))]
	public bool Succeeded => Grammar is not null;
}
