using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Roslyn;

/// <summary>
/// Builds the actions that the client offers for the code actions whose commands the Roslyn language server leaves
/// to it.
/// </summary>
/// <remarks>
/// <para>
/// The server sends the nested menu of an issue
/// ("Suppress or configure issues") as the command <c>roslyn.client.nestedCodeAction</c>, and a fix-all action
/// as the command <c>roslyn.client.fixAllCodeAction</c>. Neither is in the server's <c>executeCommandProvider</c>,
/// because the client interprets its argument, which holds the action's data.
/// </para>
/// <para>
/// A nested menu lists its actions flat, and the path of each action names
/// the groups above it, such as <c>Suppress or configure issues</c>, <c>Suppress CS0168</c>, and <c>in Source</c>.
/// The builder groups them by that path into submenus. An action resolves through <c>codeAction/resolve</c>
/// with its own data. A fix-all action becomes a submenu with one action for each scope that the server lists,
/// and an action of it resolves through <c>codeAction/resolveFixAll</c> with the scope.
/// </para>
/// </remarks>
internal static class ClientCodeActionBuilder
{
	internal const string NestedCommandName = "roslyn.client.nestedCodeAction";

	internal const string FixAllCommandName = "roslyn.client.fixAllCodeAction";

	internal const string FixAllResolveMethod = "codeAction/resolveFixAll";

	/// <summary>Builds the actions to offer in place of a code action with a client command.</summary>
	/// <param name="command">The code action that the server sent.</param>
	/// <returns>
	/// The entry to offer, or <see langword="null"/> when the command is neither of the two or its argument
	/// is not what the server sends.
	/// </returns>
	internal static IReadOnlyList<ClientCodeAction>? Build(ClientCodeActionCommand command)
	{
		if (command.Arguments.Count == 0 || command.Arguments[0].ValueKind != JsonValueKind.Object)
			return null;

		JsonElement data = command.Arguments[0];

		ClientCodeAction? entry = command.Name switch
		{
			NestedCommandName => BuildNested(command.Title, command.Kind, data),
			FixAllCommandName => BuildFixAll(command.Title, command.Kind, data),
			_ => null,
		};

		return entry is null ? null : [entry];
	}

	private static ClientCodeAction? BuildNested(string title, string? kind, JsonElement data)
	{
		if (Get(data, "NestedCodeActions") is not { ValueKind: JsonValueKind.Array } nested)
			return null;

		var root = new MenuBuilder(title, kind);

		foreach (JsonElement action in nested.EnumerateArray())
		{
			if (
				action.ValueKind != JsonValueKind.Object
				|| GetString(action, "title") is not { } actionTitle
				|| string.IsNullOrWhiteSpace(actionTitle)
			)
			{
				continue;
			}

			string? actionKind = GetString(action, "kind");
			JsonElement actionData = Get(action, "data") ?? default;

			// A fix-all action of the menu carries its command, and its data is the argument of that command.
			ClientCodeAction? entry =
				Get(action, "command") is { ValueKind: JsonValueKind.Object } command
				&& GetString(command, "command") == FixAllCommandName
				&& Get(command, "arguments") is { ValueKind: JsonValueKind.Array } arguments
				&& arguments.GetArrayLength() > 0
				&& arguments[0].ValueKind == JsonValueKind.Object
					? BuildFixAll(actionTitle, actionKind, arguments[0])
					: BuildAction(actionTitle, actionKind, actionData);

			if (entry is null)
				continue;

			root.GetOrCreateSubmenu(GroupsOf(actionData)).Items.Add(entry);
		}

		return root.Build();
	}

	private static ClientCodeAction? BuildFixAll(string title, string? kind, JsonElement data)
	{
		if (Get(data, "FixAllFlavors") is not { ValueKind: JsonValueKind.Array } flavors)
			return null;

		var scopes = new List<ClientCodeAction>();

		foreach (JsonElement flavor in flavors.EnumerateArray())
		{
			if (flavor.ValueKind != JsonValueKind.String || flavor.GetString() is not { } scope || string.IsNullOrWhiteSpace(scope))
				continue;

			scopes.Add(
				new ClientCodeAction
				{
					Title = DescribeScope(scope),
					Kind = kind,
					ResolveMethod = FixAllResolveMethod,
					ResolveParameters = Request(title, kind, data, scope),
				}
			);
		}

		return scopes.Count == 0
			? null
			: new ClientCodeAction
			{
				Title = title,
				Kind = kind,
				Children = scopes,
			};
	}

