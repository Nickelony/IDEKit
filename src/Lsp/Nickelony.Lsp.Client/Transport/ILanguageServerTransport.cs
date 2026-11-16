namespace Nickelony.Lsp.Client;

/// <summary>Opens the connection a client uses to exchange protocol messages with a language server.</summary>
/// <remarks>
/// <para>
/// <see cref="StdioLanguageServerTransport"/> launches a server executable and speaks
/// the protocol over its standard streams. A custom transport connects over another channel, such as a socket
/// or an in-memory channel. The client passes it only a <see cref="LanguageServerConnectRequest"/>, so the transport
/// holds its own settings.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The transport owns each resource it creates until it returns the connection. When <see cref="ConnectAsync"/> throws
/// or is canceled, it must release them. After it returns, the client owns the connection and disposes
/// it during teardown.
/// </description>
/// </item>
/// <item>
/// <description>
/// A failed attempt becomes the <c>Exception</c>
/// of the <c>LanguageServerStartupResult</c> that <c>ILanguageServerClient.EnsureStartedAsync</c> returns to the caller
/// whose attempt it was. The startup-failure log names the transport through its <see cref="object.ToString"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Implementations may run on a background thread during startup and must be thread-safe when one instance serves
/// several clients.
/// </description>
/// </item>
/// </list>
/// </remarks>
public interface ILanguageServerTransport
{
	/// <summary>Opens a new connection to the language server.</summary>
	/// <param name="request">What the client supplies for this connection.</param>
	/// <param name="cancellationToken">
	/// A token that can cancel the connection attempt. A canceled attempt must release everything it already created.
	/// </param>
	/// <returns>The open connection to the language server.</returns>
	Task<ILanguageServerConnection> ConnectAsync(LanguageServerConnectRequest request, CancellationToken cancellationToken);
}
