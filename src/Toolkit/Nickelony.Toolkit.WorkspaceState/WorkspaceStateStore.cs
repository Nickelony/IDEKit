using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;
using Nickelony.Toolkit.AtomicFiles;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>Keeps the state of one workspace in named files of a state folder, and keys the documents of the workspace.</summary>
/// <remarks>
/// <para>
/// A workspace is a root folder, and its state folder is a place that the host chooses: <see cref="CreateInWorkspace"/> puts it in a hidden
/// folder below the root, <see cref="CreateInUserData"/> puts it in the application data of the user under a hash of the root,
/// and the constructor takes any other folder. The store holds no schema. A file belongs to the code that names it, and a host stores its open tabs,
/// its layout or the bookmarks of every document there in a form of its choosing.
/// </para>
/// <para>
/// A file is read and written whole. A write publishes through an <see cref="AtomicFileWriter"/>, so a reader sees the old
/// file or the new one, and a file that is damaged or written by a newer version of the host is reported as a failed read and never overwritten
/// by an update. Writes and updates of one file take turns inside the process, whichever store they go through. Another process that writes
/// the same file is not coordinated: an update reads the file again when it changed before the publish, and a write that lands during the publish
/// itself is lost. Every member is safe to call from any thread.
/// </para>
/// <para>
/// A publish that replaces a file can remove the old file and then fail to move the new content onto it. The store then keeps the content
/// beside the file as <c>{name}.recovered</c>, and every read of the missing file reads that copy until a save publishes the file again, so a later
/// save starts from the entries that the copy holds. A host does not name a file with that suffix.
/// </para>
/// </remarks>
public sealed class WorkspaceStateStore
{
	private const string OverloadJustification =
		"Each overload ends in the same optional token, and the overloads differ in their required parameters, so no call binds to the other.";

	private readonly StateFileWriter _writer;

	/// <summary>Creates a store whose state folder is any folder the host names.</summary>
	/// <param name="rootFolderPath">The fully qualified root folder of the workspace.</param>
	/// <param name="stateFolderPath">The fully qualified folder that holds the state files, which a write creates when it is missing.</param>
	/// <param name="pathComparison">
	/// The policy that decides whether two paths name one document; every component of the host that compares paths shares it.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="stateFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">A path is blank, relative or invalid on the current platform.</exception>
	/// <exception cref="NotSupportedException">
	/// A path names a stream or a device on Windows, as <see cref="LocalPath.Normalize(string)"/> rejects.
	/// </exception>
	public WorkspaceStateStore(string rootFolderPath, string stateFolderPath, LocalPathComparisonPolicy pathComparison)
		: this(
			normalizedRootFolderPath: LocalPath.Normalize(rootFolderPath),
			normalizedStateFolderPath: LocalPath.Normalize(stateFolderPath),
			pathComparison,
			primitives: AtomicFilePrimitives.Default
		) { }

