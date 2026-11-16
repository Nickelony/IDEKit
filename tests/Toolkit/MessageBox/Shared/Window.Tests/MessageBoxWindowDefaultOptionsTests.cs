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
public sealed class MessageBoxWindowDefaultOptionsTests
{
	private static MessageBoxWindowOptions Quiet(MessageBoxWindowOptions options) => MessageBoxWindowTestHelpers.Quiet(options);

	[TestMethod]
	public void DefaultOptions_StartsAsTheDefaultOfEveryOption() => Assert.AreEqual(MessageBoxWindowOptions.Default, MessageBoxWindow.DefaultOptions);

	[TestMethod]
	public void DefaultOptions_ANullValue_Throws_AndLeavesTheDefaultAlone()
	{
		MessageBoxWindowOptions before = MessageBoxWindow.DefaultOptions;

		Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxWindow.DefaultOptions = null!);
		Assert.AreSame(before, MessageBoxWindow.DefaultOptions);
	}

	[TestMethod]
	public void DefaultOptions_AreReadByAShowAsyncWithoutOptions()
	{
		MessageBoxWindowOptions original = MessageBoxWindow.DefaultOptions;

		try
		{
			MessageBoxWindow.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
				Labels = MessageBoxLabels.Default with { Yes = "_Ja", No = "_Nein" },
			};

			(Snapshot snapshot, MessageBoxOutcome outcome) = MessageBoxWindowTestHelpers.ShowAndRead(
				owner => MessageBoxWindow.ShowAsync(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.YesNo),
				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.AreSequenceEqual(["_Ja", "_Nein"], snapshot.Captions);
			Assert.AreEqual(MessageBoxOutcome.None, outcome);
		}
		finally
		{
			MessageBoxWindow.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void DefaultOptions_AreReadByAGenericShowAsyncWithoutOptions()
	{
		MessageBoxWindowOptions original = MessageBoxWindow.DefaultOptions;

		try
		{
			MessageBoxWindow.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			MessageBoxButton<MessageBoxOutcome>[] buttons = [new("Go", MessageBoxOutcome.OK, MessageBoxButtonRoles.Cancel)];

			(Snapshot snapshot, MessageBoxOutcome outcome) = MessageBoxWindowTestHelpers.ShowAndRead(
				owner => MessageBoxWindow.ShowAsync(owner, message: "Text", caption: "Caption", icon: MessageBoxIcon.None, buttons),
				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.AreEqual(MessageBoxOutcome.OK, outcome);
		}
		finally
		{
			MessageBoxWindow.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void ABox_ReadsTheDefaultOptionsOnce_SoAChangeWhileItIsOpenDoesNotReachIt()
	{
		MessageBoxWindowOptions original = MessageBoxWindow.DefaultOptions;

		try
		{
			MessageBoxWindow.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			(Snapshot snapshot, _) = MessageBoxWindowTestHelpers.ShowAndRead(
				owner => MessageBoxWindow.ShowAsync(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.OK),

				box =>
				{
					MessageBoxWindow.DefaultOptions = Quiet(original) with
					{
						ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Center,
					};

					return Capture(box);
				}
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.IsNotNull(MessageBoxWindow.DefaultOptions.ConfigureContent);
		}
		finally
		{
			MessageBoxWindow.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void AWithOverride_ChangesOneBoxAndLeavesTheDefaultAlone()
	{
		MessageBoxWindowOptions original = MessageBoxWindow.DefaultOptions;

		try
		{
			MessageBoxWindowOptions forOneBox = Quiet(MessageBoxWindow.DefaultOptions) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			(Snapshot snapshot, _) = MessageBoxWindowTestHelpers.ShowAndRead(
				owner => MessageBoxWindow.ShowAsync(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.OK, options: forOneBox),
				Capture
			);

			Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			Assert.AreSame(original, MessageBoxWindow.DefaultOptions);
			Assert.IsNull(MessageBoxWindow.DefaultOptions.ConfigureContent);
		}
		finally
		{
			MessageBoxWindow.DefaultOptions = original;
		}
	}

	[TestMethod]
	public void TheOptionsOfACall_WinOverTheDefaultOptions()
	{
		MessageBoxWindowOptions original = MessageBoxWindow.DefaultOptions;

		try
		{
			MessageBoxWindow.DefaultOptions = Quiet(original) with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			};

			(Snapshot snapshot, _) = MessageBoxWindowTestHelpers.ShowAndRead(
				owner =>
					MessageBoxWindow.ShowAsync(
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
			MessageBoxWindow.DefaultOptions = original;
		}
	}

	private static Snapshot Capture(MessageBoxWindow box) =>
		new(((MessageBoxContent)box.Content!).HorizontalButtonsPanelAlignment, [.. box.Buttons.Select(MessageBoxWindowTestHelpers.CaptionOf)]);

	private sealed record Snapshot(HorizontalAlignment ButtonsAlignment, string[] Captions);
}
