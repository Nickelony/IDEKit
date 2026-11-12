#if AVALONIATREELIST
namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIATREELIST

[TestClass]
public sealed class ClipboardDropEffectsTests
{
	[TestMethod]
	[DataRow(true, 2)]
	[DataRow(false, 5)]
	public void ToBytes_WritesWhatAWindowsFileManagerWrites(bool isCut, int expected) =>
		Assert.AreEqual(expected, BitConverter.ToInt32(ClipboardDropEffects.ToBytes(isCut)));

	[TestMethod]
	[DataRow(2, true)]
	[DataRow(6, true)]
	[DataRow(1, false)]
	[DataRow(3, false)]
	[DataRow(5, false)]
	[DataRow(4, false)]
	[DataRow(0, false)]
	public void IsCut_IsTrueOnlyWhenTheValueAsksForAMoveAndNotForACopy(int effects, bool expected) =>
		Assert.AreEqual(expected, ClipboardDropEffects.IsCut(BitConverter.GetBytes(effects)));

	[TestMethod]
	public void IsCut_OfAValueThatIsTooShort_IsFalse()
	{
		Assert.IsFalse(ClipboardDropEffects.IsCut([]));
		Assert.IsFalse(ClipboardDropEffects.IsCut([2, 0]));
	}

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public void TheValueOfToBytes_ReadsBackThroughIsCut(bool isCut) =>
		Assert.AreEqual(isCut, ClipboardDropEffects.IsCut(ClipboardDropEffects.ToBytes(isCut)));
}
