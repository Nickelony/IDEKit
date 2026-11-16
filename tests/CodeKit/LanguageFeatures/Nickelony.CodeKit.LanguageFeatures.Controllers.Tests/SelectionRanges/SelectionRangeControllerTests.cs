using Nickelony.CodeKit.LanguageFeatures.Controllers.SelectionRanges;
using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class SelectionRangeControllerTests
{
	private const string Source = "print(add(1, two))";

	private static readonly DocumentUri DocumentUri = TestDocumentUris.Of("selection-test.lua");

	// The chain around the `t` of `two`: the word, the argument list, the call and the statement.
	private static readonly TextRange[] s_chain = [new(14, 3), new(10, 7), new(6, 11), new(0, 18)];

	[TestMethod]
	public async Task ExpandAsync_SelectsTheSmallestRangeThatIsLargerThanTheSelection()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		Assert.IsTrue(await host.Controller.ExpandAsync(TestContext.CancellationToken));

		DocumentRequestRecord request = Assert.ContainsSingle(host.Provider.Requests);

		Assert.AreEqual(Source, request.Text);
		Assert.AreEqual(15, request.Offset);
		Assert.AreEqual(new TextRange(14, 3), host.Selection);
	}

	[TestMethod]
	public async Task ExpandAsync_RepeatedExpansions_StepAlongTheKeptChainWithoutAskingAgain()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		await host.Controller.ExpandAsync(TestContext.CancellationToken);
		await host.Controller.ExpandAsync(TestContext.CancellationToken);
		await host.Controller.ExpandAsync(TestContext.CancellationToken);
		await host.Controller.ExpandAsync(TestContext.CancellationToken);

		Assert.HasCount(1, host.Provider.Requests);
		Assert.AreEqual(new TextRange(0, 18), host.Selection);

		// The statement is the outermost range.
		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual(new TextRange(0, 18), host.Selection);
	}

	[TestMethod]
	public async Task Shrink_RestoresTheSelectionsBeforeEachExpansionAndEndsAtTheFirstOne()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		await host.Controller.ExpandAsync(TestContext.CancellationToken);
		await host.Controller.ExpandAsync(TestContext.CancellationToken);

		Assert.IsTrue(host.Controller.CanShrink);
		Assert.IsTrue(host.Controller.Shrink());
		Assert.AreEqual(new TextRange(14, 3), host.Selection);

		Assert.IsTrue(host.Controller.Shrink());
		Assert.AreEqual(new TextRange(15, 0), host.Selection);

		Assert.IsFalse(host.Controller.CanShrink);
		Assert.IsFalse(host.Controller.Shrink());
	}

	[TestMethod]
	public async Task ASelectionTheUserChanged_EndsTheStepsAndAsksAgain()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		await host.Controller.ExpandAsync(TestContext.CancellationToken);

		host.Selection = new TextRange(6, 3);

		Assert.IsFalse(host.Controller.CanShrink);
		Assert.IsFalse(host.Controller.Shrink());

		await host.Controller.ExpandAsync(TestContext.CancellationToken);

		Assert.HasCount(2, host.Provider.Requests);
		Assert.AreEqual(6, host.Provider.Requests[1].Offset);
	}

	[TestMethod]
	public async Task HandleTextChanged_EndsTheSteps()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		await host.Controller.ExpandAsync(TestContext.CancellationToken);

		host.Controller.HandleTextChanged();

		Assert.IsFalse(host.Controller.CanShrink);

		await host.Controller.ExpandAsync(TestContext.CancellationToken);

		Assert.HasCount(2, host.Provider.Requests);
	}

	[TestMethod]
	public async Task AnAnswerForTextOrASelectionThatChangedMeanwhile_SelectsNothing()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		host.Provider.OnAsk = () => host.Text += " ";
		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));

		host.Text = Source;
		host.Selection = new TextRange(15, 0);
		host.Provider.OnAsk = () => host.Selection = new TextRange(0, 0);

		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual(new TextRange(0, 0), host.Selection);
	}

	[TestMethod]
	public async Task AnAnswerAfterTheControllerWasDisposed_SelectsNothing()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		host.Provider.OnAsk = host.Controller.Dispose;

		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual(new TextRange(15, 0), host.Selection);
	}

	[TestMethod]
	public async Task AProviderWithoutARangeThatHoldsTheSelection_ChangesNothing()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		host.Provider.Chain = [];
		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));

		host.Provider.Chain = [new TextRange(0, 4)];

		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual(new TextRange(15, 0), host.Selection);
	}

	[TestMethod]
	public async Task AFaultOfTheProvider_ReachesTheCallerAndLeavesTheSelection()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		host.Provider.Failure = new InvalidOperationException("The provider failed.");

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => host.Controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual(new TextRange(15, 0), host.Selection);
	}

	[TestMethod]
	public async Task HandleDocumentReplaced_AndDispose_SelectNothingMore_AndDisposeDetachesOnce()
	{
		var host = new Host { Selection = new TextRange(15, 0) };

		host.Controller.HandleDocumentReplaced();
		Assert.IsFalse(await host.Controller.ExpandAsync(TestContext.CancellationToken));

		var other = new Host { Selection = new TextRange(15, 0) };

		other.Controller.Dispose();
		other.Controller.Dispose();

		Assert.IsFalse(await other.Controller.ExpandAsync(TestContext.CancellationToken));
		Assert.AreEqual(1, other.DetachCount);
		Assert.IsEmpty(other.Provider.Requests);
	}

	[TestMethod]
	public void Construction_RejectsAMissingArgumentOrHook()
	{
		var provider = new ScriptedProvider();

		var hooks = new SelectionRangeControllerHooks
		{
			GetText = () => Source,
			GetSelection = () => default,
			SetSelection = _ => { },
		};

		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new SelectionRangeController(null!, provider, hooks));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new SelectionRangeController(DocumentUri, null!, hooks));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new SelectionRangeController(DocumentUri, provider, null!));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = new SelectionRangeController(
				DocumentUri,
				provider,

				new SelectionRangeControllerHooks
				{
					GetText = null!,
					GetSelection = () => default,
					SetSelection = _ => { },
				}
			)
		);
	}

	public TestContext TestContext { get; set; } = null!;

	private sealed record DocumentRequestRecord(string Text, int Offset);

	private sealed class ScriptedProvider : ISelectionRangeProvider
	{
		internal List<DocumentRequestRecord> Requests { get; } = [];

		internal IReadOnlyList<TextRange> Chain { get; set; } = s_chain;

		internal Exception? Failure { get; set; }

		internal Action? OnAsk { get; set; }

		public Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default)
		{
			Requests.Add(new DocumentRequestRecord(request.DocumentText, request.Offset));
			OnAsk?.Invoke();

			return Failure is { } failure ? Task.FromException<IReadOnlyList<TextRange>>(failure) : Task.FromResult(Chain);
		}
	}

	private sealed class Host
	{
		internal Host()
		{
			Controller = new SelectionRangeController(
				DocumentUri,
				Provider,

				new SelectionRangeControllerHooks
				{
					GetText = () => Text,
					GetSelection = () => Selection,
					SetSelection = range => Selection = range,
					Detach = () => DetachCount++,
				}
			);
		}

		internal ScriptedProvider Provider { get; } = new();

		internal SelectionRangeController Controller { get; }

		internal string Text { get; set; } = Source;

		internal TextRange Selection { get; set; }

		internal int DetachCount { get; private set; }
	}
}
