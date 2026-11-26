#if AVALONIA
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Nickelony.Toolkit.MessageBox.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nickelony.Toolkit.MessageBox.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the text prompt from one source: it returns the text that was entered, refuses the text its check refuses
/// with the message below the field, and cancels on Escape and on the close button, in both presentations.
/// </summary>
[STATestClass]
public sealed class MessageBoxPromptTests
{
	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ThePrompt_ReturnsTheEnteredText_WhenTheOkButtonAnswers(ModalPresentationMode mode)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(owner, mode, prompt: MessageBoxPromptOptions.Default, out MessageBoxContent content);

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "Notes.txt");

			MessageBoxWindowTestHelpers.Click(content.Buttons[0]);

			Assert.AreEqual(new MessageBoxPromptResult(MessageBoxOutcome.OK, "Notes.txt"), MessageBoxWindowTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void TheInputStyleOfTheContent_StylesTheFieldWithoutAWalkOfTheTree(ModalPresentationMode mode)
	{
#if !AVALONIA
		var style = new Style(typeof(TextBox));
#endif // AVALONIA

		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = MessageBoxWindowTestHelpers.PresentPromptAsync(
				owner,

				options: MessageBoxWindowOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = mode },
#if !AVALONIA
					ConfigureContent = content => content.Resources[MessageBoxResourceKeys.MessageBoxContentInputStyle] = style,
#endif // AVALONIA
				},

				MessageBoxPromptOptions.Default,
				out MessageBoxContent content
			);

#if AVALONIA
			Assert.IsTrue(FieldOf(content).Classes.Contains(MessageBoxResourceKeys.MessageBoxContentInputStyleClass));
#else
			// The field looks the key up from where it sits once it is loaded.
			content.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);

			Assert.AreSame(style, FieldOf(content).Style);
#endif // AVALONIA

			MessageBoxWindowTestHelpers.Click(content.Buttons[1]);
			_ = MessageBoxWindowTestHelpers.Await(result);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void TheInputStyleKey_WithNoResource_LeavesTheStyleOfTheTextBoxType()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(owner, ModalPresentationMode.Overlay, MessageBoxPromptOptions.Default, out MessageBoxContent content);

#if !AVALONIA
			// A local style that no key supplied would hide the implicit style of the host.
			Assert.IsNull(FieldOf(content).ReadLocalValue(FrameworkElement.StyleProperty) as Style);
#else
			Assert.IsTrue(FieldOf(content).Classes.Contains(MessageBoxResourceKeys.MessageBoxContentInputStyleClass));
