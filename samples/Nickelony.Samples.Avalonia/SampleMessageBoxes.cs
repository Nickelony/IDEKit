using System.IO;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Nickelony.Toolkit.MessageBox;
using Nickelony.Toolkit.MessageBox.Avalonia;
using Nickelony.Toolkit.Modal;
using Nickelony.Toolkit.Modal.Avalonia;

namespace Nickelony.Samples.Avalonia;

/// <summary>
/// The message boxes of the sample that ask for input: the name of a file, and a form of two fields in the box.
/// </summary>
internal static class SampleMessageBoxes
{
	/// <summary>
	/// Asks for the name of a new file with a text prompt and returns a sentence that says what the user answered.
	/// </summary>
	internal static async Task<string> AskForFileNameAsync(Window owner)
	{
		MessageBoxPromptResult result = await MessageBoxPresenter.PromptAsync(
			owner,
			message: "Name of the new file:",
			caption: "New file",
			icon: MessageBoxIcon.Question,

			prompt: new MessageBoxPromptOptions
			{
				InitialValue = "Notes.txt",
				Placeholder = "File name",
				Validate = CheckFileName,
			}
		);

		return result.Text is { } name ? $"The prompt accepted the name {name}." : "The prompt was canceled.";
	}

	/// <summary>
	/// Asks to sign in with a form of two fields that an overlay box holds, and returns a sentence that says
	/// what the user answered.
	/// </summary>
	internal static async Task<string> SignInAsync(Window owner)
	{
		var userName = new TextBox();
		var password = new TextBox { PasswordChar = '*' };

		var form = new Grid
		{
			ColumnDefinitions = [new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star)],
			RowDefinitions = [new RowDefinition(), new RowDefinition()],
		};

		AddRow(form, row: 0, label: "User name", field: userName);
		AddRow(form, row: 1, label: "Password", field: password);

		MessageBoxOutcome outcome = await MessageBoxPresenter.ShowAsync(
			owner,
			message: "Sign in to the sample server.",
			caption: "Sign in",
			buttons: MessageBoxButtons.OKCancel,
			icon: MessageBoxIcon.Information,
			defaultButton: MessageBoxDefaultButton.Button1,

			options: MessageBoxPresenter.DefaultOptions with
			{
				Modal = ModalOptions.Default with { Presentation = ModalPresentationMode.Overlay },
				Labels = MessageBoxPresenter.DefaultOptions.Labels with { OK = "_Sign in" },
			},

			input: new MessageBoxInput(form, validate: () => CheckCredentials(userName.Text ?? string.Empty, password.Text ?? string.Empty))
		);

		return outcome == MessageBoxOutcome.OK ? $"Signed in as {userName.Text}." : "Signing in was canceled.";
	}

	// An empty name refuses the name with no message, so the field stays quiet until the user types.
	private static string? CheckFileName(string name)
	{
		if (name.Length == 0)
			return string.Empty;

		return name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "A file name cannot contain \\ / : * ? \" < > or |." : null;
	}

	private static string? CheckCredentials(string userName, string password)
	{
		if (userName.Length == 0)
			return password.Length == 0 ? string.Empty : "Enter a user name.";

		return password.Length < 6 ? "The password needs at least six characters." : null;
	}

	// The caption names the field it sits beside, which the field would otherwise lack for automation.
	internal static void AddRow(Grid form, int row, string label, Control field)
	{
		double gap = row == 0 ? 8.0 : 0.0;

		var caption = new TextBlock
		{
			Text = label,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(left: 0, top: 0, right: 12, bottom: gap),
		};

		field.Margin = new Thickness(left: 0, top: 0, right: 0, bottom: gap);

		AutomationProperties.SetLabeledBy(field, caption);

		Grid.SetRow(caption, row);
		Grid.SetRow(field, row);

		Grid.SetColumn(field, 1);

		form.Children.Add(caption);
		form.Children.Add(field);
	}
}
