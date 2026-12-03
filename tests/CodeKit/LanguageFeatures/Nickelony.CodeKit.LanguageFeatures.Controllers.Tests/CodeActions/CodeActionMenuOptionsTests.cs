using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Pins the documented default and the assignment-time validation of the code-action menu options.</summary>
[TestClass]
public sealed class CodeActionMenuOptionsTests
{
	[TestMethod]
	public void Default_PinsTheThreeHundredTwentyUnitMenuCap() => Assert.AreEqual(320.0, CodeActionMenuOptions.Default.MaxHeight);

	[TestMethod]
	public void Default_ClosesAnOpenMenuOnANewerSet() => Assert.IsFalse(CodeActionMenuOptions.Default.RefreshOpenMenu);

	[TestMethod]
	public void MaxHeight_Negative_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeActionMenuOptions.Default with { MaxHeight = -1.0 });

	[TestMethod]
	public void MaxHeight_NonFinite_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeActionMenuOptions.Default with { MaxHeight = double.NaN });

	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[TestMethod]
	public void AnchorHorizontalOffset_Invalid_Throws(double value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeActionMenuOptions.Default with { AnchorHorizontalOffset = value });

	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[TestMethod]
	public void CaretAnchorVerticalOffset_Invalid_Throws(double value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeActionMenuOptions.Default with { CaretAnchorVerticalOffset = value });

	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[TestMethod]
	public void MarginAnchorVerticalOffset_Invalid_Throws(double value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CodeActionMenuOptions.Default with { MarginAnchorVerticalOffset = value });

	[TestMethod]
	public void MaxHeight_Zero_IsAccepted() => Assert.AreEqual(0.0, (CodeActionMenuOptions.Default with { MaxHeight = 0.0 }).MaxHeight);
}
