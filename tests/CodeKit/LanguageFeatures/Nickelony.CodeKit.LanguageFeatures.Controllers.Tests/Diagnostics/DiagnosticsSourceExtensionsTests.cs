using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Testing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class DiagnosticsSourceExtensionsTests
{
	private static readonly Diagnostic s_error = new(DiagnosticSeverity.Error, "error", new TextRange(0, 1));
	private static readonly Diagnostic s_warning = new(DiagnosticSeverity.Warning, "warning", new TextRange(2, 1));

	[TestMethod]
	public void Subscribe_DeliversTheCurrentDiagnosticsFirst_ThenEachUpdateOfTheDocument_OnTheDispatcher()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		var source = new RecordingDiagnosticsSource();

		source.Current[TestDocumentUris.Of("a.lua")] = [s_error];
		List<IReadOnlyList<Diagnostic>> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of("a.lua"),
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (diagnostics, _) => delivered.Add(diagnostics)
		);

		// Nothing runs on the caller's turn: the deliveries wait for the dispatcher.
		Assert.IsEmpty(delivered);
		dispatcher.PumpUntilIdle();
		Assert.AreSequenceEqual([s_error], [.. delivered.Single()]);

		source.Raise(TestDocumentUris.Of("b.lua"), [s_warning]);
		source.Raise(TestDocumentUris.Of("a.lua"), [s_warning]);

		dispatcher.PumpUntilIdle();

		Assert.HasCount(2, delivered);
		Assert.AreSequenceEqual([s_warning], [.. delivered[1]]);
	}

	[TestMethod]
	public void Subscribe_UpdateRaisedWhileTheCurrentSetIsRead_IsNotReplacedByTheOlderCurrentSet()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		DocumentUri documentUri = TestDocumentUris.Of("a.lua");
		var source = new RecordingDiagnosticsSource();

		source.Current[documentUri] = [s_error];

		// A source that works on a pool thread raises the newer set after the subscription read the older one and before it started.
		source.AfterRead = () => source.Raise(documentUri, [s_warning]);

		List<IReadOnlyList<Diagnostic>> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri,
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (diagnostics, _) => delivered.Add(diagnostics)
		);

		dispatcher.PumpUntilIdle();

		Assert.HasCount(1, delivered);
		Assert.AreSequenceEqual([s_warning], [.. delivered[0]]);
	}

	[TestMethod]
	public void Subscribe_DeliversTheVersionOfTheCurrentSetFirstAndThenThatOfEachUpdate()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		var source = new RecordingDiagnosticsSource();

		source.Current[TestDocumentUris.Of("a.lua")] = [s_error];
		source.Versions[TestDocumentUris.Of("a.lua")] = 4;

		List<(IReadOnlyList<Diagnostic> Diagnostics, long? Version)> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of("a.lua"),
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (diagnostics, version) => delivered.Add((diagnostics, version))
		);

		source.Raise(TestDocumentUris.Of("a.lua"), [s_warning], version: 5);
		source.Raise(TestDocumentUris.Of("a.lua"), [], version: null);

		dispatcher.PumpUntilIdle();

		Assert.AreSequenceEqual([4, 5, null], [.. delivered.Select(update => update.Version)]);
		Assert.AreSequenceEqual([s_warning], [.. delivered[1].Diagnostics]);
	}

	[TestMethod]
	public void Subscribe_UnderACaseSensitivePolicy_KeepsTheTwoSpellingsOfAPathApart()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		var source = new RecordingDiagnosticsSource();

		List<IReadOnlyList<Diagnostic>> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), "A.lua")),
			identityPolicy: new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseSensitive },
			dispatcher,
			onChanged: (diagnostics, _) => delivered.Add(diagnostics)
		);

		source.Raise(TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), "a.lua")), [s_error]);
		dispatcher.PumpUntilIdle();

		// Only the delivery of the diagnostics the source held when the subscription began arrives.
		Assert.HasCount(1, delivered);
		Assert.IsEmpty(delivered[0]);
	}

	[TestMethod]
	public void Subscribe_WithoutAPolicy_Throws()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new RecordingDiagnosticsSource().Subscribe(
				documentUri: TestDocumentUris.Of("a.lua"),
				identityPolicy: null!,
				dispatcher,
				onChanged: static (_, _) => { }
			)
		);
	}

	[TestMethod]
	public void Subscribe_MatchesTheDocumentThroughTheComparer()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		var source = new RecordingDiagnosticsSource();

		List<IReadOnlyList<Diagnostic>> delivered = [];

		using IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), "A.lua")),
			identityPolicy: new DocumentIdentityPolicy { DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive },
			dispatcher,
			onChanged: (diagnostics, _) => delivered.Add(diagnostics)
		);

		source.Raise(TestDocumentUris.Of(Path.Combine(Path.GetTempPath(), "a.lua")), [s_error]);
		dispatcher.PumpUntilIdle();

		Assert.HasCount(2, delivered);
	}

	[TestMethod]
	public void Dispose_DropsAnUpdateThatWasPostedBeforeIt_AndUnsubscribes()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		var source = new RecordingDiagnosticsSource();

		List<IReadOnlyList<Diagnostic>> delivered = [];

		IDisposable subscription = source.Subscribe(
			documentUri: TestDocumentUris.Of("a.lua"),
			identityPolicy: new DocumentIdentityPolicy(),
			dispatcher,
			onChanged: (diagnostics, _) => delivered.Add(diagnostics)
		);

		source.Raise(TestDocumentUris.Of("a.lua"), [s_error]);
		subscription.Dispose();
		dispatcher.PumpUntilIdle();

		Assert.IsEmpty(delivered);
		Assert.AreEqual(0, source.HandlerCount);
	}

	[TestMethod]
	public void Subscribe_WhenTheCurrentReadThrows_RemovesItsHandlerAndRethrows()
	{
		using var dispatcher = new FakePumpedDispatcher(installSynchronizationContext: false);
		var source = new RecordingDiagnosticsSource { ReadFailure = new InvalidOperationException("The source failed.") };

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			source.Subscribe(
				documentUri: TestDocumentUris.Of("a.lua"),
				identityPolicy: new DocumentIdentityPolicy(),
				dispatcher,
				onChanged: static (_, _) => { }
			)
		);

		Assert.AreEqual(0, source.HandlerCount);
	}

	private sealed class RecordingDiagnosticsSource : IDiagnosticsSource
	{
		public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

		internal Dictionary<DocumentUri, IReadOnlyList<Diagnostic>> Current { get; } = [];

		internal Exception? ReadFailure { get; init; }

		internal Dictionary<DocumentUri, long> Versions { get; } = [];

		internal int HandlerCount => DiagnosticsChanged?.GetInvocationList().Length ?? 0;

		internal Action? AfterRead { get; set; }

		public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri)
		{
			if (ReadFailure is { } failure)
				throw failure;

			var snapshot = new DiagnosticsSnapshot(
				Current.TryGetValue(documentUri, out IReadOnlyList<Diagnostic>? diagnostics) ? diagnostics : [],
				Versions.TryGetValue(documentUri, out long version) ? version : null
			);

			AfterRead?.Invoke();

			return snapshot;
		}

		internal void Raise(DocumentUri documentUri, IReadOnlyList<Diagnostic> diagnostics, long? version = null) =>
			DiagnosticsChanged?.Invoke(this, new DiagnosticsChangedEventArgs(documentUri, diagnostics, version));
	}
}
