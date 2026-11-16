using System.Runtime.CompilerServices;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
#if AVALONIA
using AvaloniaEdit.Editing;
using PointerModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;

#else
using ICSharpCode.AvalonEdit.Editing;
using PointerModifiers = System.Windows.Input.ModifierKeys;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;

#endif // AVALONIA

/// <summary>
/// Lets a pointer gesture that wins a press tell the other gestures of the same text area
/// to leave it, whichever attached first.
/// </summary>
/// <remarks>
/// <para>
/// Two gestures can hold the same modifiers, such as the click that opens a link and the click
/// that goes to a definition. The engines raise the handlers of one element in opposite orders, so the order
/// of attachment cannot decide between them. A gesture that has a claim over an offset registers it here, and a gesture
/// that would also take the press asks first.
/// </para>
/// <para>
/// Every member runs on the thread of the text area, where the presses arrive.
/// </para>
/// </remarks>
internal static class PointerPressGate
{
	private static readonly ConditionalWeakTable<TextArea, List<Func<int, PointerModifiers, bool>>> s_claims = [];

	/// <summary>Registers the claim of a gesture over the presses of a text area.</summary>
	/// <param name="textArea">The text area whose presses the gesture takes.</param>
	/// <param name="claims">Reports whether the gesture takes a press at an offset that holds the modifiers.</param>
	/// <returns>A subscription that removes the claim when it is disposed.</returns>
	internal static IDisposable Add(TextArea textArea, Func<int, PointerModifiers, bool> claims)
	{
		List<Func<int, PointerModifiers, bool>> registered = s_claims.GetOrCreateValue(textArea);
		registered.Add(claims);

		return new ActionSubscription(() => registered.Remove(claims));
	}

	/// <summary>
	/// Determines whether another gesture of the text area takes a press at an offset that holds the modifiers.
	/// </summary>
	/// <param name="textArea">The text area that received the press.</param>
	/// <param name="offset">The offset of the text under the press.</param>
	/// <param name="modifiers">The modifier keys the press holds.</param>
	/// <returns>
	/// <see langword="true"/> when a registered gesture takes the press; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool Holds(TextArea textArea, int offset, PointerModifiers modifiers)
	{
		return s_claims.TryGetValue(textArea, out List<Func<int, PointerModifiers, bool>>? registered)
			&& registered.Any(claims => claims(offset, modifiers));
	}
}
