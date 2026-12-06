using System.Windows;
using System.Windows.Threading;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

/// <summary>
/// Verifies the blocking <c>Show</c> overloads of the WPF window: each returns the outcome
/// of the box itself, reads the options the way <c>ShowAsync</c> does, and answers the cancel button when the window
/// closes without a choice.
/// </summary>
[STATestClass]
public sealed class MessageBoxPresenterShowTests
{
	private enum SaveKind
	{
		None = 0,
		Save = 1,
		Discard = 2,
	}

	[TestMethod]
	public void Show_WithAPresetSet_ReturnsTheOutcomeOfTheButtonThatWasClicked()
	{
		(MessageBoxOutcome outcome, Snapshot snapshot) = Run(
			owner => MessageBoxPresenter.Show(owner, message: "Text", caption: "Caption", buttons: MessageBoxButtons.YesNo, options: Quiet()),
			box => MessageBoxPresenterTestHelpers.Click(box.Buttons[1])
		);

		Assert.AreEqual(MessageBoxOutcome.No, outcome);
		Assert.AreSequenceEqual(["Yes", "No"], snapshot.Captions);
	}

	[TestMethod]
	public void Show_WithAPresetSet_ClosedWithoutAChoice_ReturnsTheOutcomeOfTheCancelButton()
	{
		(MessageBoxOutcome outcome, _) = Run(
			owner => MessageBoxPresenter.Show(owner, message: "Text", buttons: MessageBoxButtons.OKCancel, options: Quiet()),
			box => box.Close()
		);

		Assert.AreEqual(MessageBoxOutcome.Cancel, outcome);
	}

	[TestMethod]
	public void Show_WithAPresetSet_ShowsTheCaptionTheDefaultButtonAndTheOwner()
	{
		(_, Snapshot snapshot) = Run(
			owner =>
				MessageBoxPresenter.Show(
					owner,
					message: "Text",
					caption: "Caption",
					buttons: MessageBoxButtons.YesNoCancel,
					icon: MessageBoxIcon.Question,
					defaultButton: MessageBoxDefaultButton.Button2,
					options: Quiet()
				),

			box => box.Close()
		);

		Assert.AreEqual("Caption", snapshot.Title);
		Assert.AreSequenceEqual([false, true, false], snapshot.Defaults);
		Assert.IsTrue(snapshot.IsOwned);
	}

