#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the input of a box: the control of the host shows below the message, its check disables the default
/// button and shows its message, the buttons, Enter and Escape keep answering, and a host form of two fields
/// validates and returns, in both presentations.
/// </summary>
[STATestClass]
public sealed class MessageBoxInputTests
{
	private static readonly MessageBoxButton<MessageBoxOutcome>[] s_okCancel =
	[
		new("OK", MessageBoxOutcome.OK, ModalButtonRoles.Default),
		new("Cancel", MessageBoxOutcome.Cancel, ModalButtonRoles.Cancel),
	];

	[TestMethod]
	public void AnInput_ShowsItsControlInThePartBelowTheMessage_AndSetsTheState()
	{
		var field = new TextBox();
		var content = new MessageBoxContent { Message = "Name:" };

		Assert.IsFalse(content.HasInput);

		content.SetInput(new MessageBoxInput(field));

		using IDisposable scope = TestHost.Realize(content);

		Assert.IsTrue(content.HasInput);
		Assert.AreSame(field, content.InputPart!.Content);

		content.SetInput(null);

		Assert.IsFalse(content.HasInput);
		Assert.IsNull(content.InputPart.Content);
	}

	[TestMethod]
	public void ARefusedInput_DisablesTheDefaultButtonAndShowsTheMessage_UntilTheInputIsAccepted()
	{
		var field = new TextBox();
		MessageBoxContent content = OpenContent(new MessageBoxInput(field, () => TextOf(field).Length > 0 ? null : "Enter a name."), out _);

		Assert.IsFalse(content.DefaultButton!.IsEnabled);
		Assert.AreEqual("Enter a name.", content.InputMessagePart!.Text);
		Assert.AreEqual("Enter a name.", content.InputProblem);
		Assert.IsTrue(content.Buttons[1].IsEnabled, "The cancel button answers whatever the input holds.");

		MessageBoxPresenterTestHelpers.SetText(field, "Name");

		Assert.IsTrue(content.DefaultButton.IsEnabled);
		Assert.IsNull(content.InputProblem);
		Assert.AreEqual("\u00A0", content.InputMessagePart.Text, "The line of the message stays, so the box keeps its size.");
	}

	[TestMethod]
	public void ACheckThatReturnsAnEmptyString_RefusesTheInputWithoutAMessage()
	{
		var field = new TextBox();
		MessageBoxContent content = OpenContent(new MessageBoxInput(field, () => TextOf(field).Length > 0 ? null : string.Empty), out _);

		Assert.IsFalse(content.DefaultButton!.IsEnabled);
		Assert.AreEqual(string.Empty, content.InputProblem);
		Assert.AreEqual("\u00A0", content.InputMessagePart!.Text);
	}

	[TestMethod]
	public void AnInputWithNoCheck_RefusesNothing_AndShowsNoMessageLine()
	{
		MessageBoxContent content = OpenContent(new MessageBoxInput(new TextBox()), out _);

		Assert.IsTrue(content.DefaultButton!.IsEnabled);
		Assert.IsNull(content.InputProblem);
		Assert.IsFalse(IsShown(content.InputMessagePart!));
	}

	[TestMethod]
	public void ABoxWithNoDefaultButton_GatesNoButton_AndStillShowsTheMessage()
	{
		var field = new TextBox();
		var content = new MessageBoxContent { Message = "Name:" };

		content.SetButtons(
			new MessageBoxButton<MessageBoxOutcome>[]
			{
				new("OK", MessageBoxOutcome.OK),
				new("Cancel", MessageBoxOutcome.Cancel, ModalButtonRoles.Cancel),
			},

			_ => { }
		);

		content.SetInput(new MessageBoxInput(field, () => "Never."));

		using IDisposable scope = TestHost.Realize(content);

		Assert.IsTrue(content.Buttons[0].IsEnabled);
		Assert.AreEqual("Never.", content.InputMessagePart!.Text);
	}

	[TestMethod]
	public void Revalidate_RunsTheCheckAgain_ForAChangeThatRaisesNoEvent()
	{
		bool accepted = false;
		var input = new MessageBoxInput(new Border(), () => accepted ? null : "Wait.");

		MessageBoxContent content = OpenContent(input, out _);

		Assert.IsFalse(content.DefaultButton!.IsEnabled);

		accepted = true;

		Assert.IsFalse(content.DefaultButton.IsEnabled, "The box cannot see a change that raises no event.");

		input.Revalidate();

		Assert.IsTrue(content.DefaultButton.IsEnabled);
	}

