namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Pins the no-action value of <see cref="AppliedAutoClosing"/>.</summary>
[TestClass]
public sealed class AppliedAutoClosingTests
{
	[TestMethod]
	public void None_ReportsNoAction()
	{
		AppliedAutoClosing none = AppliedAutoClosing.None;

		Assert.AreEqual(AutoClosingActionKind.None, none.Action.Kind);
		Assert.IsNull(none.Action.ClosingText);
		Assert.IsFalse(none.DidWrapSelection);
	}
}
