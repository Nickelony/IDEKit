using System.Reflection;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CompletionTextEditPayloadTests
{
	private const BindingFlags AnyInstanceConstructor = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	[TestMethod]
	public void TheUnion_OffersNoConstructorToAHostCase()
	{
		ConstructorInfo[] constructors = typeof(CompletionTextEditPayload).GetConstructors(AnyInstanceConstructor);

		// A case can derive only inside the assembly. The copy constructor of a record stays protected, and it needs an existing instance.
		Assert.IsTrue(
			constructors.All(constructor =>
				constructor.IsFamilyAndAssembly
				|| (constructor.IsFamily && constructor.GetParameters() is [{ ParameterType: { } copied }] && copied == typeof(CompletionTextEditPayload))
			)
		);

		Assert.IsTrue(constructors.Any(constructor => constructor.IsFamilyAndAssembly && constructor.GetParameters().Length == 0));
	}

	[TestMethod]
	public void TheUnion_HasTheTwoSealedCases()
	{
		Type[] cases =
		[
			.. typeof(CompletionTextEditPayload).Assembly.GetTypes().Where(type => type.BaseType == typeof(CompletionTextEditPayload)),
		];

		Assert.AreSequenceEqual(
			[typeof(CompletionInsertReplaceTextEditPayload), typeof(CompletionRangeTextEditPayload)],
			[.. cases.OrderBy(type => type.Name, StringComparer.Ordinal)]
		);

		Assert.IsTrue(cases.All(type => type.IsSealed));
	}
}