	internal WorkspaceStateStore(
		string normalizedRootFolderPath,
		string normalizedStateFolderPath,
		LocalPathComparisonPolicy pathComparison,
		AtomicFilePrimitives primitives
	)
	{
		RootFolderPath = normalizedRootFolderPath;
		StateFolderPath = normalizedStateFolderPath;
		PathComparison = pathComparison;

		_writer = new StateFileWriter(primitives);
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
	/// Creates a store whose state folder is a folder below the root folder, as Visual Studio keeps the state of a solution in <c>.vs</c>.
	/// </summary>
	/// <param name="rootFolderPath">The fully qualified root folder of the workspace.</param>
	/// <param name="folderName">The name of the state folder, such as <c>.myapp</c>; a leading dot hides it on a Unix-like system.</param>
	/// <param name="pathComparison">The policy that decides whether two paths name one document.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="folderName"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="rootFolderPath"/> is blank, relative or invalid, or <paramref name="folderName"/> is not a single portable folder name.
	/// </exception>
	/// <remarks>
	/// The state travels with the workspace when a user copies or moves the folder, and it lands in version control unless the host or the user
	/// ignores the folder.
	/// </remarks>
	public static WorkspaceStateStore CreateInWorkspace(string rootFolderPath, string folderName, LocalPathComparisonPolicy pathComparison)
	{
		ArgumentNullException.ThrowIfNull(rootFolderPath);

		StateFileNames.Validate(folderName, nameof(folderName));

		string root = LocalPath.Normalize(rootFolderPath);

		return new WorkspaceStateStore(root, Path.Combine(root, folderName), pathComparison);
	}

	/// <summary>
	/// Creates a store whose state folder is a folder of the application data of the user, named by a hash of the root folder, as Visual Studio Code
	/// keeps the state of a workspace.
	/// </summary>
	/// <param name="rootFolderPath">The fully qualified root folder of the workspace.</param>
	/// <param name="userDataFolderPath">The fully qualified folder of the application that holds the state of every workspace.</param>
	/// <param name="pathComparison">The policy that decides whether two paths name one document.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="rootFolderPath"/> or <paramref name="userDataFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">A path is blank, relative or invalid on the current platform.</exception>
	/// <remarks>
	/// <para>
	/// The folder name is a hash of the normalized root folder that is the same in every process and run, so hosts that share the folder
	/// agree on it. Where <paramref name="pathComparison"/> ignores case, <c>C:\Maps</c>, <c>c:\maps</c> and <c>C:\Maps\</c> name one folder.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md#choose-the-place">workspace state guide</see> gives
	/// the format of the name.
	/// </para>
	/// <para>
	/// The state does not travel with the workspace, and a workspace that moves to another folder starts with none. The user's folder keeps no record
	/// of which workspace a hash belongs to, so a host that needs to clean up after deleted workspaces writes that record itself.
	/// </para>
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
	/// <see langword="true"/> when the path could be keyed; <see langword="false"/> when it is <see langword="null"/>, blank, relative,
	/// a stream or a device, or the root folder itself.
	/// </returns>
	/// <remarks>
	/// <para>
	/// A document below the root folder is keyed by its path from the root, written with slashes (<c>lib/util.lua</c>), so a workspace that is copied
	/// or moved keeps its keys. A document elsewhere is keyed by its normalized full path, so it is stored and not refused. The key keeps the casing
	/// of the path it was made from; compare keys with <see cref="PathComparison"/> and never with <c>==</c>.
	/// </para>
	/// </remarks>
	public bool TryGetKey(string? filePath, out string key)
	{
		key = string.Empty;

		return filePath is not null
			&& WorkspaceKeyConversion.TryGetKey(normalizedRootFolderPath: RootFolderPath, filePath, comparison: PathComparison, out key);
	}

	/// <summary>Maps a key back to the normalized path of its document.</summary>
	/// <param name="key">A key that <see cref="TryGetKey"/> made.</param>
	/// <param name="filePath">The normalized path; empty when the method returns <see langword="false"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the key maps to a path; <see langword="false"/> when it is <see langword="null"/>, blank, unnormalizable,
	/// or a relative key that leaves the root folder, as a hand-edited file may hold.
	/// </returns>
	public bool TryGetFilePath(string? key, out string filePath)
	{
		filePath = string.Empty;

		return key is not null
			&& WorkspaceKeyConversion.TryGetFilePath(normalizedRootFolderPath: RootFolderPath, key, comparison: PathComparison, out filePath);
	}

	/// <summary>Reads the bytes of a state file.</summary>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>
	/// The bytes of the file when it exists; a read of a missing file is <see cref="WorkspaceStateReadOutcome.Missing"/>, not a failure.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<WorkspaceStateReadResult<ReadOnlyMemory<byte>>> ReadAsync(string fileName, CancellationToken cancellationToken = default)
	{
		StateFileNames.ValidateFile(fileName, nameof(fileName));
		return (await StateFileReader.ReadAsync(FilePathOf(fileName), cancellationToken).ConfigureAwait(false)).Result;
	}

	/// <summary>Reads a state file and decodes the JSON document that it holds.</summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="typeInfo">
	/// The serialization metadata of <typeparamref name="T"/>, such as the member of a source-generated context, so the read needs no reflection.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the read.</param>
	/// <returns>
	/// The document when the file exists and decodes. A file that is damaged, holds the JSON value <c>null</c>, or was written in a form this version
	/// does not decode is <see cref="WorkspaceStateReadOutcome.Failed"/>, and the file stays as it is.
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

		StateFileNames.ValidateFile(fileName, nameof(fileName));

		StateFileRead read = await StateFileReader.ReadAsync(FilePathOf(fileName), cancellationToken).ConfigureAwait(false);

		return StateDocumentCodec.Decode(read.Result, typeInfo);
	}

