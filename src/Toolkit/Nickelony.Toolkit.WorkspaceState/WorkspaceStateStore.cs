using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Keeps the state of one workspace in named files of a state folder, and keys the documents of the workspace.
/// </summary>
/// <remarks>
/// A file is read and written whole. A typed read fails when the content does not decode
/// as the document, and an update then stops and leaves the file. With the default contract, a document that is read
/// back drops the members its type does not declare, so a host that evolves a file puts a version in the document
/// and treats a version it does not know as a failed read. Every member is safe to call from any thread.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md">workspace state guide</see>
/// describes the places of the state folder, the limits of concurrent writes and the recovery copy.
/// </remarks>
public sealed class WorkspaceStateStore
{
	private const string OverloadJustification =
		"Each overload ends in the same optional token, and the overloads differ in their required parameters, so no call binds to the other.";

	private readonly StateFileWriter _writer;

	/// <summary>Creates a store whose state folder is any folder the host names.</summary>
	/// <param name="rootFolderPath">The fully qualified root folder of the workspace.</param>
	/// <param name="stateFolderPath">
	/// The fully qualified folder that holds the state files, which a write creates when it is missing.
	/// </param>
	/// <param name="pathComparison">
	/// The policy that decides whether two paths name one document; every component of the host that compares paths
	/// shares it.
	/// </param>
	/// <param name="options">
	/// How the store marks the folder that it creates,
	/// or <see langword="null"/> to use <see cref="WorkspaceStateStoreOptions.Default"/>, which marks nothing.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="stateFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// A path is blank, relative or invalid on the current platform, or the container folder
	/// of <paramref name="options"/> neither is the state folder nor contains it.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// A path names a stream or a device on Windows, as <see cref="LocalPath.Normalize(string)"/> rejects.
	/// </exception>
	public WorkspaceStateStore(
		string rootFolderPath,
		string stateFolderPath,
		LocalPathComparisonPolicy pathComparison,
		WorkspaceStateStoreOptions? options = null
	)
		: this(
			normalizedRootFolderPath: LocalPath.Normalize(rootFolderPath),
			normalizedStateFolderPath: LocalPath.Normalize(stateFolderPath),
			pathComparison,
			primitives: AtomicFilePrimitives.Default,
			options
		) { }

	internal WorkspaceStateStore(
		string normalizedRootFolderPath,
		string normalizedStateFolderPath,
		LocalPathComparisonPolicy pathComparison,
		AtomicFilePrimitives primitives,
		WorkspaceStateStoreOptions? options = null,
		Action<string>? hideFolder = null
	)
	{
		RootFolderPath = normalizedRootFolderPath;
		StateFolderPath = normalizedStateFolderPath;
		PathComparison = pathComparison;

		_writer = new StateFileWriter(
			primitives,
			markApplier: StateFolderMarkApplier.Create(normalizedRootFolderPath, normalizedStateFolderPath, pathComparison: pathComparison, options, hideFolder)
		);
	}

	/// <summary>The normalized root folder of the workspace.</summary>
	public string RootFolderPath { get; }

	/// <summary>The normalized folder that holds the state files, which exists only after the first write.</summary>
	/// <remarks>
	/// A host that lists or watches the workspace leaves this folder out, because every save changes a file in it.
	/// </remarks>
	public string StateFolderPath { get; }

	/// <summary>The policy that decides whether two paths name one document.</summary>
	public LocalPathComparisonPolicy PathComparison { get; }

