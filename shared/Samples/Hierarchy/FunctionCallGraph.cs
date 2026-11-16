using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// The functions one text declares and the calls between them, which the in-process call hierarchy answers from.
/// </summary>
/// <remarks>
/// <para>
/// A scope is a declared function or the top-level code of the text, which stands for the main chunk.
/// A call is an occurrence of the name of a declared function that a parenthesis follows, outside comments and strings,
/// and it belongs to the innermost scope that contains it. A call to a function the text does not declare,
/// such as a library function, is not in the graph.
/// </para>
/// <para>
/// The graph is a snapshot of the text it was built from. Every item it makes
/// carries the graph in <see cref="HierarchyItem.Data"/>, so the provider answers an expansion without the text
/// of the document.
/// </para>
/// </remarks>
internal sealed partial class FunctionCallGraph
{
	/// <summary>The name of the scope that holds the top-level code.</summary>
	internal const string ChunkName = "(main chunk)";

	private readonly DocumentUri _documentUri;
	private readonly TextLineMap _lineMap;

	private FunctionCallGraph(DocumentUri documentUri, TextLineMap lineMap, IReadOnlyList<CallScope> scopes, IReadOnlyList<GraphCall> calls)
	{
		_documentUri = documentUri;
		_lineMap = lineMap;

		Scopes = scopes;
		Calls = calls;
	}

	/// <summary>The scopes of the text: the main chunk first, then each declared function in text order.</summary>
	internal IReadOnlyList<CallScope> Scopes { get; }

	/// <summary>Every call of a declared function, in text order.</summary>
	internal IReadOnlyList<GraphCall> Calls { get; }

	/// <summary>Builds the graph of a text.</summary>
	internal static FunctionCallGraph Build(DocumentUri documentUri, string text)
	{
		string code = DeclarationScanner.StripCommentsAndStrings(text);
		IReadOnlyList<FunctionDeclaration> functions = DeclarationScanner.FindFunctions(text);

		List<CallScope> scopes =
		[
			new CallScope(
				Index: 0,
				Name: ChunkName,
				Chunk: true,
				Range: new TextRange(0, text.Length),
				NameRange: new TextRange(0, 0),
				Detail: "top-level code"
			),
		];

		foreach (FunctionDeclaration function in functions)
		{
			int end = FindBodyEnd(code, function.HeaderRange.EndOffset);

			scopes.Add(
				new CallScope(
					Index: scopes.Count,
					Name: function.Name,
					Chunk: false,
					Range: new TextRange(function.HeaderRange.Offset, end - function.HeaderRange.Offset),
					NameRange: function.NameRange,
					Detail: $"{function.Name}({string.Join(", ", function.Parameters.Select(parameter => parameter.Name))})"
				)
			);
		}

		HashSet<int> declarationNames = [.. functions.Select(function => function.NameRange.Offset)];
		List<GraphCall> calls = [];

		foreach (CallScope callee in scopes.Where(scope => !scope.Chunk))
		{
			var pattern = new Regex($@"(?<![A-Za-z0-9_.:]){Regex.Escape(callee.Name)}\s*\(", RegexOptions.CultureInvariant);

			foreach (Match match in pattern.Matches(code))
			{
				if (declarationNames.Contains(match.Index))
					continue;

				calls.Add(new GraphCall(Caller: Innermost(scopes, match.Index), callee, new TextRange(match.Index, callee.Name.Length)));
			}
		}

		return new FunctionCallGraph(documentUri, lineMap: TextLineMap.Build(text), scopes, calls: [.. calls.OrderBy(call => call.Site.Offset)]);
	}

	/// <summary>
	/// Finds the function the offset names or lies in: the declared function
	/// whose name holds it, otherwise the innermost one around it.
	/// </summary>
	internal CallScope? FindFunctionAt(string text, int offset)
	{
		if (IdentifierScanner.FindName(text, offset) is { } token)
		{
			string name = token.GetText(text);

			if (Scopes.FirstOrDefault(scope => !scope.Chunk && string.Equals(scope.Name, name, StringComparison.Ordinal)) is { } named)
				return named;
		}

		CallScope innermost = Innermost(Scopes, offset);

		return innermost.Chunk ? null : innermost;
	}

	/// <summary>Makes the item of a scope; the item carries the graph, so the provider can expand it later.</summary>
	internal HierarchyItem ToItem(CallScope scope)
	{
		return new HierarchyItem(
			name: scope.Name,
			kind: scope.Chunk ? DocumentSymbolKind.Module : DocumentSymbolKind.Function,
			documentUri: _documentUri,
			range: ToPositionRange(scope.Range),
			selectionRange: ToPositionRange(scope.NameRange)
		)
		{
			Detail = scope.Detail,
			Data = new CallScopeReference(this, scope.Index),
		};
	}

	/// <summary>Makes the range a host addresses from a range of offsets.</summary>
	internal TextPositionRange ToPositionRange(TextRange range) => new(_lineMap.GetPosition(range.Offset), _lineMap.GetPosition(range.EndOffset));

	private static CallScope Innermost(IReadOnlyList<CallScope> scopes, int offset)
	{
		CallScope found = scopes[0];

		foreach (CallScope scope in scopes.Skip(1))
		{
			// A later scope that contains the offset is nested in the earlier ones, because the scopes are in text order.
			if (offset >= scope.Range.Offset && offset < scope.Range.EndOffset)
				found = scope;
		}

		return found;
	}

	// Counts the blocks that open and close from the end of the header, and stops where the function's own block closes.
	private static int FindBodyEnd(string code, int bodyStart)
	{
		int depth = 1;

		foreach (Match match in BlockKeywordPattern().Matches(code, bodyStart))
		{
			depth += match.Value is "end" or "until" ? -1 : 1;

			if (depth == 0)
				return match.Index + match.Length;
		}

		return code.Length;
	}

	[GeneratedRegex(@"\b(?:function|if|do|repeat|end|until)\b", RegexOptions.CultureInvariant)]
	private static partial Regex BlockKeywordPattern();
}