#endif // AVALONIA

			MessageBoxWindowTestHelpers.Click(content.Buttons[1]);
			_ = MessageBoxWindowTestHelpers.Await(result);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_StartsWithTheInitialValue_AndPutsTheFocusInTheField()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(
				owner,
				mode: ModalPresentationMode.Overlay,

				prompt: MessageBoxPromptOptions.Default with
				{
					InitialValue = "Untitled",
				},

				out MessageBoxContent content
			);

			Assert.AreEqual("Untitled", FieldOf(content).Text);
			Assert.AreSame(FieldOf(content), MessageBoxWindowTestHelpers.FocusedElementOf(owner));

			MessageBoxWindowTestHelpers.Click(content.Buttons[0]);

			Assert.AreEqual("Untitled", MessageBoxWindowTestHelpers.Await(result).Text);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ThePrompt_RefusesTheTextThatItsCheckRefuses_WithTheMessageBelowTheField(ModalPresentationMode mode)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(
				owner,
				mode,

				prompt: MessageBoxPromptOptions.Default with
				{
					Validate = RefuseSlashes,
				},

				out MessageBoxContent content
			);

			Assert.IsTrue(content.DefaultButton!.IsEnabled);

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "a/b");

			Assert.IsFalse(content.DefaultButton.IsEnabled);
			Assert.AreEqual("A name has no slash.", content.InputMessagePart!.Text);

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "a-b");

			Assert.IsTrue(content.DefaultButton.IsEnabled);

			MessageBoxWindowTestHelpers.Click(content.DefaultButton);

			Assert.AreEqual(new MessageBoxPromptResult(MessageBoxOutcome.OK, "a-b"), MessageBoxWindowTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_ExposesTheMessageOfItsCheckToAutomation_AsALiveTextWhileTheTextIsRefused()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = Present(
				owner,
				mode: ModalPresentationMode.Overlay,

				prompt: MessageBoxPromptOptions.Default with
				{
					Validate = RefuseSlashes,
				},

				out MessageBoxContent content
			);

#if AVALONIA
			AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(content.InputMessagePart!);
#else
			AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(content.InputMessagePart!);
#endif // AVALONIA

			Assert.IsFalse(peer.IsControlElement() && peer.IsContentElement());

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "a/b");

			Assert.IsTrue(peer.IsControlElement());
			Assert.IsTrue(peer.IsContentElement());
			Assert.AreEqual("A name has no slash.", peer.GetName());
			Assert.AreEqual(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(content.InputMessagePart!));

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "a-b");

			Assert.IsFalse(peer.IsControlElement() && peer.IsContentElement());
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_AnswersNothingToEnter_WhileTheTextIsRefused_AndOkToEnterOnceItIsAccepted()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(
				owner,
				mode: ModalPresentationMode.Overlay,

				prompt: MessageBoxPromptOptions.Default with
				{
					InitialValue = "a/b",
					Validate = RefuseSlashes,
				},

				out MessageBoxContent content
			);

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(FieldOf(content), Key.Enter));
			Assert.IsFalse(result.IsCompleted);

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "ab");

			Assert.IsTrue(MessageBoxWindowTestHelpers.RaiseKey(FieldOf(content), Key.Enter));

			Assert.AreEqual(new MessageBoxPromptResult(MessageBoxOutcome.OK, "ab"), MessageBoxWindowTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	[DataRow(ModalPresentationMode.Window)]
	[DataRow(ModalPresentationMode.Overlay)]
	public void ThePrompt_CancelsWithNoText_OnEscape(ModalPresentationMode mode)
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(
				owner,
				mode,

				prompt: MessageBoxPromptOptions.Default with
				{
					InitialValue = "kept",
				},

				out MessageBoxContent content
			);

			MessageBoxWindowTestHelpers.PressEscape(content);

			Assert.AreEqual(new MessageBoxPromptResult(MessageBoxOutcome.Cancel, Text: null), MessageBoxWindowTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_CancelsWithNoText_WhenTheWindowCloses()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			Task<MessageBoxPromptResult> result = Present(
				owner,
				mode: ModalPresentationMode.Window,
				prompt: MessageBoxPromptOptions.Default,
				out MessageBoxContent content
			);

			MessageBoxWindowTestHelpers.WindowOf(content)!.Close();

			Assert.AreEqual(new MessageBoxPromptResult(MessageBoxOutcome.Cancel, Text: null), MessageBoxWindowTestHelpers.Await(result));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_NamesItsButtonsByTheLabelsOfTheOptions()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = MessageBoxWindowTestHelpers.PresentPromptAsync(
				owner,

				options: MessageBoxWindowOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
					Labels = MessageBoxLabels.Default with { OK = "_Rename", Cancel = "_Abandon" },
				},

				prompt: MessageBoxPromptOptions.Default,
				out MessageBoxContent content
			);

			Assert.AreEqual("_Rename", MessageBoxWindowTestHelpers.CaptionOf(content.Buttons[0]));
			Assert.AreEqual("_Abandon", MessageBoxWindowTestHelpers.CaptionOf(content.Buttons[1]));
			Assert.AreSame(content.Buttons[0], content.DefaultButton);
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_NamesItsFieldByItsMessage_AndItsButtonsWithoutTheAccessKey()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = MessageBoxWindowTestHelpers.PresentPromptAsync(
				owner,

				options: MessageBoxWindowOptions.Default with
				{
					Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
					Labels = MessageBoxLabels.Default with { OK = "_Rename", Cancel = "Ab__ort" },
				},

				prompt: MessageBoxPromptOptions.Default,
				out MessageBoxContent content
			);

			Assert.AreEqual("Rename", NameOf(content.Buttons[0]));
			Assert.AreEqual("Ab_ort", NameOf(content.Buttons[1]));
			Assert.AreEqual("Name of the new file:", NameOf(FieldOf(content)));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_NamesAButtonOfTheTemplateOfItsField_ByTheClearLabel()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = Present(
				owner,
				mode: ModalPresentationMode.Overlay,

				prompt: MessageBoxPromptOptions.Default with
				{
					ClearLabel = "Empty the field",
				},

				out MessageBoxContent content
			);

			Button clear = ReplaceTemplateWithAClearButton(FieldOf(content));

			Assert.AreEqual("Empty the field", AutomationProperties.GetName(clear));
		}
		finally
		{
			owner.Close();
		}
	}

	[TestMethod]
	public void ThePrompt_ShowsThePlaceholderOnlyWhileTheFieldIsEmpty()
	{
		Window owner = MessageBoxWindowTestHelpers.ShowOwner();

		try
		{
			_ = Present(
				owner,
				mode: ModalPresentationMode.Overlay,

				prompt: MessageBoxPromptOptions.Default with
				{
					Placeholder = "File name",
				},

				out MessageBoxContent content
			);

			Assert.IsTrue(IsPlaceholderShown(content, "File name"));

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), "a");

			Assert.IsFalse(IsPlaceholderShown(content, "File name"));

			MessageBoxWindowTestHelpers.SetText(FieldOf(content), string.Empty);

			Assert.IsTrue(IsPlaceholderShown(content, "File name"));
		}
		finally
		{
			owner.Close();
		}
	}

	private static string NameOf(Control element)
	{
#if AVALONIA
		return ControlAutomationPeer.CreatePeerForElement(element).GetName();
#else
		return UIElementAutomationPeer.CreatePeerForElement(element).GetName();
#endif // AVALONIA
	}

	// A template of the field with a button that has no name, as the button that clears the text in a modern theme.
	private static Button ReplaceTemplateWithAClearButton(TextBox field)
	{
#if AVALONIA
		field.Template = new FuncControlTemplate<TextBox>(
			(_, scope) =>
			{
				var presenter = new TextPresenter();

				scope.Register("PART_TextPresenter", presenter);

				return new StackPanel
				{
					Children =
					{
						presenter,
						new Button { Content = "E894" },
					},
				};
			}
		);

		field.ApplyTemplate();

		return field.GetVisualDescendants().OfType<Button>().Single();
#else
		var button = new FrameworkElementFactory(typeof(Button));

		button.SetValue(ContentControl.ContentProperty, "E894");

		field.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = button };
		field.ApplyTemplate();

		return MessageBoxWindowTestHelpers.Descendant<Button>(field)!;
