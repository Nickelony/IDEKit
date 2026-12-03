using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Covers the diagnostics the editor context reads from the controllers of the open documents.</summary>
[TestClass]
public sealed class ContextDiagnosticsSourceTests
{
	private static readonly DocumentUri s_uri = TestDocumentUris.Of("context-diagnostics.lua");

	[TestMethod]
	public void Constructor_WithoutAPolicy_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new ContextDiagnosticsSource(null!));

	[TestMethod]
	public void GetDiagnostics_WithoutAController_IsEmpty()
	{
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());
		Assert.IsEmpty(source.GetDiagnostics(s_uri, TextLineMap.Build("one")));
	}

	[TestMethod]
	public void GetDiagnostics_NullArguments_Throw()
	{
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		Assert.ThrowsExactly<ArgumentNullException>(() => source.GetDiagnostics(null!, TextLineMap.Build("one")));
		Assert.ThrowsExactly<ArgumentNullException>(() => source.GetDiagnostics(s_uri, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => source.Attach(null!, null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => source.Detach(null!));
	}

	[TestMethod]
	public void GetDiagnostics_AttachedController_ReadsItsDiagnosticsInDocumentOrderWithLinesAndCharacters()
	{
		using var host = new Host();
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		source.Attach(s_uri, host.CreateController());

		host.Push(
			new Diagnostic(DiagnosticSeverity.Warning, "second", new TextRange(4, 3)) { Code = "W2", Source = "lint" },
			new Diagnostic(DiagnosticSeverity.Error, "first", new TextRange(0, 3))
		);

		IReadOnlyList<ContextDiagnostic> read = source.GetDiagnostics(s_uri, TextLineMap.Build(host.Text));

		Assert.HasCount(2, read);
		Assert.AreEqual("first", read[0].Message);
		Assert.AreEqual(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 3)), read[0].Range);
		Assert.AreEqual("second", read[1].Message);
		Assert.AreEqual(DiagnosticSeverity.Warning, read[1].Severity);
		Assert.AreEqual("W2", read[1].Code);
		Assert.AreEqual("lint", read[1].Source);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 3)), read[1].Range);
	}

	[TestMethod]
	public void GetDiagnostics_AnEditThatMovedTheText_ReadsTheShownRangeAndDropsARemovedOne()
	{
		using var host = new Host();
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		source.Attach(s_uri, host.CreateController());

		host.Push(
			new Diagnostic(DiagnosticSeverity.Error, "moved", new TextRange(0, 3)),
			new Diagnostic(DiagnosticSeverity.Error, "removed", new TextRange(4, 3))
		);

		// The editor inserted a line above the text, so the first diagnostic moved down, and the second one's text was deleted.
		host.ShownRanges[0] = new TextRange(4, 3);
		host.ShownRanges[1] = null;
		host.Text = "new\none\ntwo";

		IReadOnlyList<ContextDiagnostic> read = source.GetDiagnostics(s_uri, TextLineMap.Build(host.Text));

		Assert.HasCount(1, read);
		Assert.AreEqual("moved", read[0].Message);
		Assert.AreEqual(new TextPositionRange(new TextPosition(1, 0), new TextPosition(1, 3)), read[0].Range);
	}

	[TestMethod]
	public void GetDiagnostics_ARangeBeyondTheText_IsLeftOut()
	{
		using var host = new Host();
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		source.Attach(s_uri, host.CreateController());
		host.Push(new Diagnostic(DiagnosticSeverity.Error, "stale", new TextRange(50, 3)));

		Assert.IsEmpty(source.GetDiagnostics(s_uri, TextLineMap.Build(host.Text)));
	}

	[TestMethod]
	public void Changed_ForAttachDetachAndAControllerChange_IsRaisedAndStopsAfterDetach()
	{
		using var host = new Host();
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		int raised = 0;

		source.Changed += (_, _) => raised++;

		source.Attach(s_uri, host.CreateController());
		Assert.AreEqual(1, raised);

		// The controller delivers what its source already holds on its first turn.
		host.Push();
		raised = 0;

		host.Push(new Diagnostic(DiagnosticSeverity.Error, "problem", new TextRange(0, 3)));
		Assert.AreEqual(1, raised);

		source.Detach(s_uri);
		Assert.AreEqual(2, raised);

		host.Push(new Diagnostic(DiagnosticSeverity.Error, "after", new TextRange(0, 3)));

		Assert.AreEqual(2, raised);
		Assert.IsEmpty(source.GetDiagnostics(s_uri, TextLineMap.Build(host.Text)));

		source.Detach(s_uri);
		Assert.AreEqual(2, raised);
	}

	[TestMethod]
	public void Attach_AnotherControllerForTheDocument_ReplacesTheFirst()
	{
		using var first = new Host();
		using var second = new Host();
		using var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		source.Attach(s_uri, first.CreateController());
		first.Push(new Diagnostic(DiagnosticSeverity.Error, "first", new TextRange(0, 3)));

		source.Attach(s_uri, second.CreateController());
		second.Push(new Diagnostic(DiagnosticSeverity.Hint, "second", new TextRange(0, 3)));

		IReadOnlyList<ContextDiagnostic> read = source.GetDiagnostics(s_uri, TextLineMap.Build(second.Text));

		Assert.HasCount(1, read);
		Assert.AreEqual("second", read[0].Message);
	}

	[TestMethod]
	public void Dispose_DetachesEveryController()
	{
		using var host = new Host();
		var source = new ContextDiagnosticsSource(new DocumentIdentityPolicy());

		int raised = 0;

		source.Attach(s_uri, host.CreateController());
		source.Changed += (_, _) => raised++;
		source.Dispose();

		host.Push(new Diagnostic(DiagnosticSeverity.Error, "problem", new TextRange(0, 3)));

		Assert.AreEqual(0, raised);
		Assert.IsEmpty(source.GetDiagnostics(s_uri, TextLineMap.Build(host.Text)));
	}

	private sealed class PushSource : IDiagnosticsSource
	{
		public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

		public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri) => DiagnosticsSnapshot.Empty;

		internal void Raise(IReadOnlyList<Diagnostic> diagnostics) =>
			DiagnosticsChanged?.Invoke(this, new DiagnosticsChangedEventArgs(s_uri, diagnostics, version: null));
	}

	/// <summary>Owns the dispatcher, the pushed source and the editor hooks one controller test drives.</summary>
	private sealed class Host : IDisposable
	{
		private readonly FakePumpedDispatcher _dispatcher = new(installSynchronizationContext: true);
		private readonly PushSource _source = new();

		private IReadOnlyList<Diagnostic> _pushed = [];

		internal string Text { get; set; } = "one\ntwo";

		internal Dictionary<int, TextRange?> ShownRanges { get; } = [];

		internal DiagnosticsController CreateController()
		{
			return new(
				documentUri: s_uri,
				identityPolicy: new DocumentIdentityPolicy(),
				provider: null,
				source: _source,

				hooks: new DiagnosticsControllerHooks
				{
					GetText = () => Text,
					ShowDiagnostics = _ => { },
					GetShownRange = index => ShownRanges.TryGetValue(index, out TextRange? range) ? range : _pushed[index].Range,
				},

				dispatcher: _dispatcher
			);
		}

		internal void Push(params Diagnostic[] diagnostics)
		{
			_pushed = diagnostics;
			_source.Raise(diagnostics);
			_dispatcher.PumpUntilIdle();
		}

		public void Dispose() => _dispatcher.Dispose();
	}
}
