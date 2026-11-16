#if AVALONIA
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.TextMate.Avalonia;

#else
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.TextMate.Wpf;

#endif // AVALONIA

/// <summary>
/// Groups the test-only hooks of <see cref="TextMateHighlightingSession"/> so the session's public <c>Start</c>
/// signature stays free of test-only parameters.
/// </summary>
internal sealed class TextMateHighlightingSessionTestHooks
{
	/// <summary>
	/// Invoked once the session's resources exist, before the grammar is applied; <see langword="null"/> in production.
	/// </summary>
	/// <remarks>
	/// A test captures the created line list here, or makes the setup fail inside the rollback window.
	/// </remarks>
	internal Action<TextMateDocumentLineList>? LineListCreated { get; init; }
}
