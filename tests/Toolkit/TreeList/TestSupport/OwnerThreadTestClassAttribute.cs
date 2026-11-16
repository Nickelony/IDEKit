namespace Nickelony.Toolkit.TreeList.Testing;

/// <summary>
/// Marks a test class whose test methods run on one owner thread that every continuation of the test returns to.
/// </summary>
/// <remarks>
/// A test project aliases <c>TestClassAttribute</c> to this attribute, so a class keeps writing <c>[TestClass]</c>
/// and each of its tests runs through <see cref="OwnerThreadTestMethodAttribute"/>.
/// </remarks>
internal sealed class OwnerThreadTestClassAttribute : Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute
{
	/// <inheritdoc/>
	public override TestMethodAttribute? GetTestMethodAttribute(TestMethodAttribute? testMethodAttribute) =>
		new OwnerThreadTestMethodAttribute(testMethodAttribute ?? new TestMethodAttribute());
}
