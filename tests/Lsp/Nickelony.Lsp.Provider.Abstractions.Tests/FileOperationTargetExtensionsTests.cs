using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Provider.Abstractions.Tests;

/// <summary>
/// Covers the sequence in which a host asks the server, applies its edit, runs the operation and tells the server.
/// </summary>
[TestClass]
public sealed class FileOperationTargetExtensionsTests
{
	private static readonly FileOperationDescriptor[] s_files = [new(DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "a.lua")))];

	private sealed class RecordingTarget(List<string> steps, WorkspaceEdit? edit) : IFileOperationTarget
	{
		public Task<WorkspaceEdit?> WillRunFileOperationAsync(
			FileOperationKind kind,
			IReadOnlyList<FileOperationDescriptor> files,
			CancellationToken cancellationToken
		)
		{
			steps.Add($"will {kind}");
			return Task.FromResult(edit);
		}

		public Task DidRunFileOperationAsync(
			FileOperationKind kind,
			IReadOnlyList<FileOperationDescriptor> files,
			CancellationToken cancellationToken
		)
		{
			// The provider refuses to dispatch the notification for a token that is already canceled.
			cancellationToken.ThrowIfCancellationRequested();

			steps.Add($"did {kind}");
			return Task.CompletedTask;
		}
	}

	private static WorkspaceEdit AnEdit() => new([]);

	[TestMethod]
	public async Task RunFileOperationAsync_AsksFirstAppliesTheEditRunsTheOperationAndThenTells()
	{
		var steps = new List<string>();
		var target = new RecordingTarget(steps, AnEdit());

		await target.RunFileOperationAsync(
			kind: FileOperationKind.Rename,
			files: s_files,

			applyEditAsync: (_, _) =>
			{
				steps.Add("apply");
				return Task.FromResult(true);
			},

			performAsync: _ =>
			{
				steps.Add("perform");
				return Task.CompletedTask;
			}
		);

		Assert.AreSequenceEqual(["will Rename", "apply", "perform", "did Rename"], steps);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_WithoutAnEdit_SkipsTheApplyStep()
	{
		var steps = new List<string>();

		await new RecordingTarget(steps, edit: null).RunFileOperationAsync(
			kind: FileOperationKind.Create,
			files: s_files,
			applyEditAsync: (_, _) => throw new InvalidOperationException("No edit was asked for."),

			performAsync: _ =>
			{
				steps.Add("perform");
				return Task.CompletedTask;
			}
		);

		Assert.AreSequenceEqual(["will Create", "perform", "did Create"], steps);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_WhenTheHostDeclinesTheEdit_StillRunsTheOperation()
	{
		var steps = new List<string>();

		await new RecordingTarget(steps, AnEdit()).RunFileOperationAsync(
			kind: FileOperationKind.Delete,
			files: s_files,
			applyEditAsync: static (_, _) => Task.FromResult(false),

			performAsync: _ =>
			{
				steps.Add("perform");
				return Task.CompletedTask;
			}
		);

		Assert.AreSequenceEqual(["will Delete", "perform", "did Delete"], steps);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_WhenTheOperationThrows_TellsNothingAndRethrows()
	{
		var steps = new List<string>();
		var target = new RecordingTarget(steps, edit: null);

		await Assert.ThrowsExactlyAsync<IOException>(() =>
			target.RunFileOperationAsync(
				kind: FileOperationKind.Create,
				files: s_files,
				applyEditAsync: static (_, _) => Task.FromResult(true),
				performAsync: static _ => throw new IOException("The disk is full.")
			)
		);

		Assert.AreSequenceEqual(["will Create"], steps);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_WhenTheTokenIsCanceledAfterTheOperationRan_StillTellsTheServer()
	{
		var steps = new List<string>();
		using var cancellation = new CancellationTokenSource();

		await new RecordingTarget(steps, edit: null).RunFileOperationAsync(
			kind: FileOperationKind.Rename,
			files: s_files,
			applyEditAsync: static (_, _) => Task.FromResult(true),

			performAsync: _ =>
			{
				steps.Add("perform");
				cancellation.Cancel();

				return Task.CompletedTask;
			},

			cancellationToken: cancellation.Token
		);

		Assert.AreSequenceEqual(["will Rename", "perform", "did Rename"], steps);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_WhenTheTokenIsCanceledBeforeTheOperationRuns_TellsNothing()
	{
		var steps = new List<string>();
		using var cancellation = new CancellationTokenSource();

		var target = new RecordingTarget(steps, AnEdit());

		await Assert.ThrowsExactlyAsync<OperationCanceledException>(() =>
			target.RunFileOperationAsync(
				kind: FileOperationKind.Rename,
				files: s_files,

				applyEditAsync: (_, _) =>
				{
					steps.Add("apply");
					cancellation.Cancel();

					return Task.FromResult(true);
				},

				performAsync: static token =>
				{
					token.ThrowIfCancellationRequested();
					return Task.CompletedTask;
				},

				cancellationToken: cancellation.Token
			)
		);

		Assert.AreSequenceEqual(["will Rename", "apply"], steps);
	}

	[TestMethod]
	public async Task RunFileOperationAsync_ForANullArgument_Throws()
	{
		var target = new RecordingTarget([], edit: null);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			FileOperationTargetExtensions.RunFileOperationAsync(
				target: null!,
				kind: FileOperationKind.Create,
				files: s_files,
				applyEditAsync: static (_, _) => Task.FromResult(true),
				performAsync: static _ => Task.CompletedTask
			)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			target.RunFileOperationAsync(
				kind: FileOperationKind.Create,
				files: null!,
				applyEditAsync: static (_, _) => Task.FromResult(true),
				performAsync: static _ => Task.CompletedTask
			)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			target.RunFileOperationAsync(kind: FileOperationKind.Create, files: s_files, applyEditAsync: null!, performAsync: static _ => Task.CompletedTask)
		);

		await Assert.ThrowsExactlyAsync<ArgumentNullException>(() =>
			target.RunFileOperationAsync(
				kind: FileOperationKind.Create,
				files: s_files,
				applyEditAsync: static (_, _) => Task.FromResult(true),
				performAsync: null!
			)
		);
	}
}
