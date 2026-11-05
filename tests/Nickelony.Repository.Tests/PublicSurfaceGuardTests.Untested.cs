namespace Nickelony.Repository.Tests;

public sealed partial class PublicSurfaceGuardTests
{
	// A public type that no test project referencing its package names in code, keyed "{project below Nickelony}: {type}", with the test that covers it.
	private static readonly AllowList s_untestedTypes = new(
		"untested public types",
		("CodeKit.Editor.Avalonia: IAutoClosingService", "The contract of AutoClosingService, whose suites drive the implementation."),
		("CodeKit.Editor.Avalonia: ILineCommentService", "The contract of LineCommentService, whose suites drive the implementation."),
		("CodeKit.Editor.Avalonia: IDocumentFormatterService", "The contract of DocumentFormatterService, whose suites drive the implementation."),
		("CodeKit.Editor.Wpf: IAutoClosingService", "The contract of AutoClosingService, whose suites drive the implementation."),
		("CodeKit.Editor.Wpf: ILineCommentService", "The contract of LineCommentService, whose suites drive the implementation."),
		("CodeKit.Editor.Wpf: IDocumentFormatterService", "The contract of DocumentFormatterService, whose suites drive the implementation."),
		("Toolkit.KeyBindings: IKeyBindingService", "The contract of KeyBindingService, whose suites drive the implementation."),
		("CodeKit.Text: ITextEditVersionSource", "The read half of ITextEditVersionTarget, which TextEditTargetVersionContractTests pins."),

		(
			"CodeKit.Markdown: MarkdownInlinePlan",
			"The base of the inline plans, which the planner suites read through the derived plan that each case produces."
		),

		("CodeKit.Markdown: MarkdownListItemPlan", "An item of a list plan, which the planner suites read through the list plan that holds it."),
		("CodeKit.Markdown: MarkdownTableRowPlan", "A row of a table plan, which the planner suites read through the table plan that holds it."),

		(
			"Lsp.Protocol: CompletionProviderCapability",
			"A member of ServerCapabilities, read by ServerCapabilitiesTests through the capabilities that a server answers."
		),

		(
			"Lsp.Protocol: ExecuteCommandProviderCapability",
			"A member of ServerCapabilities, read by NegotiatedServerCapabilitiesConversionTests through the capabilities that a server answers."
		),

		(
			"Lsp.Protocol: SignatureHelpProviderCapability",
			"A member of ServerCapabilities, read by ServerCapabilitiesTests through the capabilities that a server answers."
		),

		(
			"Lsp.Protocol: SemanticTokensLegendPayload",
			"A part of the semantic-tokens capability, read by ServerCapabilitiesTests through the capabilities that a server answers."
		)
	);
}
