using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.Lsp.Provider;

/// <summary>Maps the diagnostic tags between the protocol and the shared <see cref="DiagnosticTags"/> flags.</summary>
/// <remarks>
/// The mapping is explicit instead of a cast, so a tag the library does not define is ignored and never reaches
/// the editor as an undefined flag.
/// </remarks>
internal static class DiagnosticTagConversion
{
	/// <summary>Resolves the protocol tags of a diagnostic to the shared flags.</summary>
	/// <param name="tags">The protocol tags, or <see langword="null"/> when the server sent none.</param>
	/// <returns>The flags of the tags the library defines; <see cref="DiagnosticTags.None"/> for none.</returns>
	internal static DiagnosticTags FromProtocol(IReadOnlyList<Protocol.DiagnosticTag>? tags)
	{
		DiagnosticTags result = DiagnosticTags.None;

		if (tags is null)
			return result;

		foreach (Protocol.DiagnosticTag tag in tags)
		{
			result |= tag switch
			{
				Protocol.DiagnosticTag.Unnecessary => DiagnosticTags.Unnecessary,
				Protocol.DiagnosticTag.Deprecated => DiagnosticTags.Deprecated,
				_ => DiagnosticTags.None,
			};
		}

		return result;
	}
}
