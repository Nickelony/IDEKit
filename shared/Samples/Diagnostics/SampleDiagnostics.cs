using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Diagnostics;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Diagnostics;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Underlines the diagnostics of one editor, which the in-process provider answers after each edit settles
/// or a language server pushes.
/// </summary>
internal static class SampleDiagnostics
{
	/// <param name="editor">The editor whose text the diagnostics underline.</param>
	/// <param name="features">The language features, whose provider or source produces the diagnostics.</param>
	/// <param name="documentUri">The URI of the edited document, which a language server names in each push.</param>
	/// <returns>The controller, or <see langword="null"/> when the features produce no diagnostics.</returns>
	internal static DiagnosticsController? Create(TextEditor editor, SampleLanguageFeatures features, DocumentUri documentUri)
	{
		if (features.Diagnostics is null && features.DiagnosticsSource is null)
			return null;

		return DiagnosticsControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			identityPolicy: SampleDocuments.IdentityPolicy,
			provider: features.Diagnostics,
			source: features.DiagnosticsSource
		);
	}
}
