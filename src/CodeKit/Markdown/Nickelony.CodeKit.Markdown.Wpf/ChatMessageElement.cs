using System.Windows;
using System.Windows.Controls;
using Nickelony.CodeKit.Markdown.Transcripts;

namespace Nickelony.CodeKit.Markdown.Wpf;

internal sealed partial class ChatMessageElement : ContentControl
{
	/// <summary>
	/// Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.
	/// </summary>
	internal static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(ChatMessageElement));

	/// <summary>Identifies the <see cref="Role"/> dependency property.</summary>
	internal static readonly DependencyProperty RoleProperty = DependencyProperty.Register(
		name: nameof(Role),
		propertyType: typeof(ChatRole),
		ownerType: typeof(ChatMessageElement),
		typeMetadata: new FrameworkPropertyMetadata(ChatRole.Assistant)
	);

	static ChatMessageElement()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ChatMessageElement), new FrameworkPropertyMetadata(typeof(ChatMessageElement)));
		FocusableProperty.OverrideMetadata(typeof(ChatMessageElement), new FrameworkPropertyMetadata(false));
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		CountTemplate();
	}

	/// <summary>
	/// The corner radius of the frame, which the default theme reads
	/// from <see cref="MarkdownResourceKeys.ChatTranscriptViewMessageCornerRadius"/>.
	/// </summary>
	internal CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <summary>
	/// The role of the message, which the template triggers on to give the frame the background of a user message
	/// or a system message.
	/// </summary>
	internal ChatRole Role
	{
		get => (ChatRole)GetValue(RoleProperty);
		set => SetValue(RoleProperty, value);
	}
}
