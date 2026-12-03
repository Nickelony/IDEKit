using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;

/// <summary>Identifies the host action a resolved definition navigation requires.</summary>
/// <remarks>
/// A target is produced by <see cref="DefinitionResolver"/>
/// and names the host action: move to <see cref="NavigationStart"/> in the resolved document, or open the other
/// document named by <see cref="Location"/>. <see cref="NavigationStart"/> is validated against the resolved document,
/// so a host need not re-check it; the only tolerance is a column past the end of its line, which the host clamps when
/// applying the position.
/// </remarks>
internal sealed record DefinitionNavigationTarget
{
	/// <param name="location">The resolved definition location.</param>
	/// <param name="navigationStart">
	/// The validated zero-based position to navigate to inside the requested document,
	/// or <see langword="null"/> when the location names another document.
	/// </param>
	internal DefinitionNavigationTarget(DefinitionLocation location, TextPosition? navigationStart = null)
	{
		Location = location;
		NavigationStart = navigationStart;
	}

	/// <summary>The resolved definition location.</summary>
	internal DefinitionLocation Location { get; }

	/// <summary>
	/// The validated zero-based position to navigate to inside the requested document,
	/// or <see langword="null"/> when the definition is located in another document.
	/// </summary>
	internal TextPosition? NavigationStart { get; }
}
