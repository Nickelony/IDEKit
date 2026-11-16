using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nickelony.CodeKit.Markdown.Transcripts;

namespace Nickelony.CodeKit.Markdown.Avalonia;

internal sealed partial class ChatMessageElement : ContentControl
{
	/// <summary>Identifies the <see cref="Role"/> styled property.</summary>
	internal static readonly StyledProperty<ChatRole> RoleProperty = AvaloniaProperty.Register<ChatMessageElement, ChatRole>(
		nameof(Role),
		ChatRole.Assistant
	);

	static ChatMessageElement()
	{
		FocusableProperty.OverrideDefaultValue<ChatMessageElement>(false);

		RoleProperty.Changed.AddClassHandler<ChatMessageElement>(
			static (element, e) =>
			{
				element.PseudoClasses.Set(":user", e.NewValue is ChatRole.User);
				element.PseudoClasses.Set(":system", e.NewValue is ChatRole.System);
			}
		);
	}

	/// <summary>
	/// The role of the message, which the theme selects to give the frame the background of a user message
	/// or a system message.
	/// </summary>
	internal ChatRole Role
	{
		get => GetValue(RoleProperty);
		set => SetValue(RoleProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		CountTemplate();
	}
}
