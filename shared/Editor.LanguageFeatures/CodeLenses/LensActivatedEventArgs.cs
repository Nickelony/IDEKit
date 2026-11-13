using Nickelony.CodeKit.LanguageFeatures.CodeLenses;

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;

#endif

/// <summary>Carries the lens that the user pressed.</summary>
internal sealed class LensActivatedEventArgs : EventArgs
{
	/// <param name="lens">The lens that the user pressed.</param>
	internal LensActivatedEventArgs(CodeLens lens) => Lens = lens;

	/// <summary>The lens that the user pressed, which carries a command.</summary>
	internal CodeLens Lens { get; }
}
