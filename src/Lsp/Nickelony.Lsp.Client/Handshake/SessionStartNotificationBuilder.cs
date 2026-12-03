using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Builds the payloads of the notifications that the host's factory supplies for one session start.</summary>
internal sealed class SessionStartNotificationBuilder
{
	private readonly WorkspaceRoots _roots;
	private readonly Func<IReadOnlyList<string>, CancellationToken, IReadOnlyList<SessionStartNotification>> _sessionStartNotificationsFactory;
	private readonly ILogger _logger;

	/// <param name="roots">The workspace roots that the factory receives.</param>
	/// <param name="sessionStartNotificationsFactory">Supplies the host's notifications for the roots.</param>
	/// <param name="logger">The logger for a factory that fails.</param>
	internal SessionStartNotificationBuilder(
		WorkspaceRoots roots,
		Func<IReadOnlyList<string>, CancellationToken, IReadOnlyList<SessionStartNotification>> sessionStartNotificationsFactory,
		ILogger logger
	)
	{
		_roots = roots;
		_sessionStartNotificationsFactory = sessionStartNotificationsFactory;
		_logger = logger;
	}

	/// <summary>Builds the notifications of one session start, containing a fault of the host's factory.</summary>
	/// <param name="cancellationToken">A token that can cancel the build; the factory receives it.</param>
	/// <returns>
	/// The method and serialized parameters of each notification in the host's order; empty when the factory throws
	/// or a payload does not serialize.
	/// </returns>
	/// <remarks>
	/// The parameters are serialized with the protocol serializer options, which apply the lower-camel naming policy,
	/// as the initialization options are. Serializing here, before anything is sent, keeps a payload
	/// that cannot be serialized from failing the start. A cancellation that the token requested is not a fault,
	/// so it propagates.
	/// </remarks>
	internal IReadOnlyList<(string Method, JsonNode? Parameters)> Build(CancellationToken cancellationToken)
	{
		try
		{
			IReadOnlyList<SessionStartNotification>? notifications = _sessionStartNotificationsFactory(_roots.Paths, cancellationToken);

			if (notifications is null || notifications.Count == 0)
				return [];

			var built = new List<(string Method, JsonNode? Parameters)>(notifications.Count);

			for (int i = 0; i < notifications.Count; i++)
			{
				if (notifications[i] is not { } notification)
					continue;

				JsonNode? parameters = notification.Parameters is null
					? null
					: JsonSerializer.SerializeToNode(notification.Parameters, LspSerialization.ForPayloads());

				built.Add((notification.Method, parameters));
			}

			return built;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			_logger.LogWarning(
				exception,
				"The session-start notifications factory failed for workspace '{Workspace}'; the session starts without its notifications.",
				_roots.WorkspaceRootFolderPathsDisplayText
			);

			return [];
		}
	}
}
