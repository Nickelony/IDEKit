using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.LinkedEditing;

/// <summary>Groups the required and optional host hooks used by the <see cref="LinkedEditingController"/>.</summary>
/// <remarks>
/// The controller runs every hook on its dispatcher thread. A hook should not throw:
/// a failure that escapes one is contained and logged. The controller rejects a <see cref="GetText"/>,
/// <see cref="GetCaretOffset"/> or <see cref="ApplyEdits"/> that is <see langword="null"/>.
/// </remarks>
public sealed class LinkedEditingControllerHooks
{
	/// <summary>Returns the current text of the document, which a request sends to the provider.</summary>
	public required Func<string> GetText { get; init; }

	/// <summary>Returns the offset of the caret in the text that <see cref="GetText"/> returns.</summary>
	public required Func<int> GetCaretOffset { get; init; }

	/// <summary>
	/// Writes the edits that keep the linked ranges equal into the document, as one step that continues the edit
	/// that caused them.
	/// </summary>
	/// <remarks>
	/// The edits address the text that <see cref="GetText"/> returns, never overlap,
	/// and leave the range the user is editing alone. The change events of the applied edits
	/// reach <see cref="LinkedEditingController.HandleTextChanged(TextIncrementalEdit)"/> before the hook returns,
	/// and the controller ignores them.
	/// </remarks>
	public required Action<IReadOnlyList<TextIncrementalEdit>> ApplyEdits { get; init; }

	/// <summary>
	/// The optional hook that shows the linked ranges of the caret, or an empty list when none is linked,
	/// such as a background behind each range.
	/// </summary>
	public Action<IReadOnlyList<TextRange>>? ShowRanges { get; init; }

	/// <summary>
	/// The optional hook that releases the editor wiring,
	/// which the controller calls once, from <see cref="LinkedEditingController.Dispose"/>.
	/// </summary>
	public Action? Detach { get; init; }
}
