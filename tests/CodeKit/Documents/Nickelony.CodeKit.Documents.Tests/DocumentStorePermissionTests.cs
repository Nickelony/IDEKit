using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>
/// Pins the permission failures of a store over the local file system by denying the current user access to a real
/// file or folder, where the suites that script the file system only simulate the exception.
/// </summary>
/// <remarks>
/// Each test denies access through an access-control rule inside its own temporary folder and removes the rule
/// before the folder goes. A session that cannot deny the access reliably reports the test inconclusive.
/// </remarks>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
[SupportedOSPlatform("windows")]
public sealed class DocumentStorePermissionTests
{
	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	[TestMethod]
	public async Task Open_FileTheUserMayNotRead_ReportsAccessDenied()
	{
		using var temp = new TemporaryFolder();
		string filePath = Path.Combine(temp.Path, "script.lua");
		File.WriteAllText(filePath, "one");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		using (AccessDenial.Apply(filePath, FileSystemRights.ReadData, () => File.ReadAllBytes(filePath)))
		{
			DocumentOpenResult result = await store.OpenAsync(filePath, s_openOptions, TestContext.CancellationToken);

			Assert.AreEqual(DocumentOpenOutcome.LoadFailed, result.Outcome);
			Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
			Assert.IsFalse(store.TryGetSnapshot(TestDocumentUris.Of(filePath), out _));
		}
	}

