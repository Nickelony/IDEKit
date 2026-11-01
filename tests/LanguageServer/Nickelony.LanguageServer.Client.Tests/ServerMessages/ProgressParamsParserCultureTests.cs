using System.Globalization;
using System.Text.Json;

namespace Nickelony.LanguageServer.Client.Tests;

/// <summary>
/// Covers that the progress parser spells a numeric token and a percentage with the invariant culture under cultures whose number formatting
/// differs from it.
/// </summary>
[TestClass]
public sealed class ProgressParamsParserCultureTests
{
	// The invariant culture, a decimal comma, a negative sign of its own script, a minus sign that is not the hyphen, and a culture whose case
	// mapping differs from the invariant one.
	[TestMethod]
	[DataRow("")]
	[DataRow("de-DE")]
	[DataRow("fa-IR")]
	[DataRow("ar-SA")]
	[DataRow("sv-SE")]
	[DataRow("tr-TR")]
	public void TryParse_UnderACulture_ReadsTheTokenAndPercentageAsInvariantText(string cultureName)
	{
		using var document = JsonDocument.Parse("""{"token":-123456789012,"value":{"kind":"report","message":"m","percentage":99}}""");

		CultureInfo originalCulture = CultureInfo.CurrentCulture;
		CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

		try
		{
			// The test thread owns the culture for the duration of the parse and gets its own back, so no other test sees the change.
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(cultureName);
			CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(cultureName);

			Assert.IsTrue(ProgressParamsParser.TryParse(document.RootElement, out ProgressParams? progress));

			Assert.AreEqual(
				"-123456789012|report|99",
				string.Join("|", progress.Token, progress.Value.Kind, progress.Value.Percentage?.ToString(CultureInfo.InvariantCulture))
			);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUiCulture;
		}
	}
}
