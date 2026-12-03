using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;

#if AVALONIA

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

#endif

/// <summary>Carries the header whose row a user activated.</summary>
/// <param name="header">The header of the activated row.</param>
/// <exception cref="ArgumentNullException"><paramref name="header"/> is <see langword="null"/>.</exception>
public sealed class HeaderActivatedEventArgs(StickyScrollHeader header) : EventArgs
{
	/// <summary>The header of the activated row.</summary>
	public StickyScrollHeader Header { get; } = header ?? throw new ArgumentNullException(nameof(header));
}
