using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
#if AVALONIAEDIT
using AvaloniaEdit.Editing;
#else
using ICSharpCode.AvalonEdit.Editing;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;

#endif

/// <summary>Groups the menu presentation inputs of a <see cref="CodeActionPresenter"/>.</summary>
/// <remarks>
/// Grouping the theme and the options gives the presenter's constructor one presentation argument
/// instead of a growing run of adjacent ones. Each member rejects <see langword="null"/>, the theme validates its own brushes when it is assigned,
/// and the options validate themselves, so a presentation that exists is valid.
/// </remarks>
public sealed record CodeActionPresentationOptions
{
	private readonly CodeActionMenuTheme _menuTheme = CodeActionMenuTheme.Default;
	private readonly CodeActionMenuOptions _menuOptions = CodeActionMenuOptions.Default;

	/// <summary>The presentation with the default menu theme and menu options.</summary>
	public static CodeActionPresentationOptions Default { get; } = new();

	/// <summary>The theme applied to created action menus; defaults to <see cref="CodeActionMenuTheme.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public CodeActionMenuTheme MenuTheme
	{
		get => _menuTheme;
		init => _menuTheme = value ?? throw new ArgumentNullException(nameof(MenuTheme));
	}

	/// <summary>The menu presentation options; defaults to <see cref="CodeActionMenuOptions.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public CodeActionMenuOptions MenuOptions
	{
		get => _menuOptions;
		init => _menuOptions = value ?? throw new ArgumentNullException(nameof(MenuOptions));
	}

	/// <summary>Creates the menu the presenter shows for a text area, or <see langword="null"/> for the themed <c>ContextMenu</c> menu.</summary>
	/// <remarks>
	/// The presenter calls the factory once, from its constructor, and disposes the menu it returns. A replacement menu
	/// owns its chrome, so <see cref="MenuTheme"/>, <see cref="CodeActionMenuHooks"/>, <see cref="CodeActionPresenter.MenuTheme"/> and the height
	/// of <see cref="MenuOptions"/> do not reach it, while the anchor offsets of <see cref="MenuOptions"/> still position the anchor it receives.
	/// </remarks>
	public Func<TextArea, ICodeActionMenu>? MenuFactory { get; init; }
}
