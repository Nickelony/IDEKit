using System.Windows;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

/// <summary>The call that reads the cursor of the desktop, which a popup asks for when it checks its window.</summary>
/// <param name="GetPosition">
/// Answers the position of the cursor in the screen coordinate space of <c>GetWindowRect</c>, or
/// <see langword="null"/> when the system cannot report it.
/// </param>
internal sealed record CursorPrimitives(Func<Point?> GetPosition)
{
	/// <summary>The call of the system.</summary>
	internal static CursorPrimitives Default { get; } = new(PopupWindowInterop.GetCursorPosition);
}
