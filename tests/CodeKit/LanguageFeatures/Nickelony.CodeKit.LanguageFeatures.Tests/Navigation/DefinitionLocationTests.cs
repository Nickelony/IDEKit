using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class DefinitionLocationTests
{
	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("doc.lua");

	[TestMethod]
	public void Location_DocumentUri_IsStoredAsGiven()
	{
		var targetRange = new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1));
		Assert.AreSame(DocumentUri, new DefinitionLocation(targetRange, DocumentUri).DocumentUri);
	}

	[TestMethod]
	public void Location_StoresTargetRangeDocumentUriAndSelectionRange()
	{
		var targetRange = new TextPositionRange(new TextPosition(3, 6), new TextPosition(3, 16));
		var selectionRange = new TextPositionRange(new TextPosition(3, 6), new TextPosition(3, 10));

		var location = new DefinitionLocation(targetRange, TestDocumentUris.Of("scripts/objects.lua"), selectionRange);

		Assert.AreEqual(targetRange, location.TargetRange);
		Assert.AreEqual(TestDocumentUris.Of("scripts/objects.lua").ToString(), location.DocumentUri!.ToString());
		Assert.AreEqual(selectionRange, location.SelectionRange);
	}

	[TestMethod]
	public void Location_DefaultsDocumentUriAndSelectionRangeToNull()
	{
		var targetRange = new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 1));

		var location = new DefinitionLocation(targetRange);

		Assert.AreEqual(targetRange, location.TargetRange);
		Assert.IsNull(location.DocumentUri);
		Assert.IsNull(location.SelectionRange);
	}

	[TestMethod]
	public void Location_Equality_ComparesEveryComponent()
	{
		var targetRange = new TextPositionRange(new TextPosition(1, 2), new TextPosition(1, 8));
		var selectionRange = new TextPositionRange(new TextPosition(1, 2), new TextPosition(1, 5));

		var baseline = new DefinitionLocation(targetRange, TestDocumentUris.Of("scripts/objects.lua"), selectionRange);
		var equal = new DefinitionLocation(targetRange, TestDocumentUris.Of("scripts/objects.lua"), selectionRange);

		Assert.AreEqual(baseline, equal);
		Assert.AreEqual(baseline.GetHashCode(), equal.GetHashCode());

		Assert.AreNotEqual(
			baseline,

			new DefinitionLocation(
				new TextPositionRange(new TextPosition(2, 0), new TextPosition(2, 4)),
				TestDocumentUris.Of("scripts/objects.lua"),
				selectionRange
			)
		);

		Assert.AreNotEqual(baseline, new DefinitionLocation(targetRange, TestDocumentUris.Of("scripts/other.lua"), selectionRange));
		Assert.AreNotEqual(baseline, new DefinitionLocation(targetRange, null, selectionRange));
		Assert.AreNotEqual(baseline, new DefinitionLocation(targetRange, TestDocumentUris.Of("scripts/objects.lua"), null));
	}

	[TestMethod]
	public void Location_NavigationStart_SelectionRangePresent_UsesTheSelectionStart()
	{
		var targetRange = new TextPositionRange(new TextPosition(1, 2), new TextPosition(3, 4));
		var selectionRange = new TextPositionRange(new TextPosition(2, 5), new TextPosition(2, 9));
		var location = new DefinitionLocation(targetRange, selectionRange: selectionRange);

		Assert.AreEqual(new TextPosition(2, 5), location.NavigationStart);
	}

	[TestMethod]
	public void Location_NavigationStart_SelectionRangeAbsent_UsesTheTargetStart()
	{
		var targetRange = new TextPositionRange(new TextPosition(1, 2), new TextPosition(3, 4));
		var location = new DefinitionLocation(targetRange);

		Assert.AreEqual(new TextPosition(1, 2), location.NavigationStart);
	}
}