#endif // AVALONIA
	}

	private static string? RefuseSlashes(string text) => text.Contains('/', StringComparison.Ordinal) ? "A name has no slash." : null;

	private static Task<MessageBoxPromptResult> Present(
		Window owner,
		ModalPresentationMode mode,
		MessageBoxPromptOptions prompt,
		out MessageBoxContent content
	)
	{
		return MessageBoxWindowTestHelpers.PresentPromptAsync(
			owner,

			options: MessageBoxWindowOptions.Default with
			{
				Modal = ModalOptions.Default with { Presentation = mode },
			},

			prompt,
			out content
		);
	}

	private static TextBox FieldOf(MessageBoxContent content) => MessageBoxWindowTestHelpers.Descendant<TextBox>(content.InputPart!)!;

	// The Avalonia text box draws its own placeholder, and the WPF prompt lays a text block over the field.
	private static bool IsPlaceholderShown(MessageBoxContent content, string placeholder)
	{
#if AVALONIA
		return FieldOf(content).PlaceholderText == placeholder && string.IsNullOrEmpty(FieldOf(content).Text);
#else
		TextBlock? hint = MessageBoxWindowTestHelpers.Descendant<TextBlock>(content.InputPart!);

		return hint is { Visibility: Visibility.Visible } && hint.Text == placeholder;
#endif // AVALONIA
	}
}
