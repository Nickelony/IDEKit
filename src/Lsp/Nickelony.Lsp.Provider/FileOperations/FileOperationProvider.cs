using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Asks the server for the edit that goes with a file operation and tells it that the operation ran.</summary>
/// <param name="context">The client, options and logger the provider shares.</param>
/// <param name="requestRunner">The runner that sends each request under the timeout and restart policy.</param>
/// <param name="lifecycle">The coordinator that records a connection that failed while a notification went out.</param>
/// <remarks>
/// <para>
/// A server states by filter which files of each operation it wants to hear about. The provider selects those files,
/// sends nothing when none is left, and sends the selected ones as the operation's request or notification.
/// A provider whose server is not ready sends nothing and starts nothing: a server that starts later learns
/// of the files by scanning them.
/// </para>
/// <para>
/// The edit of a <c>will</c> request is parsed as every other workspace edit is, so an edit that contains a file
/// operation of its own is dropped whole unless the host applies resource operations, and so is an edit with a document
/// the provider cannot map.
/// </para>
/// </remarks>
internal sealed class FileOperationProvider(ProviderContext context, RequestRunner requestRunner, ProviderLifecycleCoordinator lifecycle)
{
	/// <summary>Asks the server which edit to apply before an operation runs.</summary>
	/// <param name="kind">The operation the host is about to perform.</param>
	/// <param name="files">The files or folders the operation affects.</param>
	/// <param name="cancellationToken">A token that can cancel the wait for the server.</param>
	/// <returns>
	/// The edit, or <see langword="null"/> when the server asked for none, no filter selects a file, or the server
	/// is not ready.
	/// </returns>
	/// <exception cref="ArgumentException">A file is <see langword="null"/>, or a rename names no new URI.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined operation.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
	internal async Task<WorkspaceEdit?> GetWillRunEditsAsync(
		FileOperationKind kind,
		IReadOnlyList<FileOperationDescriptor> files,
		CancellationToken cancellationToken
	)
	{
		Validate(kind, files);
		cancellationToken.ThrowIfCancellationRequested();

		if (context.Disposal.IsDisposed || context.Client is not { IsReady: true } client)
			return null;

		IReadOnlyList<FileOperationDescriptor> selected = Select(client, kind, isWill: true, files);

		if (selected.Count == 0)
			return null;

		ServerRequest<WorkspaceEditPayload?> request = kind switch
		{
			FileOperationKind.Create => ServerRequest.Create(
				LspMethodNames.WillCreateFiles,
				new CreateFilesParams([.. selected.Select(static file => new FileCreatePayload(file.DocumentUri.ToString()))]),
				LanguageServerClientExtensions.RequestWillCreateFilesAsync
			),

			FileOperationKind.Rename => ServerRequest.Create(
				LspMethodNames.WillRenameFiles,
				new RenameFilesParams(
					[.. selected.Select(static file => new FileRenamePayload(file.DocumentUri.ToString(), NewDocumentUriOf(file)))]
				),
				LanguageServerClientExtensions.RequestWillRenameFilesAsync
			),

			_ => ServerRequest.Create(
				LspMethodNames.WillDeleteFiles,
				new DeleteFilesParams([.. selected.Select(static file => new FileDeletePayload(file.DocumentUri.ToString()))]),
				LanguageServerClientExtensions.RequestWillDeleteFilesAsync
			),
		};

		WorkspaceEditPayload? response = await requestRunner.SendAsync(request, fallbackValue: null, cancellationToken).ConfigureAwait(false);

		if (response is not { } payload)
			return null;

		return WorkspaceEditParser.Parse(
			response: payload,
			identityPolicy: context.Options.IdentityPolicy,
			logger: context.Logger,
			hostVersionOf: context.Documents.GetHostVersion,
			isTracked: context.Documents.IsTracked,
			authority: context.Options.FileUriAuthority,
			maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters,
			positions: context.PositionMapper,
			allowsResourceOperations: context.Options.ApplyResourceOperations
		);
	}

