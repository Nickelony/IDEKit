using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class BreadcrumbsControllerTests
{
	[TestMethod]
	public void Creation_OverSymbolsThatAlreadyArrived_ShowsNothingUntilTheCaretMoves()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		Assert.IsEmpty(shown.Paths);
	}

	[TestMethod]
	public void HandleCaretMoved_InsideANestedSymbol_ShowsTheChain()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("local inner"));

		IReadOnlyList<DocumentSymbolPathSegment> path = Assert.ContainsSingle(shown.Paths);
		Assert.AreSequenceEqual([host.F, host.Inner], [.. path.Select(segment => segment.Symbol)]);
	}

	[TestMethod]
	public void HandleCaretMoved_WithinTheSameChain_ShowsNothingNew()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("local inner"));
		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("local inner") + 3);

		Assert.HasCount(1, shown.Paths);
	}

	[TestMethod]
	public void HandleCaretMoved_OutOfEverySymbol_ShowsAnEmptyPath()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("return 2"));
		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("-- header"));

		Assert.HasCount(2, shown.Paths);
		Assert.IsEmpty(shown.Paths[1]);
	}

	[TestMethod]
	public void SymbolsChanged_RecomputesThePathOfTheCaret()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("return 2"));

		DocumentSymbol replacement = new("g2", DocumentSymbolKind.Function, host.G.Range);
		host.Provider.Symbols = [replacement];
		host.Controller.HandleTextChanged();
		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));
		host.Dispatcher.PumpUntil(() => shown.Paths.Count == 2);

		Assert.AreSame(replacement, shown.Paths[1][0].Symbol);
	}

	[TestMethod]
	public void Pick_SymbolWithANameRange_MovesTheCaretToTheName()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		var withName = new DocumentSymbol(
			name: "n",
			kind: DocumentSymbolKind.Function,
			range: TextRange.FromBounds(5, 50),
			selectionRange: TextRange.FromBounds(9, 10)
		);

		Assert.IsTrue(shown.Controller.Pick(withName));
		Assert.AreEqual(TextRange.FromBounds(9, 10), Assert.ContainsSingle(shown.Moves));
	}

	[TestMethod]
	public void Pick_BetweenAnEditAndTheAnswerToIt_MovesNothingBecauseTheOffsetsAddressTextThatIsGone()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		var target = new DocumentSymbol(
			name: "n",
			kind: DocumentSymbolKind.Function,
			range: TextRange.FromBounds(5, 50),
			selectionRange: TextRange.FromBounds(9, 10)
		);

		host.Controller.HandleTextChanged();

		Assert.IsFalse(shown.Controller.Pick(target));
		Assert.IsEmpty(shown.Moves);

		host.Dispatcher.Advance(TimeSpan.FromMilliseconds(1.0));
		host.Dispatcher.PumpUntil(() => host.Controller.IsSnapshotCurrent);

		Assert.IsTrue(shown.Controller.Pick(target));
		Assert.AreEqual(TextRange.FromBounds(9, 10), Assert.ContainsSingle(shown.Moves));
	}

	[TestMethod]
	public void Pick_SymbolWithoutARange_MovesNothing()
	{
		using var host = new DocumentSymbolControllerTestHost();
		using var shown = new Shown(host);

		Assert.IsFalse(shown.Controller.Pick(new DocumentSymbol("n", DocumentSymbolKind.Namespace)));
		Assert.IsEmpty(shown.Moves);
	}

	[TestMethod]
	public void Dispose_StopsFollowingTheSymbols_AndCallsDetachOnce()
	{
		using var host = new DocumentSymbolControllerTestHost();
		var shown = new Shown(host);

		shown.Controller.Dispose();
		shown.Controller.Dispose();

		shown.Controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("return 2"));

		Assert.IsEmpty(shown.Paths);
		Assert.AreEqual(1, shown.DetachCount);
	}

	[TestMethod]
	public void HookThatThrows_IsContained()
	{
		using var host = new DocumentSymbolControllerTestHost();

		using var controller = new BreadcrumbsController(
			host.Controller,
			new BreadcrumbsControllerHooks(ShowSegments: _ => throw new InvalidOperationException("boom"), MoveCaretTo: _ => { })
		);

		controller.HandleCaretMoved(DocumentSymbolControllerTestHost.OffsetOf("return 2"));
	}

	[TestMethod]
	public void Creation_NullArguments_Throw()
	{
		using var host = new DocumentSymbolControllerTestHost();
		var hooks = new BreadcrumbsControllerHooks(_ => { }, _ => { });

		Assert.ThrowsExactly<ArgumentNullException>(() => new BreadcrumbsController(null!, hooks));
		Assert.ThrowsExactly<ArgumentNullException>(() => new BreadcrumbsController(host.Controller, default));
	}

	private sealed class Shown : IDisposable
	{
		internal Shown(DocumentSymbolControllerTestHost host)
		{
			Controller = new BreadcrumbsController(
				host.Controller,
				new BreadcrumbsControllerHooks(Paths.Add, Moves.Add, Detach: () => DetachCount++)
			);
		}

		internal BreadcrumbsController Controller { get; }

		internal List<IReadOnlyList<DocumentSymbolPathSegment>> Paths { get; } = [];

		internal List<TextRange> Moves { get; } = [];

		internal int DetachCount { get; private set; }

		public void Dispose() => Controller.Dispose();
	}
}
