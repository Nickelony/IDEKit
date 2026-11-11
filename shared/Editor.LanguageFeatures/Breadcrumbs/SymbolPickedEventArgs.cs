using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

#endif

/// <summary>Carries the symbol that a user picked from the list of a breadcrumb segment.</summary>
/// <param name="symbol">The picked symbol.</param>
/// <exception cref="ArgumentNullException"><paramref name="symbol"/> is <see langword="null"/>.</exception>
public sealed class SymbolPickedEventArgs(DocumentSymbol symbol) : EventArgs
{
	/// <summary>The picked symbol.</summary>
	public DocumentSymbol Symbol { get; } = symbol ?? throw new ArgumentNullException(nameof(symbol));
}
