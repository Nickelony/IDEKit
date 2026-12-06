namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Chooses what a file URI with a remote authority (<c>file://server/share/a.lua</c>) becomes.</summary>
/// <remarks>
/// A file URI with an empty or <c>localhost</c> authority is local under either value. The conversion names a server
/// only by the authority of the URI, and a UNC path can make Windows authenticate to the machine the server named,
/// so <see cref="LocalOnly"/> is the zero value and the default wherever a policy is optional. A host that works
/// on a network share chooses <see cref="AllowRemote"/>.
/// The set is closed because a file URI with a remote authority is either refused or converted.
/// </remarks>
public enum FileUriAuthorityPolicy
{
	/// <summary>The URI is rejected on every platform, so no path on another machine reaches the host.</summary>
	LocalOnly = 0,

	/// <summary>
	/// The authority becomes the UNC path <c>\\server\share\a.lua</c> on Windows, and the URI is rejected
	/// on other platforms.
	/// </summary>
	AllowRemote,
}
