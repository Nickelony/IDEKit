using System.Text;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Documents;

namespace Nickelony.CodeKit.Markdown.Avalonia;

/// <summary>
/// Exposes a rendered hyperlink to assistive technology as a hyperlink named by its text, which a client invokes
/// to open it.
/// </summary>
/// <remarks>
/// The role and the name do not depend on the target: a link whose target the renderer cannot open is still announced
/// as a hyperlink, and invoking it does nothing, as activating it with the pointer or the keyboard does nothing.
/// </remarks>
internal sealed class MarkdownLinkAutomationPeer(MarkdownLinkElement owner) : TextBlockAutomationPeer(owner), IInvokeProvider
{
	/// <inheritdoc/>
	void IInvokeProvider.Invoke() => owner.Open();

	/// <inheritdoc/>
	protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Hyperlink;

	/// <inheritdoc/>
	protected override string? GetNameCore()
	{
		if (AutomationProperties.GetName(owner) is { Length: > 0 } explicitName)
			return explicitName;

		var text = new StringBuilder();

		AppendText(owner.Inlines, text);

		return text.ToString();
	}

	// The text a reader announces: the runs of the link and of its emphasis spans, and the text of an inline code chip.
	private static void AppendText(InlineCollection? inlines, StringBuilder text)
	{
		if (inlines is null)
			return;

		foreach (Inline inline in inlines)
		{
			switch (inline)
			{
				case Run run:
					text.Append(run.Text);
					break;

				case Span span:
					AppendText(span.Inlines, text);
					break;

				case LineBreak:
					text.Append(' ');
					break;

				case InlineUIContainer { Child: Border { Child: TextBlock chip } }:
					text.Append(chip.Text);
					break;
			}
		}
	}
}
