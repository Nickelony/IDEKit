using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>Pins that every provider request requires a document URI and stores the one it was given.</summary>
[TestClass]
public sealed class RequestDocumentUriTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("scripts/main.lua");

	public static IEnumerable<object[]> RequestFactories()
	{
		yield return Factory(static uri => new CodeActionRequest(uri, "text", new TextRange(0, 1)));
		yield return Factory(static uri => new CompletionRequest(uri, "text", 1));
		yield return Factory(static uri => new DiagnosticsRequest(uri, "text"));
		yield return Factory(static uri => new DocumentLinkRequest(uri, "text"));
		yield return Factory(static uri => new DocumentSymbolRequest(uri, "text", filterText: string.Empty));
		yield return Factory(static uri => new FoldingRangeRequest(uri, "text"));
		yield return Factory(static uri => new HoverRequest(uri, "text", 1));
		yield return Factory(static uri => new DefinitionRequest(uri, "text", "name"));
		yield return Factory(static uri => new SignatureHelpRequest(uri, "text", 1));
		yield return Factory(static uri => new ReferenceRequest(uri, "text", 1));
		yield return Factory(static uri => new RenameRequest(documentUri: uri, documentText: "text", symbolOffset: 1, newName: "renamed"));
		yield return Factory(static uri => new FormattingRequest(uri, "text", new FormattingOptions { TabSize = 4, InsertSpaces = true }));
	}

	[TestMethod]
	[DynamicData(nameof(RequestFactories))]
	public void Constructor_StoresTheDocumentUri(Func<DocumentUri, object> create)
	{
		object request = create(s_documentUri);
		Assert.AreSame(s_documentUri, request.GetType().GetProperty("DocumentUri")!.GetValue(request));
	}

	[TestMethod]
	[DynamicData(nameof(RequestFactories))]
	public void Constructor_NullDocumentUri_ThrowsArgumentNullException(Func<DocumentUri, object> create) =>
		Assert.ThrowsExactly<ArgumentNullException>(() => create(null!));

	private static object[] Factory(Func<DocumentUri, object> create) => [create];
}
