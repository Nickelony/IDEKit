using Microsoft.Win32.SafeHandles;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Nickelony.Toolkit.UserPipes;

/// <summary>Derives the per-user pipe of an application name and opens the server and client ends of it.</summary>
/// <remarks>
/// <para>
/// The server end admits the current user. On Windows it admits the user of the process
/// token and denies network logons, because <see cref="PipeOptions.CurrentUserOnly"/> leaves the pipe open
/// to a network logon of the same account. Elsewhere the pipe is a Unix socket, and the runtime closes each connection
/// whose peer is another user. The name holds a tag of the current user, so users of one machine never share a pipe.
/// On Windows an elevated process owns the pipe as the Administrators group, which is the default owner of its token.
/// The client end refuses a pipe whose owner differs from its own default owner, so an elevated and an unelevated
/// process of one user do not reach each other.
/// </para>
/// <para>
/// On Windows a pipe that a process of low integrity creates carries the low label, and a pipe that a process of medium integrity or above
/// creates carries none, which reads as the medium level. The default access check denies a process of a lower level the write access
/// to a pipe of the medium level, so a process of low integrity cannot open the server end to write. The client end must still know whom
/// it talks to: <see cref="VerifyServer"/> refuses a connected server whose label is below the medium level and below the client's own,
/// because a process of low integrity can serve a pipe name that nobody serves, and its owner is the same user. The server end leaves the
/// default label, since a label that is set explicitly would add nothing for a creator of medium integrity.
/// </para>
/// </remarks>
public static class UserPipeOperations
{
	private const int NameCharacterBound = 24;
	private const int InstanceBound = 8;

	/// <summary>
	/// The longest name or prefix, which keeps the socket path of the pipe under the limit of macOS,
	/// where the temporary folder is long.
	/// </summary>
	public static int MaxNameCharacters => NameCharacterBound;

	/// <summary>The most server instances of one pipe that exist at once.</summary>
	public static int MaxInstances => InstanceBound;

	/// <summary>
	/// Checks that a name is short and holds letters, digits, dots, hyphens and underscores, so it is safe as a pipe
	/// name on every platform.
	/// </summary>
	/// <param name="name">The name to check.</param>
	/// <param name="parameterName">The name of the parameter that the exception reports.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="name"/> breaks one of these rules:
	/// <list type="bullet">
	/// <item><description>It is <see langword="null"/> or empty.</description></item>
	/// <item><description>It is longer than <see cref="MaxNameCharacters"/> characters.</description></item>
	/// <item>
	/// <description>
	/// It holds a character other than an ASCII letter, a digit, <c>.</c>, <c>-</c> or <c>_</c>.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	public static void ValidateName(string name, string parameterName)
	{
		ArgumentNullException.ThrowIfNull(parameterName);
		ArgumentException.ThrowIfNullOrEmpty(name, parameterName);

		if (name.Length > MaxNameCharacters || !name.All(IsNameCharacter))
		{
			throw new ArgumentException(
				$"The name '{name}' must have at most {MaxNameCharacters} characters, each a letter, a digit, '.', '-' or '_'.",
				parameterName
			);
		}
	}

	/// <summary>Derives the pipe name of an application name, which holds a tag of the current user.</summary>
	/// <param name="prefix">
	/// What the pipe is for, so two features of one application never share a pipe; it follows the rules
	/// of <see cref="ValidateName"/>.
	/// </param>
	/// <param name="name">The application name, which follows the rules of <see cref="ValidateName"/>.</param>
	/// <returns>The same pipe name for the same prefix, name and user.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="prefix"/> or <paramref name="name"/> breaks the rules of <see cref="ValidateName"/>.
	/// </exception>
	public static string PipeName(string prefix, string name)
	{
		ArgumentNullException.ThrowIfNull(prefix);
		ArgumentNullException.ThrowIfNull(name);

		ValidateName(prefix, nameof(prefix));
		ValidateName(name, nameof(name));

		return $"{prefix}.{name}.{UserTag()}";
	}

	/// <summary>Creates one server instance of the pipe.</summary>
	/// <param name="pipeName">The name from <see cref="PipeName"/>.</param>
	/// <param name="isFirstInstance">
	/// Whether the instance must be the first of its pipe. On Windows the creation then fails while any process serves
	/// the name.
	/// </param>
	/// <returns>The server end, which admits the current user alone.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pipeName"/> is <see langword="null"/>.</exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The pipe exists and is not open to the current user, or, for a first instance on Windows, exists at all.
	/// </exception>
	public static NamedPipeServerStream CreateServer(string pipeName, bool isFirstInstance)
	{
		ArgumentNullException.ThrowIfNull(pipeName);

		PipeOptions options = PipeOptions.Asynchronous;

		if (OperatingSystem.IsWindows())
			return CreateWindowsServer(pipeName, isFirstInstance ? options | PipeOptions.FirstPipeInstance : options);

		return new NamedPipeServerStream(
			pipeName,
			direction: PipeDirection.InOut,
			maxNumberOfServerInstances: MaxInstances,
			transmissionMode: PipeTransmissionMode.Byte,
			options: options | PipeOptions.CurrentUserOnly
		);
	}

