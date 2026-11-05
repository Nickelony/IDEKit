using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Pins the documented defaults and the assignment-time validation of the completion window options.</summary>
[TestClass]
public sealed class CompletionWindowOptionsTests
{
	[TestMethod]
	public void Default_PinsDocumentedValues()
	{
		CompletionWindowOptions options = CompletionWindowOptions.Default;

		// The documented defaults are pinned, so a changed option default fails here.
		Assert.AreEqual(420.0, options.MinWidth);
		Assert.AreEqual(920.0, options.MaxWidth);
		Assert.AreEqual(300.0, options.MaxHeight);
		Assert.IsTrue(options.PreventActivation);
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
			CompletionWindowOptions.Default with
			{
				MinWidth = double.NaN,
			}
		);

		Assert.AreEqual("MinWidth", minWidthException.ParamName);

		ArgumentOutOfRangeException maxHeightException = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CompletionWindowOptions.Default with
			{
				MaxHeight = double.PositiveInfinity,
			}
		);

		Assert.AreEqual("MaxHeight", maxHeightException.ParamName);
	}

	[TestMethod]
	public void Validate_DefaultOptions_Passes() => CompletionWindowOptions.Default.Validate("options");

	[TestMethod]
	public void Validate_MaximumWidthBelowTheMinimumWidth_ThrowsTheNamedParameter()
	{
		CompletionWindowOptions options = CompletionWindowOptions.Default with
		{
			MinWidth = 900,
			MaxWidth = 899,
		};

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => options.Validate("presentation"));

		Assert.AreEqual("presentation", exception.ParamName);
	}

	[TestMethod]
	public void Validate_MaximumWidthEqualToTheMinimumWidth_Passes()
	{
		CompletionWindowOptions options = CompletionWindowOptions.Default with { MinWidth = 400, MaxWidth = 400 };
		options.Validate("options");
	}

	private static CompletionWindowOptions AssignNumericOption(string propertyName, double value)
	{
		return propertyName switch
		{
			"MinWidth" => CompletionWindowOptions.Default with { MinWidth = value },
			"MaxWidth" => CompletionWindowOptions.Default with { MaxWidth = value },
			"MaxHeight" => CompletionWindowOptions.Default with { MaxHeight = value },
			_ => throw new ArgumentOutOfRangeException(nameof(propertyName), propertyName, "No numeric option has this name."),
		};
	}
}
