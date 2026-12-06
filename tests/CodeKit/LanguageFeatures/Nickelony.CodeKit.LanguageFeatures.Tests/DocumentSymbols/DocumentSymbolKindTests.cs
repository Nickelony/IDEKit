using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DocumentSymbolKindTests
{
	[TestMethod]
	public void WellKnownKinds_HaveUniqueIdentifiersAndAreRecognized()
	{
		// Derived from the public static surface so a newly added well-known kind cannot escape the check.
		DocumentSymbolKind[] kinds = StaticMemberTestHelpers.GetPropertyValues<DocumentSymbolKind>(typeof(DocumentSymbolKind));

		string[] expectedIdentifiers =
		[
			"Generic",
			"Section",
			"File",
			"Module",
			"Namespace",
			"Package",
			"Class",
			"Method",
			"Property",
			"Field",
			"Constructor",
			"Enum",
			"Interface",
			"Function",
			"Variable",
			"Constant",
			"String",
			"Number",
			"Boolean",
			"Array",
			"Object",
			"Key",
			"Null",
			"EnumMember",
			"Struct",
			"Event",
			"Operator",
			"TypeParameter",
		];

		Assert.AreSequenceEqual(expectedIdentifiers, [.. kinds.Select(kind => kind.Identifier)], SequenceOrder.InAnyOrder);

		// The protocol spells a kind with a capital first letter, and a host may read it in any casing, so each spelling must resolve to the
		// well-known instance instead of a phantom custom kind.
		foreach (DocumentSymbolKind kind in kinds)
		{
			Assert.AreSame(kind, DocumentSymbolKind.FromIdentifier(kind.Identifier), $"'{kind.Identifier}' should resolve to the well-known kind.");

			Assert.AreSame(
				kind,
				DocumentSymbolKind.FromIdentifier(kind.Identifier.ToLowerInvariant()),
				$"The lowercase identifier of '{kind.Identifier}' should resolve to the well-known kind."
			);
		}
	}

	[TestMethod]
	[DataRow("Generic")]
	[DataRow("section")]
	[DataRow("FUNCTION")]
	[DataRow(" Class ")]
	public void CreateCustom_WellKnownIdentifiersRegardlessOfCasingOrPadding_ReturnTheWellKnownKind(string identifier) =>
		Assert.AreSame(DocumentSymbolKind.FromIdentifier(identifier), DocumentSymbolKind.CreateCustom(identifier));

	[TestMethod]
	public void CreateCustom_WellKnownName_IsTheWellKnownMemberItself()
	{
		Assert.AreSame(DocumentSymbolKind.Class, DocumentSymbolKind.CreateCustom(" Class "));
		Assert.AreSame(DocumentSymbolKind.Section, DocumentSymbolKind.CreateCustom("section"));
	}

	[TestMethod]
	public void CreateCustomAndFromIdentifier_BlankIdentifier_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => DocumentSymbolKind.CreateCustom(" \t\r\n "));
		Assert.ThrowsExactly<ArgumentException>(() => DocumentSymbolKind.FromIdentifier(" \t\r\n "));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolKind.CreateCustom(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolKind.FromIdentifier(null!));
	}

	[TestMethod]
	public void FromIdentifier_AnUnknownIdentifier_IsKeptAsACustomKind()
	{
		var kind = DocumentSymbolKind.FromIdentifier("  vendor.Chapter  ");

		Assert.AreEqual("vendor.Chapter", kind.Identifier);
		Assert.AreEqual(kind, DocumentSymbolKind.CreateCustom("vendor.Chapter"));
		Assert.AreNotEqual(kind, DocumentSymbolKind.Generic);
		Assert.AreNotEqual(kind, DocumentSymbolKind.FromIdentifier("vendor.chapter"));
	}

	[TestMethod]
	public void CreateCustom_TrimsKeepsTheCasingAndComparesByIdentifier()
	{
		var created = DocumentSymbolKind.CreateCustom("  host.Docs  ");
		var parsed = DocumentSymbolKind.FromIdentifier("host.Docs");

		Assert.AreEqual("host.Docs", created.Identifier);
		Assert.AreEqual(created, parsed);
		Assert.AreEqual(created.GetHashCode(), parsed.GetHashCode());
		Assert.AreNotSame(created, parsed);
	}

	[TestMethod]
	public void ToStringAndOperators_UseTheIdentifier()
	{
		DocumentSymbolKind kind = DocumentSymbolKind.Function;

		Assert.AreEqual("Function", kind.ToString());
		Assert.IsTrue(kind == DocumentSymbolKind.FromIdentifier("function"));
		Assert.IsTrue(kind != DocumentSymbolKind.Method);
		Assert.IsFalse(kind == DocumentSymbolKind.Method);
	}

	[TestMethod]
	public void EqualityOperators_NullOperands_CompareByIdentity()
	{
		DocumentSymbolKind? missing = null;

		Assert.IsTrue(missing == null);
		Assert.IsFalse(missing != null);
		Assert.IsFalse(DocumentSymbolKind.Function == null);
		Assert.IsTrue(DocumentSymbolKind.Function != null);
		Assert.IsFalse(DocumentSymbolKind.Function.Equals((DocumentSymbolKind?)null));
		Assert.IsFalse(DocumentSymbolKind.Function.Equals((object?)"Function"));
	}
}