	/// <summary>Creates the client end of the pipe, which refuses a server that another user owns.</summary>
	/// <param name="pipeName">The name from <see cref="PipeName"/>.</param>
	/// <returns>The client end, not yet connected.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pipeName"/> is <see langword="null"/>.</exception>
	public static NamedPipeClientStream CreateClient(string pipeName)
	{
		ArgumentNullException.ThrowIfNull(pipeName);

		return new NamedPipeClientStream(
			serverName: ".",
			pipeName,
			direction: PipeDirection.InOut,
			options: PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly
		);
	}

	/// <summary>Checks that the server a client end connected to is no process of a lower integrity than the client trusts.</summary>
	/// <param name="client">The client end of <see cref="CreateClient"/>, after it connected.</param>
	/// <exception cref="ArgumentNullException"><paramref name="client"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException"><paramref name="client"/> is not connected.</exception>
	/// <exception cref="UnauthorizedAccessException">
	/// On Windows, the label of the pipe is below the medium integrity level and below the integrity level of the client's process, or the
	/// label cannot be read, for example because the server has already disconnected the pipe.
	/// </exception>
	/// <remarks>
	/// A client calls it after every connect and talks to the server only when it returns. A check that cannot tell whom the client talks
	/// to refuses the server, so a caller handles the one exception for a refused and for an unverifiable server alike. The exception of an
	/// unverifiable server carries the failed read as its <see cref="Exception.InnerException"/>, and the one of a refused server carries
	/// none. Elsewhere it does nothing, because the runtime closes the connection to a peer of another user.
	/// </remarks>
	public static void VerifyServer(NamedPipeClientStream client)
	{
		ArgumentNullException.ThrowIfNull(client);

		if (!client.IsConnected)
			throw new InvalidOperationException("The client end is not connected.");

		if (!OperatingSystem.IsWindows())
			return;

		// The handle stays valid for the whole check, even when another thread disposes the client meanwhile.
		SafePipeHandle handle = client.SafePipeHandle;
		bool isReferenced = false;

		try
		{
			handle.DangerousAddRef(ref isReferenced);
			VerifyWindowsServer(handle.DangerousGetHandle());
		}
		finally
		{
			if (isReferenced)
				handle.DangerousRelease();
		}
	}

	/// <summary>
	/// Determines whether a server already listens on the pipe, by connecting to it and closing the connection at once.
	/// </summary>
	/// <param name="pipeName">The name from <see cref="PipeName"/>.</param>
	/// <returns>
	/// <see langword="true"/> when a server accepted the connection or the pipe belongs
	/// to another user; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="pipeName"/> is <see langword="null"/>.</exception>
	public static bool IsServed(string pipeName)
	{
		ArgumentNullException.ThrowIfNull(pipeName);

		using NamedPipeClientStream probe = CreateClient(pipeName);

		try
		{
			probe.Connect(0);
			return true;
		}
		catch (TimeoutException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return true;
		}
	}

	[SupportedOSPlatform("windows")]
	private static void VerifyWindowsServer(IntPtr pipeHandle)
	{
		int serverLevel;
		int clientLevel;

		try
		{
			(serverLevel, _) = PipeIntegrityReader.ReadLabel(pipeHandle);
			clientLevel = PipeIntegrityReader.OfCurrentProcess();
		}
		catch (InvalidOperationException exception)
		{
			// A server that cannot be told apart is not trusted, and the callers already handle a refused one.
			throw new UnauthorizedAccessException("The integrity of the pipe server cannot be verified.", exception);
		}

		if (!PipeIntegrityReader.Accepts(serverLevel, clientLevel))
			throw new UnauthorizedAccessException("The pipe is served by a process of lower integrity than this one trusts.");
	}

	[SupportedOSPlatform("windows")]
	private static NamedPipeServerStream CreateWindowsServer(string pipeName, PipeOptions options)
	{
		var security = new PipeSecurity();

		using (var identity = WindowsIdentity.GetCurrent())
		{
			// The rule names the user and not the default owner of the token, because an elevated token owns what it creates as the
			// Administrators group, and a rule for that group would admit every administrator. The owner is still the default owner, because
			// the client end compares the owner of the pipe with its own default owner.
			SecurityIdentifier user = identity.User!;
			SecurityIdentifier owner = identity.Owner!;

			security.AddAccessRule(
				new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny)
			);

			security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));

			security.SetOwner(owner);
		}

		return NamedPipeServerStreamAcl.Create(
			pipeName,
			direction: PipeDirection.InOut,
			maxNumberOfServerInstances: MaxInstances,
			transmissionMode: PipeTransmissionMode.Byte,
			options,
			inBufferSize: 0,
			outBufferSize: 0,
			pipeSecurity: security
		);
	}

	private static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_';

	private static string UserTag()
	{
		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{Environment.UserDomainName}\\{Environment.UserName}"));
		return Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
	}
}
