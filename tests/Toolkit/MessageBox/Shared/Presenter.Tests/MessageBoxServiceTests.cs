#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.Modal.Avalonia;
using ResolvedOwner = Avalonia.Controls.TopLevel;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using Nickelony.Toolkit.Modal.Wpf;
using ResolvedOwner = System.Windows.Window;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the message box service from one source for both toolkits: it asks its resolver for the owner of each box, shows
/// the box over that window, and ends it with the token, for the preset call, the call with the buttons of the host and the
/// prompt.
/// </summary>
[STATestClass]
public sealed class MessageBoxServiceTests
{
	private enum SaveKind
	{
		None = 0,
		Save = 1,
	}

	[TestMethod]
	public void ThePresetCall_ShowsTheBoxOverTheWindowOfTheResolver_AndTheTokenClosesIt()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var resolver = new CountingResolver(owner);
			IMessageBoxService service = new MessageBoxService(resolver, OverlayOptions());

			using var cancellation = new CancellationTokenSource();

			Task<MessageBoxOutcome> outcome = service.ShowAsync(
				"Delete the file?",
				"Delete",
				MessageBoxButtons.YesNo,
				MessageBoxIcon.Warning,
				cancellationToken: cancellation.Token
			);

			Assert.AreEqual(1, resolver.Calls, "The service asks for the owner of each box.");
			Assert.HasCount(1, MessageBoxPresenterTestHelpers.OverlaysIn(owner), "The box shows over the window of the resolver.");

			cancellation.Cancel();

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheCallWithTheButtonsOfTheHost_ShowsTheBoxOverTheWindowOfTheResolver_AndTheTokenClosesIt()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var resolver = new CountingResolver(owner);
			var service = new MessageBoxService(resolver, OverlayOptions());

			using var cancellation = new CancellationTokenSource();

			MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Cancel)];

			Task<SaveKind> outcome = service.ShowAsync("Save the changes?", "Unsaved changes", buttons, MessageBoxIcon.Question, cancellation.Token);

			Assert.AreEqual(1, resolver.Calls);
			Assert.HasCount(1, MessageBoxPresenterTestHelpers.OverlaysIn(owner));

			cancellation.Cancel();

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_ShowsTheBoxOverTheWindowOfTheResolver_AndTheTokenClosesIt()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var resolver = new CountingResolver(owner);
			var service = new MessageBoxService(resolver, OverlayOptions());

			using var cancellation = new CancellationTokenSource();

			Task<MessageBoxPromptResult> result = service.PromptAsync("Name of the new file:", "New file", cancellationToken: cancellation.Token);

			Assert.AreEqual(1, resolver.Calls);
			Assert.HasCount(1, MessageBoxPresenterTestHelpers.OverlaysIn(owner));

			cancellation.Cancel();

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ACallWithAToken_ThatWasCanceledAlready_ThrowsWithoutShowingTheBox()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var service = new MessageBoxService(new CountingResolver(owner), OverlayOptions());

			using var cancellation = new CancellationTokenSource();

			cancellation.Cancel();

			Task<MessageBoxOutcome> outcome = service.ShowAsync("Delete the file?", cancellationToken: cancellation.Token);

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(outcome));
			Assert.IsEmpty(MessageBoxPresenterTestHelpers.OverlaysIn(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	private static MessageBoxPresentationOptions OverlayOptions() =>
		MessageBoxPresenterTestHelpers.Quiet(
			MessageBoxPresentationOptions.Default with
			{
				Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
			}
		);

	private sealed class CountingResolver(Window owner) : IMessageBoxOwnerResolver<ResolvedOwner>
	{
		internal int Calls { get; private set; }

		public ResolvedOwner? Resolve()
		{
			Calls++;

			return owner;
		}
	}
}
