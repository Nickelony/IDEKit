using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.CodeKit.Markdown.Wpf;

/// <summary>
/// The control that hosts the messages of a chat transcript and exposes the transcript to automation as a group.
/// </summary>
public sealed partial class ChatTranscriptView : Control
{
	static ChatTranscriptView()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(ChatTranscriptView), new FrameworkPropertyMetadata(typeof(ChatTranscriptView)));
		FocusableProperty.OverrideMetadata(typeof(ChatTranscriptView), new FrameworkPropertyMetadata(false));
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		CountTemplate();
		AttachParts(GetTemplateChild(MessagesHostPartName) as ContentPresenter);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ChatTranscriptViewAutomationPeer(this);

	private sealed class ChatTranscriptViewAutomationPeer(ChatTranscriptView owner) : FrameworkElementAutomationPeer(owner)
	{
		/// <inheritdoc/>
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		/// <inheritdoc/>
		protected override string GetClassNameCore() => nameof(ChatTranscriptView);

		/// <inheritdoc/>
		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
