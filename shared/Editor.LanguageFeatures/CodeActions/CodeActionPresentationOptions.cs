using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIA
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif // AVALONIA

/// <summary>Groups the menu presentation inputs of a <see cref="CodeActionPresenter"/>.</summary>
/// <remarks>
/// <para>
/// Grouping the options and the menu factory gives the presenter's constructor
/// one presentation argument instead of a growing run of adjacent ones. The menu options reject <see langword="null"/>
/// and validate themselves, so a presentation that exists is valid.
/// </para>
/// <para>
/// The look of the menu is a set of keys, which
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ThemingEditorKeysGuide.md">the editor and drawn-surface keys guide</see>
/// describes.
/// </para>
/// </remarks>
public sealed record CodeActionPresentationOptions
{
	private readonly CodeActionMenuOptions _menuOptions = CodeActionMenuOptions.Default;

	/// <summary>The presentation with the default menu options.</summary>
	public static CodeActionPresentationOptions Default { get; } = new();

	/// <summary>The menu presentation options; defaults to <see cref="CodeActionMenuOptions.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public CodeActionMenuOptions MenuOptions
	{
		get => _menuOptions;
		init => _menuOptions = value ?? throw new ArgumentNullException(nameof(MenuOptions));
	}

	/// <summary>
	/// Creates the menu the presenter shows for a text area, or <see langword="null"/> for the <c>ContextMenu</c> menu.
	/// </summary>
	/// <remarks>
	/// The presenter calls the factory once, from its constructor on the text area's thread, and disposes the menu it
	/// returns.
	/// A replacement menu owns its chrome, so the keys of the menu, <see cref="CodeActionMenuHooks"/> and the height
	/// of <see cref="MenuOptions"/> do not reach it, while the anchor offsets of <see cref="MenuOptions"/>
	/// still position the anchor it receives.
	/// </remarks>
	public Func<TextArea, ICodeActionMenu>? MenuFactory { get; init; }
}
