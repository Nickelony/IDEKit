using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia.Input;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Editing;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using PointerModifiers = Avalonia.Input.KeyModifiers;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Editing;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using PointerModifiers = System.Windows.Input.ModifierKeys;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;

#endif // AVALONIA

/// <summary>
/// Navigates to the definition under a click that holds the navigation modifiers on the <see cref="TextArea"/>
/// of an engine.
/// </summary>
/// <remarks>
/// <para>
/// The gesture
/// reads the press of the pointer and the modifier keys of the engine, so it extends the text area and is bound
/// to the engine. The navigation itself is <see cref="CodeEditorDefinitionExtensions.GoToDefinitionAsync"/>
/// of the language-feature controllers, which works on the editor contract.
/// </para>
/// <para>
/// Every entry point runs on the thread that owns the text area. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesNavigationGuide.md#definition-navigation">guide</see>
/// owns the caret placement, the thread marshaling and the cancellation rules.
/// </para>
/// </remarks>
public static class TextAreaNavigationExtensions
{
	/// <summary>
	/// Navigates to the definition of the symbol under a left click that holds the navigation modifiers,
	/// until disposed.
	/// </summary>
	/// <param name="textArea">The text area whose clicks navigate.</param>
	/// <param name="documentUri">The URI of the document the text area shows; every request carries it.</param>
	/// <param name="provider">
	/// The provider that resolves the definition, for example a language-server provider.
	/// </param>
	/// <param name="tryNavigateCrossFileDefinitionAsync">
	/// An optional callback that navigates to a definition in another file;
	/// see <see cref="CodeEditorDefinitionExtensions"/> for how a cross-file location is reported.
	/// </param>
	/// <param name="modifiers">
	/// The modifier keys a click holds to navigate, and no others. Where the parameter accepts <see langword="null"/>,
	/// that value selects the platform's command modifier: Meta on macOS and Control elsewhere.
	/// </param>
	/// <param name="logger">
	/// The logger that receives a failed navigation, or <see langword="null"/> to log nothing.
	/// </param>
	/// <returns>
	/// A subscription that detaches the gesture and cancels a navigation in flight when it is disposed.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="documentUri"/>,
	/// or <paramref name="provider"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A single left press that holds exactly <paramref name="modifiers"/>
	/// over the text of a line navigates through <see cref="CodeEditorDefinitionExtensions.GoToDefinitionAsync"/>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesNavigationGuide.md#definition-navigation">guide</see>
	/// lists the presses that stay plain clicks. A navigation that shows its target is a jump of the history attached
	/// to the editor, as <see cref="CodeEditorDefinitionExtensions"/> says.
	/// </para>
	/// <para>
	/// A click that resolves no definition places the caret at the clicked position, unless the document or the caret
	/// changed while the definition resolved. Attach and dispose on the text area's thread.
	/// </para>
	/// <para>
	/// After the text area replaces its document, a click there is a plain
	/// click and the navigation in flight is canceled, so a host attaches the gesture again for the new document,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/EditorLanguageFeaturesGuide.md#one-controller-per-document">language-features guide</see>
	/// says.
	/// </para>
	/// </remarks>
	public static IDisposable AttachPointerNavigation(
		this TextArea textArea,
		DocumentUri documentUri,
		IDefinitionProvider provider,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateCrossFileDefinitionAsync = null,
#if AVALONIA
		KeyModifiers? modifiers = null,
#else
		ModifierKeys modifiers = ModifierKeys.Control,
#endif
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(provider);

		ArgumentNullException.ThrowIfNull(documentUri);

#if AVALONIA
		PointerModifiers navigationModifiers = modifiers ?? CommandModifiers(OperatingSystem.IsMacOS());
#else
		PointerModifiers navigationModifiers = modifiers;
#endif

		return new PointerNavigationSession(
			textArea,
			documentUri,
			provider,
			tryNavigateCrossFileDefinitionAsync,
			modifiers: navigationModifiers,
			logger: logger
		);
	}

#if AVALONIA
	/// <summary>
	/// The modifier that a platform's command gestures hold: Meta, the Command key, on macOS, and Control elsewhere.
	/// </summary>
	internal static KeyModifiers CommandModifiers(bool isMacOS) => isMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
#endif
}
