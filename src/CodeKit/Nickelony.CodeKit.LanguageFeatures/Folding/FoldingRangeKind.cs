namespace Nickelony.CodeKit.LanguageFeatures.Folding;

/// <summary>Classifies what a <see cref="FoldingRange"/> hides.</summary>
/// <remarks>
/// The members are the kinds that the Language Server Protocol names. The protocol bridge in <c>Nickelony.Lsp.Provider</c> reads any other kind
/// string as <see cref="None"/>.
/// </remarks>
public enum FoldingRangeKind
{
	/// <summary>The range has no kind, or a kind this enum does not name.</summary>
	None = 0,

	/// <summary>A comment.</summary>
	Comment = 1,

	/// <summary>A block of imports, usings or requires.</summary>
	Imports = 2,

	/// <summary>A region that the language marks explicitly, such as <c>#region</c> and <c>#endregion</c>.</summary>
	Region = 3,
}
