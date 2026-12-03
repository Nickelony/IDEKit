using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Pushes the diagnostics a test raises, as a language server publishes them, and holds none before the first push.
/// </summary>
internal sealed class FakeDiagnosticsSource : IDiagnosticsSource
{
	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

	public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri) => DiagnosticsSnapshot.Empty;

	internal void Raise(DocumentUri documentUri, IReadOnlyList<Diagnostic> diagnostics, long? version = null) =>
		DiagnosticsChanged?.Invoke(this, new DiagnosticsChangedEventArgs(documentUri, diagnostics, version));
}