	[TestMethod]
	public void AnInputThatIsReplaced_ChecksNoMore()
	{
		var field = new TextBox();
		int checks = 0;

		string? Check()
		{
			checks++;
			return null;
		}

		MessageBoxContent content = OpenContent(new MessageBoxInput(field, Check), out _);

		int before = checks;

		MessageBoxPresenterTestHelpers.SetText(field, "a");

		Assert.IsGreaterThan(before, checks);

		content.SetInput(null);

		int after = checks;

		MessageBoxPresenterTestHelpers.SetText(field, "b");

		Assert.AreEqual(after, checks);
	}

	[TestMethod]
	public void TheMessageOfTheCheck_NeverWidensTheBox()
	{
		var field = new TextBox();

		var content = new MessageBoxContent { Message = "Name of the folder" };

		content.SetButtons(s_okCancel, _ => { });

		content.SetInput(
			new MessageBoxInput(
				field,
				() => field.Text == "long" ? "A file or folder with this name already exists in this location, so choose another name." : null
			)
		);

		using IDisposable scope = TestHost.Realize(content);

		content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

		double accepted = content.DesiredSize.Width;
		double acceptedHeight = content.DesiredSize.Height;

		MessageBoxPresenterTestHelpers.SetText(field, "long");

		content.InvalidateMeasure();
		content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

		Assert.AreEqual(accepted, content.DesiredSize.Width, "A long message wraps at the least width of the input and never widens the box.");
		Assert.IsGreaterThanOrEqualTo(acceptedHeight, content.DesiredSize.Height);
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void AHostFormOfTwoFields_ValidatesAndReturns_InEveryPresentation(ModalPresentationMode mode)
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var form = new TwoFieldForm();

			Task<MessageBoxOutcome> outcome = MessageBoxPresenterTestHelpers.PresentAsync(
				owner,

				options: MessageBoxPresentationOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = mode },
				},

