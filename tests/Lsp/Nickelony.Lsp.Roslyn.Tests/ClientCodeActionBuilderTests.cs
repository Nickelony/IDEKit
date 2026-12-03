using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Covers the actions that the client offers for the commands of the Roslyn language server that only the client
/// can run.
/// </summary>
[TestClass]
public sealed class ClientCodeActionBuilderTests
{
	private const string DocumentUri = "file:///C:/ws/Probe.cs";

	// The code action of the response as the provider hands it to the profile: the title, the kind and the command with its arguments.
	private static ClientCodeActionCommand Action(string title)
	{
		CodeActionPayload action = RoslynCodeActionTestHelpers.Response(DocumentUri).Actions.Single(candidate => candidate.Title == title);
		CommandPayload command = action.Command.GetValueOrDefault();

		return new ClientCodeActionCommand(title, Kind: action.Kind, Name: command.Command ?? string.Empty, Arguments: command.Arguments ?? []);
	}

	[TestMethod]
	public void Build_ForTheNestedMenu_GroupsTheActionsByTheirPathIntoSubmenus()
	{
		ClientCodeAction menu = Assert.ContainsSingle(ClientCodeActionBuilder.Build(Action(RoslynCodeActionTestHelpers.NestedMenuTitle))!);

		Assert.AreEqual("Suppress or configure issues", menu.Title);
		Assert.AreEqual("quickfix", menu.Kind);
		Assert.AreSequenceEqual(["Suppress CS0168", "Configure CS0168 severity"], menu.Children.Select(child => child.Title));

		ClientCodeAction suppress = menu.Children[0];
		ClientCodeAction configure = menu.Children[1];

		Assert.AreSequenceEqual(["in Source", "Fix All: in Source"], suppress.Children.Select(child => child.Title));
		Assert.AreSequenceEqual(["None", "Error"], configure.Children.Select(child => child.Title));
		Assert.AreSequenceEqual(["Document", "Project"], suppress.Children[1].Children.Select(child => child.Title));
	}

	[TestMethod]
	public void Build_ForANestedAction_ResolvesItThroughCodeActionResolveWithItsOwnData()
	{
		ClientCodeAction menu = Assert.ContainsSingle(ClientCodeActionBuilder.Build(Action(RoslynCodeActionTestHelpers.NestedMenuTitle))!);
		ClientCodeAction error = menu.Children[1].Children[1];

		Assert.AreEqual("Error", error.Title);
		Assert.AreEqual("codeAction/resolve", error.ResolveMethod);

		JsonElement parameters = error.ResolveParameters!.Value;

		Assert.AreEqual("Error", parameters.GetProperty("title").GetString());
		Assert.AreEqual("quickfix", parameters.GetProperty("kind").GetString());
		Assert.IsFalse(parameters.TryGetProperty("scope", out _));

		JsonElement path = parameters.GetProperty("data").GetProperty("CodeActionPath");

		Assert.AreSequenceEqual(
			["Suppress or configure issues", "Configure CS0168 severity", "Error"],
			path.EnumerateArray().Select(segment => segment.GetString())
		);
	}

	[TestMethod]
	public void Build_ForAFixAllAction_OffersOneActionForEachScopeAndResolvesItThroughResolveFixAll()
	{
		ClientCodeAction fixAll = Assert.ContainsSingle(ClientCodeActionBuilder.Build(Action(RoslynCodeActionTestHelpers.FixAllTitle))!);

		Assert.AreEqual("Fix All: Remove unused variable", fixAll.Title);
		Assert.IsNull(fixAll.ResolveParameters);

		Assert.AreSequenceEqual(
			["Document", "Project", "Solution", "Containing member", "Containing type"],
			fixAll.Children.Select(scope => scope.Title)
		);

		ClientCodeAction containingMember = fixAll.Children[3];

		Assert.AreEqual("codeAction/resolveFixAll", containingMember.ResolveMethod);

		JsonElement parameters = containingMember.ResolveParameters!.Value;

		Assert.AreEqual("ContainingMember", parameters.GetProperty("scope").GetString());
		Assert.AreEqual("Fix All: Remove unused variable", parameters.GetProperty("title").GetString());
		Assert.AreEqual(5, parameters.GetProperty("data").GetProperty("FixAllFlavors").GetArrayLength());
	}

	[TestMethod]
	public void Build_ForAnotherCommand_OffersNothing()
	{
		JsonElement empty = JsonSerializer.SerializeToElement(new { });

		Assert.IsNull(
			ClientCodeActionBuilder.Build(new ClientCodeActionCommand(Title: "Other", Kind: null, Name: "some.other.command", Arguments: [empty]))
		);
	}

	[TestMethod]
	public void Build_ForACommandWithoutTheDataTheServerSends_OffersNothing()
	{
		static ClientCodeActionCommand With(string command, params JsonElement[] arguments) => new(Title: "Menu", Kind: null, Name: command, arguments);

		JsonElement empty = JsonSerializer.SerializeToElement(new { });
		JsonElement noScopes = JsonSerializer.SerializeToElement(new { FixAllFlavors = Array.Empty<string>() });
		JsonElement text = JsonSerializer.SerializeToElement("text");

		Assert.IsNull(ClientCodeActionBuilder.Build(With(ClientCodeActionBuilder.NestedCommandName)));
		Assert.IsNull(ClientCodeActionBuilder.Build(With(ClientCodeActionBuilder.NestedCommandName, text)));
		Assert.IsNull(ClientCodeActionBuilder.Build(With(ClientCodeActionBuilder.NestedCommandName, empty)));
		Assert.IsNull(ClientCodeActionBuilder.Build(With(ClientCodeActionBuilder.FixAllCommandName, empty)));
		Assert.IsNull(ClientCodeActionBuilder.Build(With(ClientCodeActionBuilder.FixAllCommandName, noScopes)));
	}
}
