namespace Nickelony.Lsp.Provider;

/// <summary>Names the host application to the language server it starts.</summary>
/// <remarks>
/// A server may log the name or tune a workaround to the application, so a host names itself as its users know it.
/// </remarks>
public sealed record ClientInfo
{
	/// <summary>
	/// Creates the client information of the host application, with its name and an optional version, which <see langword="null"/> leaves unsent.
	/// </summary>
	/// <param name="name">The name of the host application.</param>
	/// <param name="version">The version of the host application, or <see langword="null"/> to send none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or whitespace-only.</exception>
	public ClientInfo(string name, string? version = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		Name = name;
		Version = version;
	}

	/// <summary>The name of the host application.</summary>
	public string Name { get; }

	/// <summary>The version of the host application, or <see langword="null"/> when the host states none.</summary>
	public string? Version { get; }
}
