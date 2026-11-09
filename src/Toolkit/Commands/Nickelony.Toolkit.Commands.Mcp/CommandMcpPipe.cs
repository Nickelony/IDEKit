using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace Nickelony.Toolkit.Commands.Mcp;

/// <summary>Derives the per-user pipe of an application name and opens the server and client ends of it.</summary>
/// <remarks>
/// The server end admits the current user, and on Windows the Administrators group when the process is elevated. On Windows the pipe allows the owner
/// of the process token and denies network logons, because <see cref="PipeOptions.CurrentUserOnly"/> leaves the pipe open to a network logon
/// of the same account. Elsewhere the pipe is a Unix socket, and the runtime closes each connection whose peer is another user.
/// </remarks>
internal static class CommandMcpPipe
{
	/// <summary>The longest name, which keeps the socket path of the pipe under the limit of macOS, where the temporary folder is long.</summary>
	internal const int MaxNameLength = 24;

	/// <summary>The most agents connected at once, which is also the most pipe instances, because the listening one becomes an agent's.</summary>
	internal const int MaxInstances = 8;

	private const string PipePrefix = "nmcp";

	/// <summary>
	/// Checks that a name is short and holds letters, digits, dots, hyphens and underscores, so it is safe as a pipe name on every platform.
	/// </summary>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, too long or holds another character.</exception>
	internal static void ValidateName(string name, string parameterName)
	{
		ArgumentException.ThrowIfNullOrEmpty(name, parameterName);

		if (name.Length > MaxNameLength || !name.All(IsNameCharacter))
		{
			throw new ArgumentException(
				$"The name '{name}' must have at most {MaxNameLength} characters, each a letter, a digit, '.', '-' or '_'.",
				parameterName
			);
		}
	}

	/// <summary>The pipe name of an application name, which holds a tag of the current user so users of one machine never share a pipe.</summary>
	internal static string PipeName(string name) => $"{PipePrefix}.{name}.{UserTag()}";

	/// <summary>Creates one server instance of the pipe.</summary>
	/// <param name="pipeName">The name from <see cref="PipeName"/>.</param>
	/// <param name="isFirstInstance">
	/// Whether the instance must be the first of its pipe. On Windows the creation then fails while any process serves the name.
	/// </param>
	/// <exception cref="UnauthorizedAccessException">
	/// The pipe exists and is not open to the current user, or, for a first instance, exists at all.
	/// </exception>
	internal static NamedPipeServerStream CreateServer(string pipeName, bool isFirstInstance)
	{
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
	internal static NamedPipeClientStream CreateClient(string pipeName) =>
		new(serverName: ".", pipeName, direction: PipeDirection.InOut, options: PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

	/// <summary>Determines whether a server already listens on the pipe, by connecting to it and closing the connection at once.</summary>
	/// <returns>
	/// <see langword="true"/> when a server accepted the connection or the pipe belongs to another user; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsServed(string pipeName)
	{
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
	private static NamedPipeServerStream CreateWindowsServer(string pipeName, PipeOptions options)
	{
		var security = new PipeSecurity();

		using (var identity = WindowsIdentity.GetCurrent())
		{
			SecurityIdentifier owner = identity.Owner!;

			security.AddAccessRule(
				new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny)
			);

			security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));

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
