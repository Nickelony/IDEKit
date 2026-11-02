namespace Nickelony.Lsp.Client;

/// <summary>Chooses what a file URI with a remote authority (<c>file://server/share/a.lua</c>) becomes.</summary>
/// <remarks>
/// A file URI with an empty or <c>localhost</c> authority is local under either value. The conversion names a server only by the authority of
/// the URI, so a host that confines a language server to its workspace chooses <see cref="LocalOnly"/>: a UNC path can make Windows
/// authenticate to the machine the server named.
/// </remarks>
public enum FileUriAuthorityPolicy
{
	/// <summary>The authority becomes the UNC path <c>\\server\share\a.lua</c> on Windows, and the URI is rejected on other platforms.</summary>
	AllowRemote = 0,

	/// <summary>The URI is rejected on every platform, so no path on another machine reaches the host.</summary>
	LocalOnly,
}
