namespace Nickelony.Toolkit.Modal.Tests;

[TestClass]
public sealed class ModalContentTests
{
	[TestMethod]
	public void AContentThatImplementsNoMember_StartsNoFocus_AndHasNothingToRefreshBeforeEnter()
	{
		IModalContent content = new EmptyContent();

		Assert.IsFalse(content.TryFocusInitial());

		content.OnAccepting();
	}

	[TestMethod]
	public void AContentThatImplementsOneMember_KeepsTheDefaultOfTheOther()
	{
		IModalContent content = new FocusingContent();

		Assert.IsTrue(content.TryFocusInitial());

		content.OnAccepting();
	}

	private sealed class EmptyContent : IModalContent;

	private sealed class FocusingContent : IModalContent
	{
		bool IModalContent.TryFocusInitial() => true;
	}
}
