using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Samples;

/// <summary>
/// Reports a call to a function that neither the library nor the document declares as an error, and a repeated
/// declaration as a warning.
/// </summary>
/// <remarks>
/// The provider composes <see cref="RegexDiagnosticsProvider"/>,
/// so the settings file keeps the checks that apply to any text, such as the markers and the trailing whitespace,
/// and its own diagnostics come after them. The warning's related location is the first declaration, so a hover
/// can go there.
/// </remarks>
internal sealed partial class LuaDiagnosticsProvider : IDiagnosticsProvider
{
	private readonly RegexDiagnosticsProvider _textChecks = new();

	public async Task<IReadOnlyList<Diagnostic>> GetDiagnosticsAsync(DiagnosticsRequest request, CancellationToken cancellationToken = default)
	{
		List<Diagnostic> diagnostics = [.. await _textChecks.GetDiagnosticsAsync(request, cancellationToken)];
		string text = request.DocumentText;

		diagnostics.AddRange(FindRepeatedDeclarations(request.DocumentUri, text));

		HashSet<string> declared = [.. DeclarationScanner.FindFunctions(text).Select(function => function.Name)];

		declared.UnionWith(DeclarationScanner.FindVariables(text).Select(variable => variable.Name));
		declared.UnionWith(DeclarationScanner.FindFunctions(text).SelectMany(function => function.Parameters).Select(parameter => parameter.Name));

		foreach (Match call in CallPattern().Matches(DeclarationScanner.StripCommentsAndStrings(text)))
		{
			// A field of a declared table, such as a module that require returned, holds a function the sample does not resolve.
			string owner = call.Value.Split('.')[0];

			if (
				declared.Contains(call.Value)
				|| declared.Contains(owner)
				|| SampleKeywords.Functions.ContainsKey(call.Value)
				|| SampleKeywords.Keywords.Contains(call.Value)
			)
			{
				continue;
			}

			diagnostics.Add(
				new Diagnostic(DiagnosticSeverity.Error, $"Unknown function '{call.Value}'", new TextRange(call.Index, call.Length))
				{
					Source = "sample",
					Code = "unknown-function",
				}
			);
		}

		return diagnostics;
	}

	// The second declaration of a name is flagged, and the related place names the first one, so a hover can go there.
	private static IEnumerable<Diagnostic> FindRepeatedDeclarations(DocumentUri documentUri, string text)
	{
		var first = new Dictionary<string, FunctionDeclaration>(StringComparer.Ordinal);
		TextLineMap? lineMap = null;

		foreach (FunctionDeclaration function in DeclarationScanner.FindFunctions(text))
		{
			if (first.TryAdd(function.Name, function))
				continue;

			lineMap ??= TextLineMap.Build(text);

			yield return new Diagnostic(DiagnosticSeverity.Warning, $"Function '{function.Name}' is declared again", function.NameRange)
			{
				Source = "sample",
				Code = "repeated-declaration",

				RelatedInformation =
				[
					new DiagnosticRelatedInformation(documentUri, lineMap.GetPositionRange(first[function.Name].NameRange), "First declared here"),
				],
			};
		}
	}

	// A method call through ':' or a field call through '.' on a value names a member, which the sample does not resolve.
	[GeneratedRegex(@"(?<![\w.:])[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)?(?=\s*\()", RegexOptions.CultureInvariant)]
	private static partial Regex CallPattern();
}
