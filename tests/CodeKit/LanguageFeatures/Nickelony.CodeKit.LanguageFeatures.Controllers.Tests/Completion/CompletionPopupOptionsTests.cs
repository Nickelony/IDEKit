using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Pins the documented defaults and the assignment-time validation of the completion popup options.</summary>
[TestClass]
public sealed class CompletionPopupOptionsTests
{
	[TestMethod]
	public void Default_PinsDocumentedValues()
	{
		CompletionPopupOptions options = CompletionPopupOptions.Default;

		// The documented defaults are pinned, so a changed option default fails here.
		Assert.AreEqual(420.0, options.MinWidth);
		Assert.AreEqual(920.0, options.MaxWidth);
		Assert.AreEqual(300.0, options.MaxHeight);
		Assert.IsTrue(options.DismissWhenEmpty);
	}

	[TestMethod]
	[DataRow("MaxHeight", -1.0)]
	[DataRow("MinWidth", -1.0)]
	[DataRow("MaxWidth", -1.0)]
	public void NegativeValue_IsRejectedAtAssignment(string propertyName, double value)
	{
		// The options validate themselves, so the offending assignment fails before a controller exists.
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AssignNumericOption(propertyName, value));
		Assert.AreEqual(propertyName, exception.ParamName);
	}

	[TestMethod]
	public void NonFiniteValue_IsRejectedAtAssignment()
	{
		ArgumentOutOfRangeException minWidthException = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CompletionPopupOptions.Default with
			{
				MinWidth = double.NaN,
			}
		);

		Assert.AreEqual("MinWidth", minWidthException.ParamName);

		ArgumentOutOfRangeException maxHeightException = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CompletionPopupOptions.Default with
			{
				MaxHeight = double.PositiveInfinity,
			}
		);

		Assert.AreEqual("MaxHeight", maxHeightException.ParamName);
	}

	[TestMethod]
	public void Validate_DefaultOptions_Passes() => CompletionPopupOptions.Default.Validate("options");

	[TestMethod]
	public void Validate_MaximumWidthBelowTheMinimumWidth_ThrowsTheNamedParameter()
	{
		CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 900, MaxWidth = 899 };

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.Validate("presentation"));

		Assert.AreEqual("presentation", exception.ParamName);
	}

	[TestMethod]
	public void Validate_MaximumWidthEqualToTheMinimumWidth_Passes()
	{
		CompletionPopupOptions options = CompletionPopupOptions.Default with { MinWidth = 400, MaxWidth = 400 };
		options.Validate("options");
	}

	private static CompletionPopupOptions AssignNumericOption(string propertyName, double value)
	{
		return propertyName switch
		{
			"MinWidth" => CompletionPopupOptions.Default with { MinWidth = value },
			"MaxWidth" => CompletionPopupOptions.Default with { MaxWidth = value },
			"MaxHeight" => CompletionPopupOptions.Default with { MaxHeight = value },
			_ => throw new ArgumentOutOfRangeException(nameof(propertyName), propertyName, "No numeric option has this name."),
		};
	}
}