	/// <summary>Tells the server that an operation ran.</summary>
	/// <param name="kind">The operation the host performed.</param>
	/// <param name="files">The files or folders the operation affected.</param>
	/// <param name="cancellationToken">A token that can cancel waiting for local dispatch.</param>
	/// <returns>A task that completes once the notification went out or was skipped.</returns>
	/// <exception cref="ArgumentException">A file is <see langword="null"/>, or a rename names no new URI.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined operation.</exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the dispatch.
	/// </exception>
	internal async Task SendDidRunAsync(FileOperationKind kind, IReadOnlyList<FileOperationDescriptor> files, CancellationToken cancellationToken)
	{
		Validate(kind, files);
		cancellationToken.ThrowIfCancellationRequested();

		if (context.Disposal.IsDisposed || context.Client is not { IsReady: true } client)
			return;

		IReadOnlyList<FileOperationDescriptor> selected = Select(client, kind, isWill: false, files);

		if (selected.Count == 0)
			return;

		(string method, object parameters) = kind switch
		{
			FileOperationKind.Create => (
				LspMethodNames.DidCreateFiles,
				(object)new CreateFilesParams([.. selected.Select(static file => new FileCreatePayload(file.DocumentUri.ToString()))])
			),

			FileOperationKind.Rename => (
				LspMethodNames.DidRenameFiles,
				new RenameFilesParams([.. selected.Select(static file => new FileRenamePayload(file.DocumentUri.ToString(), NewDocumentUriOf(file)))])
			),

			_ => (
				LspMethodNames.DidDeleteFiles,
				new DeleteFilesParams([.. selected.Select(static file => new FileDeletePayload(file.DocumentUri.ToString()))])
			),
		};

		try
		{
			await client.SendNotificationAsync(method, parameters, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or LanguageServerConnectionUnavailableException)
		{
			// The operation already happened; the restart of the server scans the files again, so a lost notification needs no retry.
			if (!context.Disposal.IsDisposed)
				lifecycle.MarkConnectionUnavailable();
		}
	}

	private IReadOnlyList<FileOperationDescriptor> Select(
		ILanguageServerClient client,
		FileOperationKind kind,
		bool isWill,
		IReadOnlyList<FileOperationDescriptor> files
	)
	{
		NegotiatedFileOperationCapabilities negotiated = client.NegotiatedCapabilities.FileOperations;

		IReadOnlyList<FileOperationFilterPayload> filters = (kind, isWill) switch
		{
			(FileOperationKind.Create, true) => negotiated.WillCreate,
			(FileOperationKind.Create, false) => negotiated.DidCreate,
			(FileOperationKind.Rename, true) => negotiated.WillRename,
			(FileOperationKind.Rename, false) => negotiated.DidRename,
			(_, true) => negotiated.WillDelete,
			_ => negotiated.DidDelete,
		};

		return FileOperationFilterMatcher.Select(
			filters,
			files,
			identityPolicy: context.Options.IdentityPolicy,
			workspaceRootFolderPaths: client.WorkspaceFolders.RootFolderPaths
		);
	}

	private static string NewDocumentUriOf(FileOperationDescriptor file) =>
		file.NewDocumentUri?.ToString() ?? throw new InvalidOperationException("A rename names the new URI of each file, which the validation checked.");

	private static void Validate(FileOperationKind kind, IReadOnlyList<FileOperationDescriptor> files)
	{
		if (!Enum.IsDefined(kind))
			throw new ArgumentOutOfRangeException(nameof(kind), kind, "The file operation must be a defined value.");

		foreach (FileOperationDescriptor? file in files)
		{
			if (file is null)
				throw new ArgumentException("A file operation lists no file as null.", nameof(files));

			if (kind == FileOperationKind.Rename && file.NewDocumentUri is null)
				throw new ArgumentException("A rename names the new URI of each file.", nameof(files));
		}
	}
}
