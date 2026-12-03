using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Owns a <see cref="DocumentSymbolController"/> over a scripted provider and a pumped dispatcher, for the features
/// that read its symbols.
/// </summary>
/// <remarks>
/// The default text holds two top-level functions, <c>f</c> with a nested <c>inner</c> and a plain <c>g</c>,
/// whose symbols the provider answers. The nested symbol spans two lines.
/// </remarks>
internal sealed class DocumentSymbolControllerTestHost : IDisposable
{
	internal const string Text = "-- header\nfunction f()\n  local inner = 1\n  return inner\nend\nfunction g()\n  return 2\nend\n";

	internal DocumentSymbolControllerTestHost()
	{
		Inner = Symbol("inner", Text.IndexOf("local inner", StringComparison.Ordinal), Text.IndexOf("\nend\nfunction g", StringComparison.Ordinal));

		F = new DocumentSymbol(
			"f",
			DocumentSymbolKind.Function,
			TextRange.FromBounds(Text.IndexOf("function f", StringComparison.Ordinal), Text.IndexOf("end\n", StringComparison.Ordinal) + 3)
		)
		{
			Children = [Inner],
		};

		G = Symbol("g", Text.IndexOf("function g", StringComparison.Ordinal), Text.Length - 1);

		Provider = new RecordingDocumentSymbolProvider(F, G);

		Controller = new DocumentSymbolController(
			documentUri: TestDocumentUris.Of("symbols-host.lua"),
			Provider,
			hooks: new DocumentSymbolControllerHooks(GetText: () => Text),
			Dispatcher,

			options: DocumentSymbolControllerOptions.Default with
			{
				DebounceDelay = TimeSpan.Zero,
			}
		);

		Dispatcher.PumpUntil(() => Controller.Snapshot.Symbols.Count > 0);
	}

	internal FakePumpedDispatcher Dispatcher { get; } = new(installSynchronizationContext: true);

	internal RecordingDocumentSymbolProvider Provider { get; }

	internal DocumentSymbolController Controller { get; }

	internal DocumentSymbol F { get; }

	internal DocumentSymbol Inner { get; }

	internal DocumentSymbol G { get; }

	/// <summary>
	/// Returns the offset of the first occurrence of <paramref name="marker"/> in <see cref="Text"/>.
	/// </summary>
	internal static int OffsetOf(string marker) => Text.IndexOf(marker, StringComparison.Ordinal);

	public void Dispose()
	{
		Controller.Dispose();
		Dispatcher.Dispose();
	}

	private static DocumentSymbol Symbol(string name, int start, int end) => new(name, DocumentSymbolKind.Function, TextRange.FromBounds(start, end));
}
