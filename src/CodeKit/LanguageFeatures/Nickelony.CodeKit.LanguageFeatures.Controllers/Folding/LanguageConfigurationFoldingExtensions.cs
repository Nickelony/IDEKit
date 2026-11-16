using Nickelony.CodeKit.Editor.Languages;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Folding;

/// <summary>Creates the folding options of a language from its language configuration.</summary>
public static class LanguageConfigurationFoldingExtensions
{
	/// <summary>
	/// Creates the options that fold a text of the language by its markers, its brackets and its indentation.
	/// </summary>
	/// <param name="configuration">The language configuration.</param>
	/// <param name="tabSize">The width of a tab in columns, which the indentation of a line counts.</param>
	/// <returns>
	/// Options with the region markers of the <c>folding.markers</c>, the bracket pairs of <c>brackets</c>,
	/// and the comment syntax of the configuration; the indentation fold keeps the blank lines at a block's end
	/// when it declares <c>offSide</c>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="configuration"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="tabSize"/> is less than <c>1</c>.</exception>
	public static StructuralFoldingOptions CreateFoldingOptions(this LanguageConfiguration configuration, int tabSize = 4)
	{
		ArgumentNullException.ThrowIfNull(configuration);

		return new StructuralFoldingOptions
		{
			BracketPairs = configuration.Brackets,
			Comments = configuration.Comments,
			MarkerStart = configuration.Folding?.MarkerStart,
			MarkerEnd = configuration.Folding?.MarkerEnd,
			IncludeTrailingBlankLines = configuration.Folding?.OffSide ?? false,
			TabSize = tabSize,
		};
	}
}
