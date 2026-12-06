namespace Nickelony.Repository.Tests;

public sealed partial class PublicSurfaceGuardTests
{
	// A public type that no test project referencing its package names in code, keyed "{project below Nickelony}: {type}", with the test that covers it.
	private static readonly AllowList s_untestedTypes = new(
		"untested public types",
		("CodeKit.Editor: IDocumentFormatterService", "The contract of DocumentFormatterService, whose suites drive the implementation."),
		("CodeKit.Markdown: MarkdownListItemPlan", "An item of a list plan, which the planner suites read through the list plan that holds it."),
		("CodeKit.Markdown: MarkdownTableRowPlan", "A row of a table plan, which the planner suites read through the table plan that holds it."),
		("CodeKit.LanguageFeatures.Controllers: CompletionItemFilter", "A delegate that the completion session kernel takes, which the kernel suites pass as a lambda."),
		("CodeKit.LanguageFeatures.Controllers: CompletionWordLocator", "A delegate that the completion session kernel takes, which the kernel suites pass as a lambda.")
	);
}
