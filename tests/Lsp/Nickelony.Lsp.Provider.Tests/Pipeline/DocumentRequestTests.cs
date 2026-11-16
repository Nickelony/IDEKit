using System.Text.Json;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentRequestTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of(TestPaths.Script("test.test"));

	private static DocumentRequest<int> Create(
		DocumentUri? documentUri = null,
		string? documentText = "text",
		string? method = "vendor/example",
		Func<RequestedDocument, TextPosition, object>? buildParameters = null,
		Func<JsonElement, RequestedDocument, int>? parseResponse = null
	)
	{
		return new DocumentRequest<int>(
			documentUri: documentUri ?? s_documentUri,
			documentText: documentText!,
			method: method!,
			buildParameters: buildParameters ?? (static (_, _) => new { }),
			parseResponse: parseResponse ?? (static (_, _) => 1),
			fallbackValue: -1
		);
	}

	[TestMethod]
	public void Constructor_KeepsTheValuesItWasGivenAndDefaultsTheOptionalOnesToNone()
	{
		Func<RequestedDocument, TextPosition, object> build = static (_, _) => new { };
		Func<JsonElement, RequestedDocument, int> parse = static (_, _) => 1;

		DocumentRequest<int> request = Create(buildParameters: build, parseResponse: parse);

		Assert.AreSame(s_documentUri, request.DocumentUri);
		Assert.AreEqual("text", request.DocumentText);
		Assert.AreEqual("vendor/example", request.Method);
		Assert.AreSame(build, request.BuildParameters);
		Assert.AreSame(parse, request.ParseResponse);
		Assert.AreEqual(-1, request.FallbackValue);
		Assert.IsNull(request.Offset);
		Assert.IsNull(request.SupportsRequest);
	}

	[TestMethod]
	public void Constructor_RejectsANullArgument()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentRequest<int>(
				documentUri: null!,
				documentText: "text",
				method: "m",
				buildParameters: static (_, _) => new { },
				parseResponse: static (_, _) => 1,
				fallbackValue: 0
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => Create(documentText: null));
		Assert.ThrowsExactly<ArgumentNullException>(() => Create(method: null));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentRequest<int>(
				documentUri: s_documentUri,
				documentText: "text",
				method: "m",
				buildParameters: null!,
				parseResponse: static (_, _) => 1,
				fallbackValue: 0
			)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new DocumentRequest<int>(
				documentUri: s_documentUri,
				documentText: "text",
				method: "m",
				buildParameters: static (_, _) => new { },
				parseResponse: null!,
				fallbackValue: 0
			)
		);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("  ")]
	public void Constructor_RejectsABlankMethod(string method) => Assert.ThrowsExactly<ArgumentException>(() => Create(method: method));
}
