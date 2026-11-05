using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Testing;

/// <summary>Holds the diagnostic-mapping scenario that the language packages each run against their own word rule.</summary>
internal static class DiagnosticMappingTestHelpers
{
	/// <summary>
	/// Publishes one diagnostic whose range ends before it starts over the text <c>a{character}b</c>, so the mapping falls back to the word anchored
	/// at the range start, and returns the diagnostic that the mapping produced.
	/// </summary>
	/// <param name="mapAsync">
	/// Delivers the content, the range and the message through the transport of the language and returns the mapped diagnostics.
	/// </param>
	/// <param name="character">The character between the two letters, which extends the word to the left only when the word rule counts it.</param>
	/// <returns>
	/// The only mapped diagnostic. Its range starts at the first letter when the rule counts <paramref name="character"/> as part of a word,
	/// and at the last letter otherwise.
	/// </returns>
	internal static async Task<Diagnostic> MapAnchoredAtTheLastLetterAsync(
		Func<string, RangePayload, string, Task<IReadOnlyList<Diagnostic>>> mapAsync,
		char character
	)
	{
		ArgumentNullException.ThrowIfNull(mapAsync);

		IReadOnlyList<Diagnostic> diagnostics = await mapAsync(
				$"a{character}b",
				new RangePayload(new PositionPayload(0, 2), new PositionPayload(0, 1)),
				"Warning."
			)
			.ConfigureAwait(false);

		Assert.HasCount(1, diagnostics);

		return diagnostics[0];
	}
}
