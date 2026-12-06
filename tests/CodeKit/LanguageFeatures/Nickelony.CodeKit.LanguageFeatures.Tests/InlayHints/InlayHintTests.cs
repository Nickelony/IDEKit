using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class InlayHintTests
{
	[TestMethod]
	public void Constructor_StoresTheOffsetTheLabelAndTheKind()
	{
		var hint = new InlayHint(4, "count:", InlayHintKind.Parameter);

		Assert.AreEqual(4, hint.Offset);
		Assert.AreEqual("count:", hint.Label);
		Assert.AreEqual(InlayHintKind.Parameter, hint.Kind);
		Assert.IsFalse(hint.PaddingLeft);
		Assert.IsFalse(hint.PaddingRight);
		Assert.IsNull(hint.Tooltip);
		Assert.IsNull(hint.Data);
	}

	[TestMethod]
	public void Constructor_WithoutAKind_IsOther() => Assert.AreEqual(InlayHintKind.Other, new InlayHint(0, "x").Kind);

	[TestMethod]
	public void Constructor_RejectsANegativeOffsetAnEmptyLabelAndAnUndefinedKind()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new InlayHint(-1, "x"));
		Assert.ThrowsExactly<ArgumentException>(() => _ = new InlayHint(0, string.Empty));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InlayHint(0, null!));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new InlayHint(0, "x", (InlayHintKind)99));
	}

	[TestMethod]
	public void Instances_UseReferenceEquality() => Assert.AreNotEqual(new InlayHint(0, "x"), new InlayHint(0, "x"));

	[TestMethod]
	public void Request_RejectsAMissingArgumentAndARangeBeyondTheText()
	{
		DocumentUri documentUri = TestDocumentUris.Of("scripts/main.lua");

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InlayHintRequest(null!, "text", new TextRange(0, 1)));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InlayHintRequest(documentUri, null!, new TextRange(0, 1)));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new InlayHintRequest(documentUri, "text", new TextRange(2, 5)));

		var request = new InlayHintRequest(documentUri, "text", new TextRange(1, 3));

		Assert.AreEqual(new TextRange(1, 3), request.Range);
		Assert.AreEqual(request, new InlayHintRequest(documentUri, "text", new TextRange(1, 3)));
	}

	[TestMethod]
	public void RefreshEventArgs_NameADefinedFeature()
	{
		foreach (FeatureRefreshKind kind in Enum.GetValues<FeatureRefreshKind>())
			Assert.AreEqual(kind, new FeatureRefreshRequestedEventArgs(kind).Kind);
	}

	[TestMethod]
	public void RefreshEventArgs_RejectTheDefaultKindAndAnUndefinedNumber()
	{
		// No member has the value 0, so a default kind names no feature.
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new FeatureRefreshRequestedEventArgs(default));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new FeatureRefreshRequestedEventArgs((FeatureRefreshKind)99));

		// The members are numbers and not bits, so the combination of two of them is the number of a third or of none.
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new FeatureRefreshRequestedEventArgs(FeatureRefreshKind.InlayHints | (FeatureRefreshKind)4));
	}
}
