using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.Markdown.Avalonia;

public sealed partial class ChatTranscriptView : TemplatedControl
{
	static ChatTranscriptView() => FocusableProperty.OverrideDefaultValue<ChatTranscriptView>(false);

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		CountTemplate();
		AttachParts(e.NameScope.Find<ContentPresenter>(MessagesHostPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, MarkdownResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new ChatTranscriptViewAutomationPeer(this);

	private sealed class ChatTranscriptViewAutomationPeer(ChatTranscriptView owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(ChatTranscriptView);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
