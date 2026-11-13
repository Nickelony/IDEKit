using System.Reflection;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DocumentSymbolKindExtensionsTests
{
	private static DocumentSymbolKind[] WellKnownKinds()
	{
		return
		[
			.. typeof(DocumentSymbolKind)
				.GetProperties(BindingFlags.Public | BindingFlags.Static)
				.Where(property => property.PropertyType == typeof(DocumentSymbolKind))
				.Select(property => (DocumentSymbolKind)property.GetValue(null)!),
		];
	}

	[TestMethod]
	public void ToIconKey_GivesEveryWellKnownKindButGenericItsOwnSymbolKey()
	{
		DocumentSymbolKind[] kinds = [.. WellKnownKinds().Where(kind => kind != DocumentSymbolKind.Generic)];
		string[] keys = [.. kinds.Select(kind => kind.ToIconKey())];

		Assert.HasCount(kinds.Length, keys.Distinct(StringComparer.Ordinal));
		Assert.IsTrue(keys.All(key => key.StartsWith("symbol-", StringComparison.Ordinal)));
	}

	[TestMethod]
	public void ToIconKey_UsesTheCodiconNamesOfVsCode()
	{
		Assert.AreEqual("symbol-method", DocumentSymbolKind.Method.ToIconKey());
		Assert.AreEqual("symbol-enum-member", DocumentSymbolKind.EnumMember.ToIconKey());
		Assert.AreEqual("symbol-type-parameter", DocumentSymbolKind.TypeParameter.ToIconKey());
		Assert.AreEqual("symbol-section", DocumentSymbolKind.Section.ToIconKey());
	}

	[TestMethod]
	public void ToIconKey_GenericAndACustomKind_ShareTheGenericKey()
	{
		Assert.AreEqual("symbol-misc", DocumentSymbolKind.Generic.ToIconKey());
		Assert.AreEqual("symbol-misc", DocumentSymbolKind.CreateCustom("vendor.chapter").ToIconKey());
		Assert.AreEqual("symbol-misc", DocumentSymbolKind.CreateCustom("vendor.verse").ToIconKey());
	}

	[TestMethod]
	public void ToIconKey_ANullKind_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolKindExtensions.ToIconKey(null!));

	[TestMethod]
	public void DefaultGroupLabel_NamesEveryWellKnownKindInThePlural()
	{
		string[] labels = [.. WellKnownKinds().Select(DocumentSymbolQuickPickOptions.DefaultGroupLabel)];

		Assert.HasCount(labels.Length, labels.Distinct(StringComparer.Ordinal));
		Assert.AreEqual("classes", DocumentSymbolQuickPickOptions.DefaultGroupLabel(DocumentSymbolKind.Class));
		Assert.AreEqual("enumeration members", DocumentSymbolQuickPickOptions.DefaultGroupLabel(DocumentSymbolKind.EnumMember));
		Assert.AreEqual("sections", DocumentSymbolQuickPickOptions.DefaultGroupLabel(DocumentSymbolKind.Section));
		Assert.AreEqual("symbols", DocumentSymbolQuickPickOptions.DefaultGroupLabel(DocumentSymbolKind.Generic));
	}

	[TestMethod]
	public void DefaultGroupLabel_ACustomKind_FallsBackToItsIdentifier()
	{
		Assert.AreEqual("vendor.chapter", DocumentSymbolQuickPickOptions.DefaultGroupLabel(DocumentSymbolKind.CreateCustom("vendor.chapter")));
		Assert.ThrowsExactly<ArgumentNullException>(() => DocumentSymbolQuickPickOptions.DefaultGroupLabel(null!));
	}
}
