using System.Reflection;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>Covers how a watcher failure of the engine becomes the failure payload that a host receives.</summary>
[TestClass]
public sealed class FileWatchFailureConversionTests
{
	[TestMethod]
	public void ToWorkspaceFileWatchFailure_ForAFailedStart_NamesTheProviderAndTheRootWithTheStartCode()
	{
		var exception = new IOException("The watcher could not start.");

		var failure = FileWatchFailureConversion.ToWorkspaceFileWatchFailure(
			new FileWatchFailure(FileWatchFailureCodes.StartFailed, TestPaths.Root, exception),
			"Test",
			"Test server"
		);

		Assert.AreEqual(ProviderFailureCodes.FileWatchStartFailed, failure.Code);
		Assert.AreEqual(TestPaths.Root, failure.WorkspaceRootFolderPath);
		Assert.AreSame(exception, failure.Exception);
		Assert.Contains($"The Test workspace file watcher could not be started for the workspace root '{TestPaths.Root}'.", failure.Message);
		Assert.Contains("Test language features will continue to work", failure.Message);
		Assert.Contains("external workspace changes may not be forwarded", failure.Message);
	}

	[TestMethod]
	public void ToWorkspaceFileWatchFailure_ForAFailedRecovery_NamesTheProviderAndTheRootWithTheRecoveryCode()
	{
		var failure = FileWatchFailureConversion.ToWorkspaceFileWatchFailure(
			new FileWatchFailure(FileWatchFailureCodes.RecoveryFailed, TestPaths.Root, Exception: null),
			"Test",
			"Test server"
		);

		Assert.AreEqual(ProviderFailureCodes.FileWatchRecoveryFailed, failure.Code);
		Assert.AreEqual(TestPaths.Root, failure.WorkspaceRootFolderPath);
		Assert.IsNull(failure.Exception);

		Assert.Contains(
			$"The Test workspace file watcher encountered an internal error and automatic recovery failed for the workspace root '{TestPaths.Root}'.",
			failure.Message
		);
	}

	[TestMethod]
	public void ToWorkspaceFileWatchFailure_ForAMissingRoot_NamesTheRootAndPromisesTheRestart()
	{
		var failure = FileWatchFailureConversion.ToWorkspaceFileWatchFailure(
			new FileWatchFailure(FileWatchFailureCodes.RootUnavailable, TestPaths.Root, Exception: null),
			"Test",
			"Test server"
		);

		Assert.AreEqual(ProviderFailureCodes.FileWatchRootUnavailable, failure.Code);
		Assert.AreEqual(TestPaths.Root, failure.WorkspaceRootFolderPath);
		Assert.IsNull(failure.Exception);
		Assert.Contains($"cannot watch the workspace root '{TestPaths.Root}' because the folder does not exist.", failure.Message);
		Assert.Contains("starts the watcher again by itself", failure.Message);
	}

	[TestMethod]
	public void ToWorkspaceFileWatchFailure_ForAFailedReconciliation_NamesTheRootAndTheLostChanges()
	{
		var exception = new IOException("The dispatch failed.");

		var failure = FileWatchFailureConversion.ToWorkspaceFileWatchFailure(
			new FileWatchFailure(FileWatchFailureCodes.ReconciliationFailed, TestPaths.Root, exception),
			"Test",
			"Test server"
		);

		Assert.AreEqual(ProviderFailureCodes.FileWatchReconciliationFailed, failure.Code);
		Assert.AreEqual(TestPaths.Root, failure.WorkspaceRootFolderPath);
		Assert.AreSame(exception, failure.Exception);
		Assert.Contains($"recovered for the workspace root '{TestPaths.Root}'", failure.Message);
		Assert.Contains("may not have reached the server", failure.Message);
	}

	[TestMethod]
	public void ToWorkspaceFileWatchFailure_NamesTheServerAndTheLanguageOfTheProvider()
	{
		var failure = FileWatchFailureConversion.ToWorkspaceFileWatchFailure(
			new FileWatchFailure(FileWatchFailureCodes.StartFailed, TestPaths.Root, Exception: null),
			"Test",
			"Test server"
		);

		Assert.AreEqual("Test server", failure.ServerDisplayName);
		Assert.AreEqual("Test", failure.LanguageDisplayName);
	}

	[TestMethod]
	public void ToWorkspaceFileWatchFailure_ForEveryCodeTheEngineReports_ConvertsItWithoutThrowing()
	{
		string[] codes =
		[
			.. typeof(FileWatchFailureCodes)
				.GetFields(BindingFlags.Public | BindingFlags.Static)
				.Select(static field => (string)field.GetRawConstantValue()!),
		];

		Assert.IsNotEmpty(codes);

		foreach (string code in codes)
		{
			var failure = FileWatchFailureConversion.ToWorkspaceFileWatchFailure(new FileWatchFailure(code, TestPaths.Root, null), "Test", "Test server");
			Assert.StartsWith("FileWatch", failure.Code, code);
		}
	}

	[TestMethod]
	public void ToWorkspaceFileWatchFailure_ForAnUnknownCode_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			FileWatchFailureConversion.ToWorkspaceFileWatchFailure(new FileWatchFailure("Unknown", TestPaths.Root, null), "Test", "Test server")
		);
	}
}
