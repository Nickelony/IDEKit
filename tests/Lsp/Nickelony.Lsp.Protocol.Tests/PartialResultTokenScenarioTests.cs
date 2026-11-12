using System.Reflection;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class PartialResultTokenScenarioTests
{
	[TestMethod]
	public void ARequestRecord_TakesItsPartialResultTokenAsAnInitMember_NeverAsAPositionalParameter()
	{
		string[] violations =
		[
			.. typeof(LspMethodNames)
				.Assembly.GetExportedTypes()
				.Where(type => type.GetProperty("PartialResultToken", BindingFlags.Public | BindingFlags.Instance) is not null)
				.Where(type =>
					type.GetConstructors().Any(constructor => constructor.GetParameters().Any(parameter => parameter.Name == "PartialResultToken"))
				)
				.Select(type => type.FullName!)
				.Order(StringComparer.Ordinal),
		];

		Assert.IsEmpty(violations, "Records with a positional partial-result token: " + string.Join(", ", violations));
	}
}
