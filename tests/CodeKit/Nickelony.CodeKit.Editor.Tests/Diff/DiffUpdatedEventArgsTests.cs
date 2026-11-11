using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class DiffUpdatedEventArgsTests
{
	[TestMethod]
	public void Constructor_KeepsTheDiff()
	{
		DiffResult result = LineDiffer.Compare("a\n", "b\n");

		Assert.AreSame(result, new DiffUpdatedEventArgs(result).Result);
	}

	[TestMethod]
	public void Constructor_ANullDiff_Throws() => Assert.Throws<ArgumentNullException>(() => new DiffUpdatedEventArgs(null!));
}
