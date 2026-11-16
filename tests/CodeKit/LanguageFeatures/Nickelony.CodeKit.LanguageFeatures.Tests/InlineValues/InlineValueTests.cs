using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class InlineValueTests
{
	private static readonly DocumentUri s_documentUri = TestDocumentUris.Of("scripts/main.lua");

	private static readonly InlineValueContext s_context = new(FrameId: 3, StoppedLocation: new TextRange(1, 2));

	private static InlineValueRequest Request(
		DocumentUri? documentUri = null,
		string? text = "text",
		TextRange? range = null,
		InlineValueContext? context = null
	)
	{
		return new InlineValueRequest(
			documentUri: documentUri ?? s_documentUri,
			documentText: text!,
			range: range ?? new TextRange(0, 4),
			context: context ?? s_context
		);
	}

	[TestMethod]
	public void InlineValue_StoresItsPartsAndDefaultsToACaseInsensitiveLookup()
	{
		var value = new InlineValue(new TextRange(4, 3), InlineValueKind.VariableLookup, "foo");

		Assert.AreEqual(new TextRange(4, 3), value.Range);
		Assert.AreEqual(InlineValueKind.VariableLookup, value.Kind);
		Assert.AreEqual("foo", value.Text);
		Assert.IsFalse(value.IsCaseSensitive);
		Assert.IsTrue((value with { IsCaseSensitive = true }).IsCaseSensitive);
	}

	[TestMethod]
	public void InlineValue_RejectsAMissingOrEmptyText_AndAKindThatIsNotDefined()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InlineValue(new TextRange(0, 1), InlineValueKind.Text, null!));
		Assert.ThrowsExactly<ArgumentException>(() => _ = new InlineValue(new TextRange(0, 1), InlineValueKind.Text, string.Empty));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new InlineValue(new TextRange(0, 1), (InlineValueKind)99, "x"));
	}

	[TestMethod]
	public void Request_RejectsAMissingArgument()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new InlineValueRequest(documentUri: null!, documentText: "text", range: new TextRange(0, 4), context: s_context)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = Request(text: null));
	}

	[TestMethod]
	public void Request_RejectsARangeOrAStoppedLocationBeyondTheText()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Request(range: new TextRange(0, 5)));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Request(context: s_context with { StoppedLocation = new TextRange(3, 2) }));
	}

	[TestMethod]
	public void Request_StoresItsPartsAndComparesByValue()
	{
		InlineValueRequest request = Request();

		Assert.AreEqual(new TextRange(0, 4), request.Range);
		Assert.AreEqual(s_context, request.Context);
		Assert.AreEqual(request, Request());
		Assert.AreNotEqual(request, Request(context: s_context with { FrameId = 4 }));
	}
}