	[TestMethod]
	public async Task Reload_FileTheUserMayNoLongerRead_ReportsAccessDeniedAndKeepsTheDocument()
	{
		using var temp = new TemporaryFolder();
		string filePath = Path.Combine(temp.Path, "script.lua");
		File.WriteAllText(filePath, "one");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(filePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		using (AccessDenial.Apply(filePath, FileSystemRights.ReadData, () => File.ReadAllBytes(filePath)))
		{
			DocumentReloadResult result = await store.ReloadAsync(
				new DocumentReloadRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version)),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentReloadOutcome.ReadFailed, result.Outcome);
			Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
			Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));
		}
	}

	[TestMethod]
	public async Task Save_FolderTheUserMayNotCreateFilesIn_ReportsAccessDeniedAndLeavesTheFile()
	{
		using var temp = new TemporaryFolder();
		string filePath = Path.Combine(temp.Path, "script.lua");
		File.WriteAllText(filePath, "one");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(filePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;

		DocumentSnapshot edited = store
			.Replace(new DocumentReplaceRequest(new(opened.DocumentKey, opened.DocumentUri, opened.Version), "two", opened.FileFormat))
			.Snapshot!;

		// The writer stages the replacement beside the file, so a folder that refuses a new file refuses the write.
		using (AccessDenial.Apply(temp.Path, FileSystemRights.CreateFiles, () => File.WriteAllText(Path.Combine(temp.Path, "probe.tmp"), "probe")))
		{
			DocumentSaveResult result = await store.SaveAsync(
				new DocumentSaveRequest(new(edited.DocumentKey, edited.DocumentUri, edited.Version), edited.OnDiskStamp),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentSaveOutcome.WriteFailed, result.Outcome);
			Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		}

		Assert.AreEqual("one", File.ReadAllText(filePath));
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out DocumentSnapshot? tracked) && tracked.IsDirty);
	}

	[TestMethod]
	public async Task RenameFolder_DescendantTheUserMayNotRead_ReportsAccessDeniedAndMovesNothing()
	{
		using var temp = new TemporaryFolder();
		string sourceDirectory = Path.Combine(temp.Path, "folder");
		Directory.CreateDirectory(sourceDirectory);

		string filePath = Path.Combine(sourceDirectory, "one.lua");
		File.WriteAllText(filePath, "one");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		DocumentSnapshot opened = (await store.OpenAsync(filePath, s_openOptions, TestContext.CancellationToken)).Snapshot!;
		string destinationDirectory = Path.Combine(temp.Path, "moved");

		// The store stamps every tracked descendant before the move, which reads the file.
		using (AccessDenial.Apply(filePath, FileSystemRights.ReadData, () => File.ReadAllBytes(filePath)))
		{
			DocumentFolderRenameResult result = await store.RenameFolderAsync(
				new DocumentFolderRenameRequest(sourceDirectory, destinationDirectory),
				TestContext.CancellationToken
			);

			Assert.AreEqual(DocumentFolderRenameOutcome.MoveFailed, result.Outcome);
			Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		}

		Assert.IsTrue(File.Exists(filePath));
		Assert.IsFalse(Directory.Exists(destinationDirectory));
		Assert.IsTrue(store.TryGetSnapshot(opened.DocumentUri, out _));
	}

	[TestMethod]
	public async Task DraftReadAll_FolderTheUserMayNotList_ReportsAccessDeniedInsteadOfThrowing()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string draftsFolder = Path.Combine(temp.Path, "drafts");
		var drafts = new DocumentDraftStore(store, draftsFolder);

		await drafts.WriteAsync(store.CreateUntitled("typed").Snapshot!, TestContext.CancellationToken);

		using (AccessDenial.Apply(draftsFolder, FileSystemRights.ListDirectory, () => Directory.GetFiles(draftsFolder)))
		{
			DocumentDraftReadResult read = await drafts.ReadAllAsync(TestContext.CancellationToken);

			Assert.IsEmpty(read.Drafts);
			Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, read.Failure!.Code);
			Assert.IsInstanceOfType<UnauthorizedAccessException>(read.Failure.Exception);
		}

		Assert.HasCount(1, (await drafts.ReadAllAsync(TestContext.CancellationToken)).Drafts);
	}

	[TestMethod]
	public async Task DraftWrite_FolderTheUserMayNotCreateFilesIn_ReportsAccessDenied()
	{
		using var temp = new TemporaryFolder();
		await using var store = new DocumentStore(new LocalDocumentFileSystem());

		string draftsFolder = Path.Combine(temp.Path, "drafts");
		Directory.CreateDirectory(draftsFolder);

		var drafts = new DocumentDraftStore(store, draftsFolder);

		using (AccessDenial.Apply(draftsFolder, FileSystemRights.CreateFiles, () => File.WriteAllText(Path.Combine(draftsFolder, "probe.tmp"), "probe")))
		{
			DocumentDraftResult result = await drafts.WriteAsync(store.CreateUntitled("typed").Snapshot!, TestContext.CancellationToken);

			Assert.AreEqual(DocumentDraftOutcome.Failed, result.Outcome);
			Assert.AreEqual(DocumentOperationFailureCodes.AccessDenied, result.Failure!.Code);
		}
	}

	public required TestContext TestContext { get; set; }

	/// <summary>Denies the current user a right on a file or folder, and removes the denial when disposed.</summary>
	private sealed class AccessDenial : IDisposable
	{
		private readonly string _path;
		private readonly FileSystemAccessRule _rule;

		private AccessDenial(string path, FileSystemAccessRule rule)
		{
			_path = path;
			_rule = rule;
		}

		/// <summary>Denies the right and checks that the denial holds.</summary>
		/// <param name="path">A file or folder inside the test's own temporary folder.</param>
		/// <param name="rights">The right to deny.</param>
		/// <param name="probe">
		/// An action that does what the right allows; the denial holds
		/// only if it throws <see cref="UnauthorizedAccessException"/>.
		/// </param>
		/// <returns>The scope that removes the denial.</returns>
		/// <remarks>
		/// A session that cannot set the rule, or one in which the denial does not stop the probe, such as a process
		/// that bypasses the access check, reports the test inconclusive after it removed the rule.
		/// </remarks>
		internal static AccessDenial Apply(string path, FileSystemRights rights, Action probe)
		{
			SecurityIdentifier user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The current user has no identity.");

			var rule = new FileSystemAccessRule(user, rights, AccessControlType.Deny);
			var denial = new AccessDenial(path, rule);

			try
			{
				denial.Edit(security => security.AddAccessRule(rule));
			}
			catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException or PrivilegeNotHeldException)
			{
				Assert.Inconclusive($"The session cannot deny access to a file: {exception.Message}");
			}

			try
			{
				probe();
			}
			catch (UnauthorizedAccessException)
			{
				return denial;
			}

			denial.Dispose();
			Assert.Inconclusive("The session reaches a file that it was denied, so the denial cannot be arranged here.");

			return denial;
		}

		/// <summary>Removes the rule that the scope added.</summary>
		public void Dispose() => Edit(security => security.RemoveAccessRuleSpecific(_rule));

		private void Edit(Action<FileSystemSecurity> change)
		{
			if (Directory.Exists(_path))
			{
				var directory = new DirectoryInfo(_path);
				DirectorySecurity security = directory.GetAccessControl();

				change(security);
				directory.SetAccessControl(security);

				return;
			}

			var file = new FileInfo(_path);
			FileSecurity fileSecurity = file.GetAccessControl();

			change(fileSecurity);
			file.SetAccessControl(fileSecurity);
		}
	}
}
