#if AVALONIA
using IconImage = Avalonia.Media.IImage;

namespace Nickelony.Toolkit.QuickPick.Avalonia;

#else
using IconImage = System.Windows.Media.ImageSource;

namespace Nickelony.Toolkit.QuickPick.Wpf;

#endif // AVALONIA

/// <summary>
/// Groups the optional host callbacks that a <see cref="QuickPickPresenter"/> calls while it draws a row.
/// </summary>
/// <remarks>
/// The hooks carry toolkit values, so they belong to the binding and not to the neutral controller.
/// A hook that throws is contained: the presenter reports the exception through <see cref="ReportFault"/> and draws
/// the row as if the hook returned <see langword="null"/>.
/// </remarks>
public sealed class QuickPickPresenterHooks
{
	/// <summary>
	/// Maps the icon key of an item to the image drawn before its label, or <see langword="null"/> for an item
	/// without an icon.
	/// </summary>
	/// <remarks>
	/// A <see cref="QuickPickRowModel"/> calls it the first time a template
	/// reads its <see cref="QuickPickRowModel.Icon"/>, for a row that has an icon key, and the default template
	/// reserves no space for a <see langword="null"/> result. The hook runs on the UI thread of the host element,
	/// for each row that the list realizes, so it may touch the UI and returns a cached image rather than loading one.
	/// </remarks>
	public Func<string, IconImage?>? ResolveIcon { get; init; }

	/// <summary>Receives the exception that a hook threw, or <see langword="null"/> to drop it.</summary>
	/// <remarks>
	/// It runs on the thread that ran the hook, and an exception it throws itself is dropped.
	/// </remarks>
	public Action<Exception>? ReportFault { get; init; }
}
