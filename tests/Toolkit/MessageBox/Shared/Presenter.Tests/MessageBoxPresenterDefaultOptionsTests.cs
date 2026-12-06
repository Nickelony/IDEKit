#if AVALONIA
using Avalonia.Layout;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the options a host sets once for every box: the default is swapped as a whole, a box reads
/// it once when it is created, and a <c>with</c> override for one box leaves the default alone.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresenterDefaultOptionsTests
{
	private static MessageBoxPresentationOptions Quiet(MessageBoxPresentationOptions options) => MessageBoxPresenterTestHelpers.Quiet(options);

	[TestMethod]
	public void DefaultOptions_StartsAsTheDefaultOfEveryOption() => Assert.AreEqual(MessageBoxPresentationOptions.Default, MessageBoxPresenter.DefaultOptions);

	[TestMethod]
	public void DefaultOptions_ANullValue_Throws_AndLeavesTheDefaultAlone()
	{
		MessageBoxPresentationOptions before = MessageBoxPresenter.DefaultOptions;

		Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxPresenter.DefaultOptions = null!);
		Assert.AreSame(before, MessageBoxPresenter.DefaultOptions);
	}

	[TestMethod]
	public void DefaultOptions_AreReadByAShowAsyncWithoutOptions()
	{
		MessageBoxPresentationOptions original = MessageBoxPresenter.DefaultOptions;

		try
		{
			MessageBoxPresenter.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
				Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein" },
			};

			(Snapshot snapshot, MessageBoxOutcome outcome) = MessageBoxPresenterTestHelpers.ShowAndRead(
				owner => MessageBoxPresenter.ShowAsync(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.YesNo),
				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.AreSequenceEqual(["_Ja", "_Nein"], snapshot.Captions);
			Assert.AreEqual(MessageBoxOutcome.None, outcome);
		}
		finally
		{
			MessageBoxPresenter.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void DefaultOptions_AreReadByAGenericShowAsyncWithoutOptions()
	{
		MessageBoxPresentationOptions original = MessageBoxPresenter.DefaultOptions;

		try
		{
			MessageBoxPresenter.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			MessageBoxButton<MessageBoxOutcome>[] buttons = [new("Go", MessageBoxOutcome.OK, ModalButtonRoles.Cancel)];

			(Snapshot snapshot, MessageBoxOutcome outcome) = MessageBoxPresenterTestHelpers.ShowAndRead(
				owner => MessageBoxPresenter.ShowAsync(owner, message: "Text", caption: "Caption", buttons, icon: MessageBoxIcon.None, options: null),
				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.AreEqual(MessageBoxOutcome.OK, outcome);
		}
		finally
		{
			MessageBoxPresenter.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void ABox_ReadsTheDefaultOptionsOnce_SoAChangeWhileItIsOpenDoesNotReachIt()
	{
		MessageBoxPresentationOptions original = MessageBoxPresenter.DefaultOptions;

		try
		{
			MessageBoxPresenter.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			(Snapshot snapshot, _) = MessageBoxPresenterTestHelpers.ShowAndRead(
				owner => MessageBoxPresenter.ShowAsync(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.OK),

				box =>
				{
					MessageBoxPresenter.DefaultOptions = Quiet(original) with
					{
						ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Center,
					};

					return Capture(box);
				}
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.IsNotNull(MessageBoxPresenter.DefaultOptions.ConfigureContent);
		}
		finally
		{
			MessageBoxPresenter.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void AWithOverride_ChangesOneBoxAndLeavesTheDefaultAlone()
	{
		MessageBoxPresentationOptions original = MessageBoxPresenter.DefaultOptions;

		try
		{
			MessageBoxPresentationOptions forOneBox = Quiet(MessageBoxPresenter.DefaultOptions) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			(Snapshot snapshot, _) = MessageBoxPresenterTestHelpers.ShowAndRead(
				owner => MessageBoxPresenter.ShowAsync(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.OK, options: forOneBox),
				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.AreSame(original, MessageBoxPresenter.DefaultOptions);
			Assert.IsNull(MessageBoxPresenter.DefaultOptions.ConfigureContent);
		}
		finally
		{
			MessageBoxPresenter.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void TheOptionsOfACall_WinOverTheDefaultOptions()
	{
		MessageBoxPresentationOptions original = MessageBoxPresenter.DefaultOptions;

		try
		{
			MessageBoxPresenter.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			(Snapshot snapshot, _) = MessageBoxPresenterTestHelpers.ShowAndRead(
				owner =>
					MessageBoxPresenter.ShowAsync(
						owner,
						message: "Text",
						caption: "Caption",
						buttons: MessageBoxButtons.OK,

						options: Quiet(original) with
						{
							ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Center,
						}
					),

				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Center, snapshot.ButtonsAlignment);
		}
		finally
		{
			MessageBoxPresenter.DefaultOptions = original;
		}
	}

	private static Snapshot Capture(MessageBoxTestHost box) =>
		new(((MessageBoxContent)box.Content!).HorizontalButtonsPanelAlignment, [.. box.Buttons.Select(MessageBoxPresenterTestHelpers.CaptionOf)]);

	private sealed record Snapshot(HorizontalAlignment ButtonsAlignment, string[] Captions);
}
