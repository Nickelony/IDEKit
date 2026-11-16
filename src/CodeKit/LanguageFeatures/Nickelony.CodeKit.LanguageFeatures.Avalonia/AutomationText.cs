using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.LogicalTree;
using AvaloniaEdit;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

/// <summary>
/// Reads the text that a popup shows, so assistive technology can announce a popup whose content a host builds.
/// </summary>
/// <remarks>
/// The reader walks the logical tree of the content and joins the text of each text block, text box and editor
/// that it meets, one line for each, so rendered Markdown reads like its text.
/// </remarks>
internal static class AutomationText
{
	/// <summary>Reads the text of a content.</summary>
	/// <param name="content">The content of a popup, or <see langword="null"/> for a popup with none.</param>
	/// <returns>The text of the content, or an empty string when the content shows none.</returns>
	internal static string Of(object? content)
	{
		var text = new StringBuilder();

		Append(content, text);

		return text.ToString();
	}

	private static void Append(object? node, StringBuilder text)
	{
		switch (node)
		{
			case null:
				return;

			case string value:
				AppendLine(text, value);
				return;

			case TextBlock block:
				AppendLine(text, block.Inlines is { Count: > 0 } inlines ? InlineText(inlines) : block.Text);
				return;

			case TextBox box:
				AppendLine(text, box.Text);
				return;

			case TextEditor editor:
				AppendLine(text, editor.Text);
				return;

			case ILogical element:
				foreach (ILogical child in element.LogicalChildren)
					Append(child, text);

				return;
		}
	}

	private static string InlineText(InlineCollection inlines)
	{
		var text = new StringBuilder();

		foreach (Inline inline in inlines)
		{
			switch (inline)
			{
				case Run run:
					text.Append(run.Text);
					break;

				case Span { Inlines: { } children }:
					text.Append(InlineText(children));
					break;
			}
		}

		return text.ToString();
	}

	private static void AppendLine(StringBuilder text, string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
			return;

		if (text.Length > 0)
			text.Append('\n');

		text.Append(value.Trim());
	}
}
