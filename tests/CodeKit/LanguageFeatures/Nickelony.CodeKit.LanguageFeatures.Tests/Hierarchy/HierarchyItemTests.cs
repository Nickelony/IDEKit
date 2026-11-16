using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Hierarchy;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class HierarchyItemTests
{
	private static readonly DocumentUri s_uri = TestDocumentUris.Of("main.lua");

	private static readonly TextPositionRange s_range = new(new TextPosition(1, 0), new TextPosition(3, 3));
	private static readonly TextPositionRange s_name = new(new TextPosition(1, 9), new TextPosition(1, 12));

	[TestMethod]
	public void Constructor_StoresTheSymbolAndTheRanges()
	{
		var item = new HierarchyItem(name: "run", kind: DocumentSymbolKind.Function, documentUri: s_uri, range: s_range, selectionRange: s_name);

		Assert.AreEqual("run", item.Name);
		Assert.AreEqual(DocumentSymbolKind.Function, item.Kind);
		Assert.AreSame(s_uri, item.DocumentUri);
		Assert.AreEqual(s_range, item.Range);
		Assert.AreEqual(s_name, item.SelectionRange);
		Assert.IsNull(item.Detail);
		Assert.IsFalse(item.IsDeprecated);
		Assert.IsNull(item.Data);
	}

	[TestMethod]
	public void Detail_ABlankValueIsAbsent_AndAnotherIsTrimmed()
	{
		Assert.IsNull(
			new HierarchyItem(name: "run", kind: DocumentSymbolKind.Function, documentUri: s_uri, range: s_range, selectionRange: s_name)
			{
				Detail = "  ",
			}.Detail
		);

		Assert.AreEqual(
			"main.lua",

			new HierarchyItem(name: "run", kind: DocumentSymbolKind.Function, documentUri: s_uri, range: s_range, selectionRange: s_name)
			{
				Detail = " main.lua ",
			}.Detail
		);
	}

	[TestMethod]
	public void Constructor_RejectsABlankNameANullUriAndANullKind()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			new HierarchyItem(name: " ", kind: DocumentSymbolKind.Function, documentUri: s_uri, range: s_range, selectionRange: s_name)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new HierarchyItem(name: "run", kind: DocumentSymbolKind.Function, documentUri: null!, range: s_range, selectionRange: s_name)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new HierarchyItem(name: "run", kind: null!, documentUri: s_uri, range: s_range, selectionRange: s_name)
		);
	}

	[TestMethod]
	public void HierarchyRequest_ValidatesTheOffsetAgainstTheText()
	{
		var request = new HierarchyRequest(s_uri, "abc", 3);

		Assert.AreEqual(3, request.SymbolOffset);
		Assert.AreEqual("abc", request.DocumentText);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HierarchyRequest(s_uri, "abc", 4));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HierarchyRequest(s_uri, "abc", -1));
		Assert.ThrowsExactly<ArgumentNullException>(() => new HierarchyRequest(null!, "abc", 0));
		Assert.ThrowsExactly<ArgumentNullException>(() => new HierarchyRequest(s_uri, null!, 0));
	}
}