	private static ClientCodeAction? BuildAction(string title, string? kind, JsonElement data)
	{
		if (data.ValueKind != JsonValueKind.Object)
			return null;

		// An action that lists nested actions of its own is another submenu.
		if (Get(data, "NestedCodeActions") is { ValueKind: JsonValueKind.Array } nested && nested.GetArrayLength() > 0)
			return BuildNested(title, kind, data);

		return new ClientCodeAction
		{
			Title = title,
			Kind = kind,
			ResolveParameters = Request(title, kind, data, scope: null),
		};
	}

	// The groups between the root of the menu and an action: the path lists the root first and the action last.
	private static List<string> GroupsOf(JsonElement data)
	{
		if (data.ValueKind != JsonValueKind.Object || Get(data, "CodeActionPath") is not { ValueKind: JsonValueKind.Array } path)
			return [];

		var groups = new List<string>();
		int count = path.GetArrayLength();

		for (int i = 1; i < count - 1; i++)
		{
			if (path[i].ValueKind == JsonValueKind.String && path[i].GetString() is { } group && !string.IsNullOrWhiteSpace(group))
				groups.Add(group);
		}

		return groups;
	}

	private static JsonElement Request(string title, string? kind, JsonElement data, string? scope)
	{
		var request = new JsonObject { ["title"] = title };

		if (kind is not null)
			request["kind"] = kind;

		request["data"] = JsonNode.Parse(data.GetRawText());

		if (scope is not null)
			request["scope"] = scope;

		return JsonSerializer.SerializeToElement(request);
	}

	// The server names a scope in Pascal case ("ContainingMember"), and the menu shows it as words.
	private static string DescribeScope(string scope)
	{
		var words = new StringBuilder(scope.Length + 2);

		for (int i = 0; i < scope.Length; i++)
		{
			if (i > 0 && char.IsUpper(scope[i]) && !char.IsUpper(scope[i - 1]))
				words.Append(' ').Append(char.ToLowerInvariant(scope[i]));
			else
				words.Append(scope[i]);
		}

		return words.ToString();
	}

	private static JsonElement? Get(JsonElement element, string name)
	{
		if (element.ValueKind != JsonValueKind.Object)
			return null;

		foreach (JsonProperty property in element.EnumerateObject())
		{
			if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
				return property.Value;
		}

		return null;
	}

	private static string? GetString(JsonElement element, string name) =>
		Get(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

	/// <summary>
	/// A submenu under construction: the actions and the groups of a nested menu in the order the server listed them.
	/// </summary>
	private sealed class MenuBuilder(string title, string? kind)
	{
		internal string Title { get; } = title;

		internal List<object> Items { get; } = [];

		/// <summary>Returns the submenu for a path of groups, creating the groups that do not exist yet.</summary>
		internal MenuBuilder GetOrCreateSubmenu(IReadOnlyList<string> groups)
		{
			MenuBuilder current = this;

			foreach (string group in groups)
			{
				MenuBuilder? next = current
					.Items.OfType<MenuBuilder>()
					.FirstOrDefault(item => string.Equals(item.Title, group, StringComparison.Ordinal));

				if (next is null)
				{
					next = new MenuBuilder(group, kind);
					current.Items.Add(next);
				}

				current = next;
			}

			return current;
		}

		internal ClientCodeAction? Build()
		{
			var children = new List<ClientCodeAction>(Items.Count);

			foreach (object item in Items)
			{
				if ((item is MenuBuilder submenu ? submenu.Build() : (ClientCodeAction)item) is { } child)
					children.Add(child);
			}

			return children.Count == 0
				? null
				: new ClientCodeAction
				{
					Title = Title,
					Kind = kind,
					Children = children,
				};
		}
	}
}