	[TestMethod]
	public void Show_WithoutOptions_ReadsTheDefaultOptions()
	{
		UsingDefault(
			Quiet() with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
				Labels = MessageBoxLabels.Default with { OK = "_Fine" },
			},

			() =>
			{
				(_, Snapshot snapshot) = Run(owner => MessageBoxPresenter.Show(owner, "Text"), box => box.Close());

				Assert.AreSequenceEqual(["_Fine"], snapshot.Captions);
				Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			}
		);
	}

	[TestMethod]
	public void Show_WithOptions_TheOptionsOfTheCallWinOverTheDefaultOptions()
	{
		UsingDefault(
			Quiet() with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			},

			() =>
			{
				(_, Snapshot snapshot) = Run(
					owner =>
						MessageBoxPresenter.Show(
							owner,
							"Text",

							options: Quiet() with
							{
								ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Center,
							}
						),

					box => box.Close()
				);

				Assert.AreEqual(HorizontalAlignment.Center, snapshot.ButtonsAlignment);
			}
		);
	}

	[TestMethod]
	public void Show_WithTheHostsButtons_ReturnsTheOutcomeOfTheHost_AndReadsTheDefaultOptions()
	{
		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Default), new("Discard", SaveKind.Discard)];

		UsingDefault(
			Quiet() with
			{
				ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
			},

			() =>
			{
				(SaveKind outcome, Snapshot snapshot) = Run(
					owner => MessageBoxPresenter.Show(owner, message: "Text", caption: "Caption", buttons, icon: MessageBoxIcon.Warning, options: null),
					box => MessageBoxPresenterTestHelpers.Click(box.Buttons[1])
				);

				Assert.AreEqual(SaveKind.Discard, outcome);
				Assert.AreSequenceEqual(["Save", "Discard"], snapshot.Captions);
				Assert.AreEqual("Caption", snapshot.Title);
				Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
			}
		);
	}

	[TestMethod]
	public void Show_WithPresetOutcomeButtons_AsTheGuideMigratesAThreeButtonQuestion_ReturnsTheClickedOutcome()
	{
		(MessageBoxOutcome result, Snapshot snapshot) = Run(
			owner =>
				MessageBoxPresenter.Show(
					owner,
					message: "Visual Studio Code is not installed. Would you like to install it now?",
					caption: "VSCode not found",
					icon: MessageBoxIcon.Question,

					buttons:
					[
						new MessageBoxButton<MessageBoxOutcome>("Yes", MessageBoxOutcome.Yes),
						new MessageBoxButton<MessageBoxOutcome>("No", MessageBoxOutcome.No),
						new MessageBoxButton<MessageBoxOutcome>("Select Code.exe file...", MessageBoxOutcome.Continue),
					],

					options: Quiet()
				),

			box => MessageBoxPresenterTestHelpers.Click(box.Buttons[2])
		);

		Assert.AreEqual(MessageBoxOutcome.Continue, result);
		Assert.AreSequenceEqual(["Yes", "No", "Select Code.exe file..."], snapshot.Captions);
	}

	[TestMethod]
	public void Show_WithTheHostsButtons_ClosedWithoutAChoice_ReturnsTheOutcomeOfTheCancelButton_OrTheDefaultValue()
	{
		MessageBoxButton<SaveKind>[] withCancel = [new("Save", SaveKind.Save), new("Discard", SaveKind.Discard, ModalButtonRoles.Cancel)];
		MessageBoxButton<SaveKind>[] withoutCancel = [new("Save", SaveKind.Save)];

		(SaveKind answered, _) = Run(
			owner => MessageBoxPresenter.Show(owner, message: "Text", caption: null, icon: MessageBoxIcon.None, buttons: withCancel, options: Quiet()),
			box => box.Close()
		);

		(SaveKind unanswered, _) = Run(
			owner =>
				MessageBoxPresenter.Show(owner, message: "Text", caption: null, icon: MessageBoxIcon.None, buttons: withoutCancel, options: Quiet()),

			box => box.Close()
		);

		Assert.AreEqual(SaveKind.Discard, answered);
		Assert.AreEqual(SaveKind.None, unanswered);
	}

	[TestMethod]
	public void Show_WithTheHostsButtonsAndOptions_ReadsTheOptionsOfTheCall()
	{
		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save, ModalButtonRoles.Cancel)];

		(SaveKind outcome, Snapshot snapshot) = Run(
			owner =>
				MessageBoxPresenter.Show(
					owner,
					message: "Text",
					caption: null,
					buttons,
					icon: MessageBoxIcon.None,

					options: Quiet() with
					{
						ConfigureContent = content => content.HorizontalButtonsPanelAlignment = HorizontalAlignment.Left,
					}
				),

			box => box.Close()
		);

		Assert.AreEqual(SaveKind.Save, outcome);
		Assert.AreEqual(HorizontalAlignment.Left, snapshot.ButtonsAlignment);
	}

	[TestMethod]
	public void Show_WithoutAnOwner_WithoutAnApplication_OpensTheBoxWithoutOneAndReturnsTheOutcome()
	{
		if (Application.Current is not null)
			Assert.Inconclusive("The test needs a process without a WPF application, because its windows are what the owner rule reads.");

		Snapshot? snapshot = null;

		Dispatcher.CurrentDispatcher.BeginInvoke(
			DispatcherPriority.Background,

			() =>
			{
				var box = new MessageBoxTestHost(
					PresentationSource
						.CurrentSources.OfType<PresentationSource>()
						.Select(source => source.RootVisual)
						.OfType<Window>()
						.Single(window => window.Content is MessageBoxContent)
				);

				snapshot = Capture(box, owner: null);
				box.Close();
			}
		);

		MessageBoxOutcome outcome = MessageBoxPresenter.Show(owner: null, "Text", options: Quiet());

		Assert.IsNotNull(snapshot);
		Assert.IsNull(snapshot.Owner);
		Assert.AreEqual(MessageBoxOutcome.OK, outcome);
	}

	[TestMethod]
	public void Show_WhoseTokenIsCanceledWhileTheBoxIsOpen_ClosesTheBox_AndThrows()
	{
		using var cancellation = new CancellationTokenSource();

		Assert.Throws<OperationCanceledException>(() =>
			Run(
				owner => MessageBoxPresenter.Show(owner, message: "Text", options: Quiet(), cancellationToken: cancellation.Token),
				box => cancellation.Cancel()
			)
		);
	}

	[TestMethod]
	public void Show_ChecksItsArguments_BeforeAnyWindowOpens()
	{
		MessageBoxButton<SaveKind>[] buttons = [new("Save", SaveKind.Save)];

		Assert.ThrowsExactly<ArgumentNullException>(() => MessageBoxPresenter.Show(null, message: null!));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MessageBoxPresenter.Show(null, "Text", buttons: (MessageBoxButtons)99));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			MessageBoxPresenter.Show<SaveKind>(
				owner: null,
				message: "Text",
				caption: null,
				buttons: null!,
				icon: MessageBoxIcon.None,
				options: null
			)
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			MessageBoxPresenter.Show(owner: null, message: "Text", caption: null, buttons, icon: (MessageBoxIcon)99, options: null)
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			MessageBoxPresenter.Show(owner: null, message: null!, caption: null, buttons, icon: MessageBoxIcon.None, options: null)
		);
	}

	private static MessageBoxPresentationOptions Quiet() => MessageBoxPresenterTestHelpers.Quiet(MessageBoxPresentationOptions.Default);

	/// <summary>Makes the options the default for the action, and puts the previous default back afterwards.</summary>
	private static void UsingDefault(MessageBoxPresentationOptions options, Action action)
	{
		MessageBoxPresentationOptions original = MessageBoxPresenter.DefaultOptions;

		try
		{
			MessageBoxPresenter.DefaultOptions = options;
			action();
		}
		finally
		{
			MessageBoxPresenter.DefaultOptions = original;
		}
	}

	/// <summary>
	/// Makes the blocking call with an open owner. A modal box does not return until it closes, so a queued action
	/// reads the open box and then ends it.
	/// </summary>
	private static (TOutcome Outcome, Snapshot Snapshot) Run<TOutcome>(Func<Window, TOutcome> show, Action<MessageBoxTestHost> end)
	{
		var owner = new Window();

		try
		{
			owner.Show();

			Snapshot? snapshot = null;

			owner.Dispatcher.BeginInvoke(
				DispatcherPriority.Background,

				() =>
				{
					var box = new MessageBoxTestHost(owner.OwnedWindows.Cast<Window>().Single(window => window.Content is MessageBoxContent));

					snapshot = Capture(box, owner);
					end(box);
				}
			);

			TOutcome outcome = show(owner);

			return (outcome, snapshot ?? throw new InvalidOperationException("The queued action did not run."));
		}
		finally
		{
			owner.Close();
		}
	}

	private static Snapshot Capture(MessageBoxTestHost box, Window? owner)
	{
		return new Snapshot(
			Title: box.Title ?? string.Empty,
			Captions: [.. box.Buttons.Select(MessageBoxPresenterTestHelpers.CaptionOf)],
			Defaults: [.. box.Buttons.Select(button => button.IsDefault)],
			ButtonsAlignment: box.Content.HorizontalButtonsPanelAlignment,
			Owner: box.Window.Owner,
			IsOwned: owner is not null && ReferenceEquals(box.Window.Owner, owner)
		);
	}

	/// <summary>What a test reads from the open box.</summary>
	private sealed record Snapshot(
		string Title,
		string[] Captions,
		bool[] Defaults,
		HorizontalAlignment ButtonsAlignment,
		Window? Owner,
		bool IsOwned
	);
}
