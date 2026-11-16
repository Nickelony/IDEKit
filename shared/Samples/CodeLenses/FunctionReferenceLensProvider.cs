using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Shows the number of uses of each function that the document declares above its declaration,
/// and finds them on a click.
/// </summary>
/// <remarks>
/// <para>
/// The provider reads the declarations of the document with <see cref="DeclarationScanner"/>
/// and counts the other occurrences of the name outside comments and strings, so it knows no library
/// function and no method. The command of a lens is <see cref="FindReferencesCommand"/>, which the window runs
/// as <c>Navigate > Find all references</c> at the declaration.
/// </para>
/// <para>
/// The language-server provider of the sample answers the same request from the Lua server, which counts the references
/// of every declaration.
/// </para>
/// </remarks>
internal sealed class FunctionReferenceLensProvider : ICodeLensProvider
{
	/// <summary>The name of the command a lens carries, whose one argument is the offset of the declaration.</summary>
	internal const string FindReferencesCommand = "sample.findReferences";

	public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
	{
		string text = request.DocumentText;
		string code = DeclarationScanner.StripCommentsAndStrings(text);

		List<CodeLens> lenses = [];

		foreach (FunctionDeclaration function in DeclarationScanner.FindFunctions(text))
		{
			int uses = Regex.Count(code, $@"(?<![A-Za-z0-9_.]){Regex.Escape(function.Name)}(?![A-Za-z0-9_])") - 1;
			string title = uses == 1 ? "1 reference" : $"{uses} references";

			lenses.Add(
				new CodeLens(
					new TextRange(function.NameRange.Offset, 0),
					title,
					new CodeActionCommand(title, FindReferencesCommand, [function.NameRange.Offset])
				)
			);
		}

		return Task.FromResult<IReadOnlyList<CodeLens>?>(lenses);
	}
}