	/// <summary>
	/// Creates a store whose state folder is a folder below the root folder, as Visual Studio keeps the state
	/// of a solution in <c>.vs</c>.
	/// </summary>
	/// <param name="rootFolderPath">The fully qualified root folder of the workspace.</param>
	/// <param name="folderName">
	/// The name of the state folder, such as <c>.myapp</c>; a leading dot hides it on a Unix-like system.
	/// </param>
	/// <param name="pathComparison">The policy that decides whether two paths name one document.</param>
	/// <param name="options">
	/// How the store marks the folder that it creates,
	/// or <see langword="null"/> to use <see cref="WorkspaceStateStoreOptions.Default"/>, which marks nothing.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="folderName"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="rootFolderPath"/> is blank, relative or invalid, <paramref name="folderName"/> is not a single
	/// portable folder name, or the container folder of <paramref name="options"/> names another folder
	/// than <paramref name="folderName"/>.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// A path names a stream or a device on Windows, as <see cref="LocalPath.Normalize(string)"/> rejects.
	/// </exception>
	/// <remarks>
	/// The state travels with the workspace when a user copies or moves the folder, and it lands in version control
	/// unless the host or the user ignores the folder, which <paramref name="options"/> can do for the host.
	/// </remarks>
	public static WorkspaceStateStore CreateInWorkspace(
		string rootFolderPath,
		string folderName,
		LocalPathComparisonPolicy pathComparison,
		WorkspaceStateStoreOptions? options = null
	)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);

		StateFileNameValidation.Validate(folderName, nameof(folderName));

		string root = LocalPath.Normalize(rootFolderPath);

		return new WorkspaceStateStore(rootFolderPath: root, stateFolderPath: Path.Combine(root, folderName), pathComparison, options);
	}

	/// <summary>
	/// Creates a store whose state folder sits in the user's application data, named by a hash of the root folder,
	/// as Visual Studio Code keeps workspace state.
	/// </summary>
	/// <param name="rootFolderPath">The fully qualified root folder of the workspace.</param>
	/// <param name="userDataFolderPath">
	/// The fully qualified folder of the application that holds the state of every workspace.
	/// </param>
	/// <param name="pathComparison">The policy that decides whether two paths name one document.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="userDataFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">A path is blank, relative or invalid on the current platform.</exception>
	/// <exception cref="NotSupportedException">
	/// A path names a stream or a device on Windows, as <see cref="LocalPath.Normalize(string)"/> rejects.
	/// </exception>
	/// <remarks>
	/// The folder name is the same in every process and run, so hosts that share the folder agree on it, and the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md#choose-the-place">workspace state guide</see>
	/// gives its format. The state does not travel with the workspace, so a workspace that moves to another folder
	/// starts with none.
	/// </remarks>
	public static WorkspaceStateStore CreateInUserData(string rootFolderPath, string userDataFolderPath, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);
		ArgumentNullException.ThrowIfNull(userDataFolderPath);

		string root = LocalPath.Normalize(rootFolderPath);
		string userData = LocalPath.Normalize(userDataFolderPath);

		return new WorkspaceStateStore(root, Path.Combine(userData, WorkspaceStateHash.Compute(root, pathComparison)), pathComparison);
	}

	/// <summary>Maps the path of a document to its key.</summary>
	/// <param name="filePath">The fully qualified path of the document.</param>
	/// <param name="key">The key; empty when the method returns <see langword="false"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the path could be keyed;
	/// <see langword="false"/> when it is <see langword="null"/>, blank, relative, a stream or a device, or the root
	/// folder itself.
	/// </returns>
	/// <remarks>
	/// A document below the root folder is keyed by its path from the root, written with slashes (<c>lib/util.lua</c>),
	/// so a workspace that is copied or moved keeps its keys. A document elsewhere
	/// is keyed by its normalized full path. Compare keys with <see cref="PathComparison"/> and never with <c>==</c>,
	/// because a key keeps the casing of its path.
	/// </remarks>
	public bool TryGetKey(string? filePath, out string key)
	{
		key = string.Empty;

		return filePath is not null
			&& WorkspaceKeyConversion.TryGetKey(normalizedRootFolderPath: RootFolderPath, filePath, pathComparison: PathComparison, out key);
	}

	/// <summary>Maps a key back to the normalized path of its document.</summary>
	/// <param name="key">A key that <see cref="TryGetKey"/> made.</param>
	/// <param name="filePath">The normalized path; empty when the method returns <see langword="false"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the key maps to a path;
	/// <see langword="false"/> when it is <see langword="null"/>, blank, unnormalizable, or a relative key that leaves
	/// the root folder, as a hand-edited file may hold.
	/// </returns>
	public bool TryGetFilePath(string? key, out string filePath)
	{
		filePath = string.Empty;

		return key is not null
			&& WorkspaceKeyConversion.TryGetFilePath(normalizedRootFolderPath: RootFolderPath, key, pathComparison: PathComparison, out filePath);
	}

	/// <summary>Reads the bytes of a state file.</summary>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>
	/// The bytes of the file when it exists; a read of a missing
	/// file is <see cref="WorkspaceStateReadOutcome.Missing"/>, not a failure.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	/// <remarks>
	/// A file over 64 MiB is <see cref="WorkspaceStateReadOutcome.Failed"/> with an <see cref="IOException"/>
	/// and stays unchanged. The typed read and the update apply the same bound, because a state file is read whole.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<WorkspaceStateReadResult<ReadOnlyMemory<byte>>> ReadAsync(string fileName, CancellationToken cancellationToken = default)
	{
		StateFileNameValidation.ValidateFile(fileName, nameof(fileName));
		return (await StateFileReader.ReadAsync(FilePathOf(fileName), cancellationToken).ConfigureAwait(false)).Result;
	}

	/// <summary>Reads a state file and decodes the JSON document that it holds.</summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="typeInfo">
	/// The serialization metadata of <typeparamref name="T"/>, so the read needs no reflection.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>
	/// The document when the file exists and decodes. A file that is damaged, holds the JSON value <c>null</c>,
	/// or was written in a form this version does not decode is <see cref="WorkspaceStateReadOutcome.Undecodable"/>,
	/// and the file stays as it is. A file that could not be read is <see cref="WorkspaceStateReadOutcome.Failed"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="typeInfo"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<WorkspaceStateReadResult<T>> ReadAsync<T>(
		string fileName,
		JsonTypeInfo<T> typeInfo,
		CancellationToken cancellationToken = default
	)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(typeInfo);

		StateFileNameValidation.ValidateFile(fileName, nameof(fileName));

		StateFileReadResult read = await StateFileReader.ReadAsync(FilePathOf(fileName), cancellationToken).ConfigureAwait(false);

		return StateDocumentCodec.Decode(read.Result, typeInfo);
	}

	/// <summary>
	/// Replaces the content of a state file, and creates the file and the state folder when they are missing.
	/// </summary>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="content">The complete new content.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome of the write. A failure to create the folder or to publish, such as a read-only folder,
	/// is reported through the result and not thrown.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	/// <remarks>
	/// The write replaces the file without looking at it, including a damaged
	/// or oversized one, which is how a host resets a file. Content past the 64 MiB that
	/// <see cref="ReadAsync(string, CancellationToken)"/> accepts ends as <see cref="WorkspaceStateWriteOutcome.Failed"/>
	/// with an <see cref="IOException"/> and publishes nothing, because every later read and update would refuse the file.
	/// State that several writers share goes through
	/// <see cref="UpdateAsync{T}(string, JsonTypeInfo{T}, Func{T, T}, CancellationToken)"/>.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<WorkspaceStateWriteResult> WriteAsync(
		string fileName,
		ReadOnlyMemory<byte> content,
		CancellationToken cancellationToken = default
	)
	{
		StateFileNameValidation.ValidateFile(fileName, nameof(fileName));
		return await _writer.WriteAsync(StateFolderPath, filePath: FilePathOf(fileName), content, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Replaces a state file with the JSON form of a document.</summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="document">The document to write.</param>
	/// <param name="typeInfo">
	/// The serialization metadata of <typeparamref name="T"/>, so the write needs no reflection.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome of the write,
	/// as <see cref="WriteAsync(string, ReadOnlyMemory{byte}, CancellationToken)"/> reports it, including the size bound
	/// of the document once it is encoded.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="document"/> or <paramref name="typeInfo"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<WorkspaceStateWriteResult> WriteAsync<T>(
		string fileName,
		T document,
		JsonTypeInfo<T> typeInfo,
		CancellationToken cancellationToken = default
	)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(document);
		ArgumentNullException.ThrowIfNull(typeInfo);

		StateFileNameValidation.ValidateFile(fileName, nameof(fileName));

		return await _writer
			.WriteAsync(StateFolderPath, filePath: FilePathOf(fileName), content: StateDocumentCodec.Encode(document, typeInfo), cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the JSON document of a state file,
	/// lets <paramref name="update"/> change it, and publishes the result whole, so the entries of other documents,
	/// other stores and other processes stay.
	/// </summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="typeInfo">
	/// The serialization metadata of <typeparamref name="T"/>, so the update needs no reflection.
	/// </param>
	/// <param name="update">
	/// Receives the document, or <see langword="null"/> when the file does not exist,
	/// and returns the document to write, or <see langword="null"/> to change nothing.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the update.</param>
	/// <returns>
	/// The outcome, which is one of these:
	/// <list type="bullet">
	/// <item>
	/// <description><see cref="WorkspaceStateWriteOutcome.Written"/> when the file was published.</description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="WorkspaceStateWriteOutcome.Unchanged"/> when <paramref name="update"/> returned
	/// <see langword="null"/> or produced the content that the file holds.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="WorkspaceStateWriteOutcome.Undecodable"/> when the file exists but does not decode, in which case the file
	/// stays and <paramref name="update"/> does not run.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="WorkspaceStateWriteOutcome.Failed"/> when the file could not be read or written, or when the new document
	/// is past the size bound of <see cref="WriteAsync(string, ReadOnlyMemory{byte}, CancellationToken)"/>, in which case
	/// nothing is published.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="WorkspaceStateWriteOutcome.PublishStateUnknown"/> when a publish raised an error of unknown effect.
	/// </description>
	/// </item>
	/// </list>
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="typeInfo"/> or <paramref name="update"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	/// <remarks>
	/// An exception that <paramref name="update"/> throws
	/// propagates and writes nothing. The update runs synchronously under the lock of the file, and again for each read
	/// that a concurrent write forces, so it keeps no state of its own between calls. It runs on the calling
	/// thread or on a pool thread after the first await, so it touches no object that a thread owns. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md#concurrent-saves">workspace state guide</see>
	/// gives the locking inside the process and the limit between processes.
	/// </remarks>
	public async Task<WorkspaceStateWriteResult> UpdateAsync<T>(
		string fileName,
		JsonTypeInfo<T> typeInfo,
		Func<T?, T?> update,
		CancellationToken cancellationToken = default
	)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(typeInfo);
		ArgumentNullException.ThrowIfNull(update);

		StateFileNameValidation.ValidateFile(fileName, nameof(fileName));

		return await _writer.UpdateAsync(StateFolderPath, filePath: FilePathOf(fileName), typeInfo, update, cancellationToken).ConfigureAwait(false);
	}

	private string FilePathOf(string fileName) => Path.Combine(StateFolderPath, fileName);
}
