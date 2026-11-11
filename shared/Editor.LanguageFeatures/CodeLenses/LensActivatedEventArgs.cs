using Nickelony.CodeKit.LanguageFeatures.CodeLenses;

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

#endif

/// <summary>Carries the lens that the user pressed.</summary>
public sealed class LensActivatedEventArgs : EventArgs
{
	/// <param name="lens">The lens that the user pressed.</param>
	/// <exception cref="ArgumentNullException"><paramref name="lens"/> is <see langword="null"/>.</exception>
	public LensActivatedEventArgs(CodeLens lens)
	{
		ArgumentNullException.ThrowIfNull(lens);
		Lens = lens;
	}

	/// <summary>The lens that the user pressed, which carries a command.</summary>
	public CodeLens Lens { get; }
}
