using Nickelony.CodeKit.LanguageFeatures.Navigation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;

/// <summary>Reports what <see cref="CodeEditorDefinitionExtensions.GoToImplementationAsync"/> found and whether it navigated.</summary>
/// <remarks>
/// A host shows the list itself when <see cref="Navigated"/> is <see langword="false"/> and <see cref="Locations"/> is not empty:
/// the provider answered several locations, or the one location could not be navigated to, for example because
/// the text of the editor changed or the cross-file callback is missing or answered <see langword="false"/>.
/// </remarks>
public sealed class ImplementationNavigationResult
{
	/// <param name="locations">The applicable implementation locations.</param>
	/// <param name="navigated">Whether the editor navigated to the only location.</param>
	internal ImplementationNavigationResult(IReadOnlyList<DefinitionLocation> locations, bool navigated)
	{
		Locations = locations;
		Navigated = navigated;
	}

	/// <summary>
	/// The applicable implementation locations in the order of the provider, which is empty when the provider answered none or the
	/// editor has no document. A location whose in-document position the text cannot hold is left out.
	/// </summary>
	public IReadOnlyList<DefinitionLocation> Locations { get; }

	/// <summary>
	/// Whether the editor navigated to the location: <see langword="true"/> only when there is exactly one location and the navigation
	/// succeeded, whether it moved the caret or opened another document through the callback.
	/// </summary>
	public bool Navigated { get; }
}
