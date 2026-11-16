namespace Nickelony.Testing;

/// <summary>
/// Marks a test class whose test methods run on a fresh STA thread that ends with no WPF window alive.
/// </summary>
/// <remarks>
/// A WPF project aliases <c>STATestClassAttribute</c> to this attribute, so a class keeps writing <c>[STATestClass]</c>
/// and each of its tests runs through <see cref="WpfTestMethodAttribute"/>.
/// </remarks>
internal sealed class WpfTestClassAttribute : Microsoft.VisualStudio.TestTools.UnitTesting.STATestClassAttribute
{
	/// <inheritdoc/>
	public override TestMethodAttribute? GetTestMethodAttribute(TestMethodAttribute? testMethodAttribute) =>
		new WpfTestMethodAttribute(testMethodAttribute ?? new TestMethodAttribute());
}
