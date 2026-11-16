using Nickelony.CodeKit.Editor.Diagnostics;
using Nickelony.CodeKit.Text.Diagnostics;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class UnderlineGeometryOptionsTests
{
	[TestMethod]
	public void Default_HoldsTheLayoutThatTheRendererDrawsWithoutOptions()
	{
		UnderlineGeometryOptions options = UnderlineGeometryOptions.Default;

		Assert.AreEqual(1.35, options.SquiggleAmplitude);
		Assert.AreEqual(6.0, options.SquigglePeriod);
		Assert.AreEqual(0.7, options.SquiggleInset);
		Assert.AreEqual(1.0, options.StraightInset);
	}

	[TestMethod]
	[DataRow(DiagnosticSeverity.Error, UnderlineShapeKind.Squiggle)]
	[DataRow(DiagnosticSeverity.Warning, UnderlineShapeKind.Squiggle)]
	[DataRow(DiagnosticSeverity.Information, UnderlineShapeKind.Squiggle)]
	[DataRow(DiagnosticSeverity.Hint, UnderlineShapeKind.Straight)]
	public void DefaultShapeOf_SquigglesEverySeverityButAHint(DiagnosticSeverity severity, UnderlineShapeKind expected)
	{
		Assert.AreEqual(expected, UnderlineGeometryOptions.DefaultShapeOf(severity));
		Assert.AreEqual(expected, UnderlineGeometryOptions.Default.ShapeSelector(severity));
	}

	[TestMethod]
	public void ShapeSelector_AnAssignedDelegate_ChoosesTheShape()
	{
		UnderlineGeometryOptions options = UnderlineGeometryOptions.Default with
		{
			ShapeSelector = severity => severity == DiagnosticSeverity.Error ? UnderlineShapeKind.Straight : UnderlineShapeKind.Squiggle,
		};

		Assert.AreEqual(UnderlineShapeKind.Straight, options.ShapeSelector(DiagnosticSeverity.Error));
		Assert.AreEqual(UnderlineShapeKind.Squiggle, options.ShapeSelector(DiagnosticSeverity.Hint));
	}

	[TestMethod]
	public void ShapeSelector_Null_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => UnderlineGeometryOptions.Default with { ShapeSelector = null! });

	[TestMethod]
	[DataRow(0.0)]
	[DataRow(-1.0)]
	[DataRow(double.NaN)]
	[DataRow(double.PositiveInfinity)]
	public void SquiggleAmplitudeAndPeriod_ThatAreNotFiniteAndPositive_Throw(double value)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnderlineGeometryOptions.Default with { SquiggleAmplitude = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnderlineGeometryOptions.Default with { SquigglePeriod = value });
	}

	[TestMethod]
	[DataRow(double.Epsilon)]
	[DataRow(1e-4)]
	[DataRow(0.9999)]
	public void SquigglePeriod_ShorterThanTheMinimum_Throws(double value) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnderlineGeometryOptions.Default with { SquigglePeriod = value });

	[TestMethod]
	public void SquigglePeriod_AtTheMinimum_IsAccepted()
	{
		Assert.AreEqual(
			UnderlineGeometryOptions.MinSquigglePeriod,
			(UnderlineGeometryOptions.Default with { SquigglePeriod = UnderlineGeometryOptions.MinSquigglePeriod }).SquigglePeriod
		);
	}

	[TestMethod]
	[DataRow(-0.1)]
	[DataRow(double.NaN)]
	[DataRow(double.NegativeInfinity)]
	public void Insets_ThatAreNotFiniteAndNonNegative_Throw(double value)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnderlineGeometryOptions.Default with { SquiggleInset = value });
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => UnderlineGeometryOptions.Default with { StraightInset = value });
	}

	[TestMethod]
	public void Insets_Zero_AreAccepted()
	{
		UnderlineGeometryOptions options = UnderlineGeometryOptions.Default with { SquiggleInset = 0.0, StraightInset = 0.0 };

		Assert.AreEqual(0.0, options.SquiggleInset);
		Assert.AreEqual(0.0, options.StraightInset);
	}
}