	/// <summary>Replaces the content of a state file, and creates the file and the state folder when they are missing.</summary>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="content">The complete new content.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>
	/// The outcome of the write. A failure to create the folder or to publish, such as a read-only folder, is reported through the result
	/// and not thrown.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	/// <remarks>
	/// The write replaces the file without looking at it, so state that several writers share goes
	/// through <see cref="UpdateAsync{T}(string, JsonTypeInfo{T}, Func{T, T}, CancellationToken)"/>.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public async Task<WorkspaceStateWriteResult> WriteAsync(
		string fileName,
		ReadOnlyMemory<byte> content,
		CancellationToken cancellationToken = default
	)
	{
		StateFileNames.ValidateFile(fileName, nameof(fileName));
		return await _writer.WriteAsync(StateFolderPath, filePath: FilePathOf(fileName), content, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Replaces a state file with the JSON form of a document.</summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="document">The document to write.</param>
	/// <param name="typeInfo">
	/// The serialization metadata of <typeparamref name="T"/>, such as the member of a source-generated context, so the write needs no reflection.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>The outcome of the write, as <see cref="WriteAsync(string, ReadOnlyMemory{byte}, CancellationToken)"/> reports it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="typeInfo"/> is <see langword="null"/>.</exception>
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

		StateFileNames.ValidateFile(fileName, nameof(fileName));

		return await _writer
			.WriteAsync(StateFolderPath, filePath: FilePathOf(fileName), content: StateDocumentCodec.Encode(document, typeInfo), cancellationToken)
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the JSON document of a state file, lets <paramref name="update"/> change it, and publishes the result whole, so the entries
	/// of other documents, other stores and other processes stay.
	/// </summary>
	/// <typeparam name="T">The type of the document.</typeparam>
	/// <param name="fileName">The name of the file in the state folder, with its extension.</param>
	/// <param name="typeInfo">
	/// The serialization metadata of <typeparamref name="T"/>, such as the member of a source-generated context, so the update needs no reflection.
	/// </param>
	/// <param name="update">
	/// Receives the document, or <see langword="null"/> when the file does not exist, and returns the document to write,
	/// or <see langword="null"/> to change nothing. It runs synchronously, under the lock of the file, and again for each read
	/// that a concurrent write forces, so it keeps no state of its own between calls. It runs on the calling thread or on a pool thread
	/// after the first await, so it touches no object that a thread owns.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the update.</param>
	/// <returns>
	/// <see cref="WorkspaceStateWriteOutcome.Written"/> when the file was published,
	/// <see cref="WorkspaceStateWriteOutcome.Unchanged"/> when <paramref name="update"/> returned <see langword="null"/>
	/// or produced the content that the file holds, and <see cref="WorkspaceStateWriteOutcome.Failed"/> when the file exists but does not decode.
	/// In that case the file is left untouched and <paramref name="update"/> does not run, so a version of the host that cannot read a newer file
	/// never destroys it. <see cref="WorkspaceStateWriteOutcome.PublishStateUnknown"/> reports a publish that raised an error of unknown effect.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="typeInfo"/> or <paramref name="update"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="fileName"/> is blank, not a single portable file name, or ends in <c>.recovered</c>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Inside the process, updates and writes of one file take turns, so two stores over one folder,
	/// or two threads, lose no entry of each other. Between processes the update compares the file with what it read immediately before the publish
	/// and starts again, up to a bound, when the file changed. A write by another process that lands between that comparison and the publish is lost.
	/// </para>
	/// <para>
	/// An exception that <paramref name="update"/> throws propagates and writes nothing.
	/// </para>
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

		StateFileNames.ValidateFile(fileName, nameof(fileName));

		return await _writer.UpdateAsync(StateFolderPath, filePath: FilePathOf(fileName), typeInfo, update, cancellationToken).ConfigureAwait(false);
	}

	private string FilePathOf(string fileName) => Path.Combine(StateFolderPath, fileName);
}
