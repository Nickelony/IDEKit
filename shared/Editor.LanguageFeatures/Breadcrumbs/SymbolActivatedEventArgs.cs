using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

#if AVALONIA

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif

/// <summary>Carries the symbol that a user activated in the list of a breadcrumb segment.</summary>
/// <param name="symbol">The activated symbol.</param>
/// <exception cref="ArgumentNullException"><paramref name="symbol"/> is <see langword="null"/>.</exception>
public sealed class SymbolActivatedEventArgs(DocumentSymbol symbol) : EventArgs
{
	/// <summary>The activated symbol.</summary>
	public DocumentSymbol Symbol { get; } = symbol ?? throw new ArgumentNullException(nameof(symbol));
}
