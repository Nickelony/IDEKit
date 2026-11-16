using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

/// <summary>
/// Reads the text that a popup shows, so assistive technology can announce a popup whose content a host builds.
/// </summary>
/// <remarks>
/// The reader walks the logical tree of the content and joins the text of each text block, text box,
/// editor and document that it meets, one line for each, so rendered Markdown reads like its text.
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

			// A text block built from inlines, such as a hyperlink, reports no text of its own, so its inlines are read as part of the tree.
			case TextBlock block when !string.IsNullOrEmpty(block.Text):
				AppendLine(text, block.Text);
				return;

			case Run run:
				AppendLine(text, run.Text);
				return;

			case TextBox box:
				AppendLine(text, box.Text);
				return;

			case TextEditor editor:
				AppendLine(text, editor.Text);
				return;

			case FlowDocument document:
				AppendLine(text, new TextRange(document.ContentStart, document.ContentEnd).Text);
				return;

			case FlowDocumentScrollViewer viewer:
				Append(viewer.Document, text);
				return;

			case RichTextBox box:
				Append(box.Document, text);
				return;

			case DependencyObject element:
				foreach (object child in LogicalTreeHelper.GetChildren(element))
					Append(child, text);

				return;
		}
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
