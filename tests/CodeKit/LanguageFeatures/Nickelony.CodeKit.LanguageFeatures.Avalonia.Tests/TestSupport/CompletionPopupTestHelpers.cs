using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>Provides the editor and the shown popup that the completion popup tests share.</summary>
internal static class CompletionPopupTestHelpers
{
	/// <summary>
	/// Opens a completion popup over an editor shown in a host window, with items that replace the range
	/// by their own text.
	/// </summary>
	/// <param name="text">The text of the document.</param>
	/// <param name="startOffset">The offset where the replaced text starts.</param>
	/// <param name="endOffset">The offset where the replaced text ends.</param>
	/// <param name="itemTexts">The texts of the items; two items by default.</param>
	/// <returns>
	/// The shown popup with its editor and host window; dispose it to close the popup and the window.
	/// </returns>
	internal static ShownPopup Show(string text = "sample", int startOffset = 0, int endOffset = 6, params string[] itemTexts)
	{
		// The editor is shorter than a long text, so a test can scroll it.
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(text, static editor => editor.Height = 200.0);

		var popup = new CompletionPopup(editor.TextArea) { StartOffset = startOffset, EndOffset = endOffset };

		foreach (string itemText in itemTexts.Length == 0 ? ["alpha", "beta"] : itemTexts)
			popup.CompletionList.CompletionData.Add(new RecordingCompletionData(itemText, popup));

		popup.Show();

		return new ShownPopup(editor, hostWindow, popup);
	}

	/// <summary>Gets the index of the selected item of the popup's list.</summary>
	/// <param name="popup">The popup.</param>
	/// <returns>The index, or -1 when no item is selected.</returns>
	internal static int GetSelectedIndex(CompletionPopup popup) => popup.CompletionList.ListBox.SelectedIndex;

	/// <summary>A shown completion popup with the editor and the host window that it serves.</summary>
	/// <param name="Editor">The editor.</param>
	/// <param name="HostWindow">The window that shows the editor.</param>
	/// <param name="Popup">The shown popup.</param>
	internal readonly record struct ShownPopup(TextEditor Editor, HostWindow HostWindow, CompletionPopup Popup) : IDisposable
	{
		/// <summary>Closes the popup and the host window.</summary>
		public void Dispose()
		{
			Popup.Close();
			HostWindow.Dispose();
		}
	}

	/// <summary>A completion item that replaces the range by its text and records what the completion saw.</summary>
	/// <param name="text">The text of the item, which is also the text it inserts.</param>
	/// <param name="popup">The popup that shows the item.</param>
	internal sealed class RecordingCompletionData(string text, CompletionPopup popup) : ICompletionData
	{
		/// <summary>The number of times the popup completed the item.</summary>
		public int CompleteCount { get; private set; }

		/// <summary>The range the popup handed to the last completion, or <see langword="null"/> before any.</summary>
		public (int Offset, int Length)? CompletedRange { get; private set; }

		/// <summary>Whether the popup was already closed when the last completion began.</summary>
		public bool WasClosedWhenCompleted { get; private set; }

		/// <inheritdoc/>
		public IImage? Image => null;

		/// <inheritdoc/>
		public string Text => text;

		/// <inheritdoc/>
		public object Content => text;

		/// <inheritdoc/>
		public object Description => null!;

		/// <inheritdoc/>
		public double Priority => 0.0;

		/// <inheritdoc/>
		public void Complete(TextArea textArea, ISegment completionSegment, EventArgs insertionRequestEventArgs)
		{
			CompleteCount++;
			CompletedRange = (completionSegment.Offset, completionSegment.Length);
			WasClosedWhenCompleted = !popup.IsOpen;

			textArea.Document.Replace(completionSegment, text);
		}
	}
}
