#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIA

/// <summary>
/// The text field of a prompt as an input of the box: the field, its hint of an empty field and the check of its text.
/// </summary>
internal sealed class MessageBoxPromptInput
{
	private readonly TextBox _textBox;

	/// <summary>Creates the field with the initial text, the hint and the check that the options carry.</summary>
	/// <param name="prompt">The options of the prompt.</param>
	/// <param name="clearLabel">The name that automation reads for a clear button of the template of the field.</param>
	/// <param name="accessibleName">
	/// The name that automation reads for the field, or <see langword="null"/> to leave it unnamed.
	/// </param>
	internal MessageBoxPromptInput(MessageBoxPromptOptions prompt, string clearLabel, string? accessibleName)
	{
		_textBox = new PromptTextBox(clearLabel) { Text = prompt.InitialValue };

		ApplyInputStyle();

		if (accessibleName is { Length: > 0 })
			AutomationProperties.SetName(_textBox, accessibleName);

		Element control = _textBox;

#if AVALONIA
		_textBox.PlaceholderText = prompt.Placeholder;
#else
		if (prompt.Placeholder is { Length: > 0 } hint)
			control = AddHint(_textBox, hint);
#endif // AVALONIA

		Func<string, string?>? validate = prompt.Validate;

		Input = new MessageBoxInput(control, validate is null ? null : () => validate(Text));
	}

	/// <summary>The input that the box shows.</summary>
	internal MessageBoxInput Input { get; }

	/// <summary>The text of the field, which the box reads on the UI thread when it answers.</summary>
	internal string Text => _textBox.Text ?? string.Empty;

	// A host styles the field without walking the tree: a class of the field in Avalonia, and in WPF the style that the key names, which the field
	// looks up from where it sits once it is loaded. A local style value from a key that finds nothing would hide the implicit style of the host,
	// so the style is set only once the key resolves.
	private void ApplyInputStyle()
	{
#if AVALONIA
		_textBox.Classes.Add(MessageBoxResourceKeys.MessageBoxContentInputStyleClass);
#else
		void Resolve()
		{
			if (_textBox.TryFindResource(MessageBoxResourceKeys.MessageBoxContentInputStyle) is Style style && !ReferenceEquals(_textBox.Style, style))
				_textBox.Style = style;
		}

		Resolve();

		_textBox.Loaded += (_, _) => Resolve();
#endif // AVALONIA
	}

#if !AVALONIA
	// A WPF text box has no hint of its own, so a text block lies over its text area while the text is empty, takes no input, and follows the padding and
	// border of whatever style the box has once it is loaded.
	private static Grid AddHint(TextBox box, string hint)
	{
		var text = new TextBlock
		{
			Text = hint,
			IsHitTestVisible = false,
			Focusable = false,
			VerticalAlignment = VerticalAlignment.Top,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed,
		};

		text.SetResourceReference(TextBlock.ForegroundProperty, MessageBoxResourceKeys.MessageBoxContentInputPlaceholderForeground);

		box.TextChanged += (_, _) => text.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

		box.Loaded += (_, _) =>
			text.Margin = new Thickness(
				left: box.BorderThickness.Left + box.Padding.Left + 2.0,
				top: box.BorderThickness.Top + box.Padding.Top,
				right: box.BorderThickness.Right + box.Padding.Right + 2.0,
				bottom: 0.0
			);

		var layout = new Grid();

		layout.Children.Add(box);
		layout.Children.Add(text);

		return layout;
	}
#endif // !AVALONIA

	// A button in the template of a text box, such as the one that clears the text in a modern theme, shows a glyph and has no name of its own, so
	// assistive technology would read the glyph. The box names each such button once its template is applied.
	private sealed class PromptTextBox(string clearLabel) : TextBox
	{
#if AVALONIA
		protected override Type StyleKeyOverride => typeof(TextBox);

		protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
		{
			base.OnApplyTemplate(e);
			NameTemplateButtons();
		}

		private void NameTemplateButtons()
		{
			foreach (Button button in this.GetVisualDescendants().OfType<Button>())
			{
				if (string.IsNullOrEmpty(AutomationProperties.GetName(button)))
					AutomationProperties.SetName(button, clearLabel);
			}
		}
#else
		public override void OnApplyTemplate()
		{
			base.OnApplyTemplate();
			NameTemplateButtons(this);
		}

		private void NameTemplateButtons(DependencyObject parent)
		{
			int count = VisualTreeHelper.GetChildrenCount(parent);

			for (int index = 0; index < count; index++)
			{
				DependencyObject child = VisualTreeHelper.GetChild(parent, index);

				if (child is Button button && string.IsNullOrEmpty(AutomationProperties.GetName(button)))
					AutomationProperties.SetName(button, clearLabel);

				NameTemplateButtons(child);
			}
		}
#endif // AVALONIA
	}
}
