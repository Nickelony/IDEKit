using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Provides the document and the locations that the definition resolver tests share.</summary>
internal static class DefinitionTestHelpers
{
	internal static readonly DocumentUri ScriptUri = TestDocumentUris.Of("script.txt");

	internal const string DocumentText = "sample alpha = 1\nsample bravo = 2\nsample charlie = 3";

	internal static ITextSnapshot CreateSnapshot() => new StringTextSnapshot(DocumentText);

	internal static DefinitionLocation LocationAt(int oneBasedLine, int oneBasedColumn = 1, DocumentUri? documentUri = null)
	{
		return new(
			new TextPositionRange(new TextPosition(oneBasedLine - 1, oneBasedColumn - 1), new TextPosition(oneBasedLine - 1, oneBasedColumn - 1)),
			documentUri
		);
	}
}