				buttons: s_okCancel,
				out MessageBoxContent content,
				input: new MessageBoxInput(form.Panel, form.Check)
			);

			Assert.IsFalse(content.DefaultButton!.IsEnabled);
			Assert.AreEqual("Enter a user name.", content.InputMessagePart!.Text);

			MessageBoxPresenterTestHelpers.SetText(form.UserName, "lara");

			Assert.IsFalse(content.DefaultButton.IsEnabled);
			Assert.AreEqual("The password needs four characters.", content.InputMessagePart.Text);

			MessageBoxPresenterTestHelpers.SetText(form.Password, "croft");

			Assert.IsTrue(content.DefaultButton.IsEnabled);

			MessageBoxPresenterTestHelpers.Click(content.DefaultButton);

			Assert.AreEqual(MessageBoxOutcome.OK, MessageBoxPresenterTestHelpers.Await(outcome));
			Assert.AreEqual("lara", form.UserName.Text);
			Assert.AreEqual("croft", form.Password.Text);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void TheControlOfTheHost_LeavesTheBoxWhenTheBoxAnswers_SoAnotherBoxCanShowItAgain(ModalPresentationMode mode)
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var form = new TwoFieldForm(userName: "lara", password: "croft");
			var input = new MessageBoxInput(form.Panel, form.Check);

			Task<MessageBoxOutcome> first = MessageBoxPresenterTestHelpers.PresentAsync(
				owner,

				options: MessageBoxPresentationOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = mode },
				},

				buttons: s_okCancel,
				content: out MessageBoxContent firstContent,
				input: input
			);

			MessageBoxPresenterTestHelpers.Click(firstContent.DefaultButton!);

			Assert.AreEqual(MessageBoxOutcome.OK, MessageBoxPresenterTestHelpers.Await(first));
			Assert.IsNull(firstContent.InputPart!.Content);
			Assert.AreEqual("lara", form.UserName.Text, "The host reads its fields after the answer.");

			Task<MessageBoxOutcome> second = MessageBoxPresenterTestHelpers.PresentAsync(
				owner,

				options: MessageBoxPresentationOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = mode },
				},

				buttons: s_okCancel,
				content: out MessageBoxContent secondContent,
				input: input
			);

			MessageBoxPresenterTestHelpers.PressEscape(secondContent);

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxPresenterTestHelpers.Await(second));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_AnswersNothingToEnterWhileTheInputIsRefused_ButEscapeStillCancels()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var form = new TwoFieldForm();

			Task<MessageBoxOutcome> outcome = PresentOverlay(owner, new MessageBoxInput(form.Panel, form.Check), out _);

			ModalOverlay overlay = MessageBoxPresenterTestHelpers.OverlaysIn(owner).Single();

			Assert.IsTrue(MessageBoxPresenterTestHelpers.RaiseKey(overlay, Key.Enter), "The overlay keeps the key inside the box.");
			Assert.IsFalse(outcome.IsCompleted);

			Assert.IsTrue(MessageBoxPresenterTestHelpers.RaiseKey(overlay, Key.Escape));

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxPresenterTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_AnswersEnterOnceTheInputIsAccepted_FromAFieldOfTheHost()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var form = new TwoFieldForm(userName: "lara", password: "croft");

			Task<MessageBoxOutcome> outcome = PresentOverlay(owner, new MessageBoxInput(form.Panel, form.Check), out _);

			Assert.IsTrue(MessageBoxPresenterTestHelpers.RaiseKey(form.UserName, Key.Enter));

			Assert.AreEqual(MessageBoxOutcome.OK, MessageBoxPresenterTestHelpers.Await(outcome));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_LeavesEnterToATextBoxThatAcceptsReturn()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var notes = new TextBox { AcceptsReturn = true, Text = "a" };

			Task<MessageBoxOutcome> outcome = PresentOverlay(owner, new MessageBoxInput(notes), out _);

			_ = MessageBoxPresenterTestHelpers.RaiseKey(notes, Key.Enter);

			Assert.IsFalse(outcome.IsCompleted, "The overlay does not answer with the Enter of a text box that accepts Return.");
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheOverlay_PutsTheFocusInTheInput()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			var form = new TwoFieldForm();

			_ = PresentOverlay(owner, new MessageBoxInput(form.Panel, form.Check), out _);

			Assert.AreSame(form.UserName, MessageBoxPresenterTestHelpers.FocusedElementOf(owner));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheControlOfTheHost_LeavesTheBoxWhenTheTokenIsCanceledOnAnotherThread_SoAnotherBoxCanShowItAgain()
	{
		Window owner = MessageBoxPresenterTestHelpers.ShowOwner();

		try
		{
			using var cancellation = new CancellationTokenSource();

			var form = new TwoFieldForm(userName: "lara", password: "croft");
			var input = new MessageBoxInput(form.Panel, form.Check);

			Task<MessageBoxOutcome> first = MessageBoxPresenterTestHelpers.PresentAsync(
				owner,
				MessageBoxPresentationOptions.Default,
				s_okCancel,
				out MessageBoxContent firstContent,
				input: input,
				cancellationToken: cancellation.Token
			);

			Assert.AreSame(form.Panel, firstContent.InputPart!.Content);

			Task.Run(cancellation.Cancel).GetAwaiter().GetResult();

			MessageBoxPresenterTestHelpers.PumpUntilCompleted(first);

			Assert.IsInstanceOfType<OperationCanceledException>(MessageBoxPresenterTestHelpers.AwaitCanceled(first));
			Assert.IsNull(firstContent.InputPart!.Content, "The canceled box released the control of the host.");

			Task<MessageBoxOutcome> second = MessageBoxPresenterTestHelpers.PresentAsync(
				owner,
				MessageBoxPresentationOptions.Default,
				s_okCancel,
				out MessageBoxContent secondContent,
				input: input
			);

			Assert.AreSame(form.Panel, secondContent.InputPart!.Content);

			MessageBoxPresenterTestHelpers.Click(secondContent.Buttons[1]);

			Assert.AreEqual(MessageBoxOutcome.Cancel, MessageBoxPresenterTestHelpers.Await(second));
		}
		finally
		{
			owner.Close();
		}
	}

	private static Task<MessageBoxOutcome> PresentOverlay(Window owner, MessageBoxInput input, out MessageBoxContent content)
	{
		return MessageBoxPresenterTestHelpers.PresentAsync(
			owner,

			options: MessageBoxPresentationOptions.Default with
			{
				Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
			},

			buttons: s_okCancel,
			out content,
			input: input
		);
	}

	// A content with the OK and Cancel buttons and the input, realized so its parts exist, which a test reads without a window.
	private static MessageBoxContent OpenContent(MessageBoxInput input, out IDisposable scope)
	{
		var content = new MessageBoxContent { Message = "Name:" };

		content.SetButtons(s_okCancel, _ => { });
		content.SetInput(input);

		scope = TestHost.Realize(content);

		return content;
	}

	private static string TextOf(TextBox box) => box.Text ?? string.Empty;

	private static bool IsShown(Element element) =>
#if AVALONIA
		element.IsVisible;
#else
		element.Visibility == Visibility.Visible;
#endif // AVALONIA

	/// <summary>A host form of two fields, such as a login form, that the box shows in its input.</summary>
	private sealed class TwoFieldForm
	{
		internal TextBox UserName { get; } = new();

		internal TextBox Password { get; } = new();

		internal Panel Panel { get; } = new StackPanel();

		internal TwoFieldForm(string userName = "", string password = "")
		{
			UserName.Text = userName;
			Password.Text = password;

			Panel.Children.Add(UserName);
			Panel.Children.Add(Password);
		}

		internal string? Check()
		{
			if (TextOf(UserName).Length == 0)
				return "Enter a user name.";

			return TextOf(Password).Length < 4 ? "The password needs four characters." : null;
		}
	}
}
