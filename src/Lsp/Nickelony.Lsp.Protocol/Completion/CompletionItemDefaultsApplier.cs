using System.Text.Json;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Folds the <c>itemDefaults</c> of one completion list into the items that were bound from it, reading each default
/// at most once.
/// </summary>
/// <remarks>
/// A default is read the first time an item needs it, so a list whose items all carry their own members
/// never reads it, and a malformed default fails only a list that uses it. The items that take a default share
/// what was read, so they hold the same commit-character list instance.
/// </remarks>
internal sealed class CompletionItemDefaultsApplier
{
	private readonly Lazy<IReadOnlyList<string>?>? _commitCharacters;
	private readonly Lazy<InsertTextFormat?>? _insertTextFormat;
	private readonly Lazy<InsertTextMode?>? _insertTextMode;
	private readonly Lazy<JsonElement>? _data;
	private readonly Lazy<CompletionTextEditPayload?>? _textEdit;

	/// <param name="itemDefaults">The <c>itemDefaults</c> object of the completion list.</param>
	/// <param name="options">The serializer options that deserialize a nested default value.</param>
	internal CompletionItemDefaultsApplier(JsonElement itemDefaults, JsonSerializerOptions options)
	{
		if (TryGetNonNullProperty(itemDefaults, "commitCharacters", out JsonElement commitCharacters))
			_commitCharacters = ReadOnce(() => commitCharacters.Deserialize<IReadOnlyList<string>>(options));

		if (TryGetNonNullProperty(itemDefaults, "insertTextFormat", out JsonElement insertTextFormat))
			_insertTextFormat = ReadOnce(() => insertTextFormat.Deserialize<InsertTextFormat?>(options));

		if (TryGetNonNullProperty(itemDefaults, "insertTextMode", out JsonElement insertTextMode))
			_insertTextMode = ReadOnce(() => insertTextMode.Deserialize<InsertTextMode?>(options));

		// The default data element is owned by the response document, which is disposed when the read ends, so
		// it is cloned into an independent element before it is stored on a payload.
		if (TryGetNonNullProperty(itemDefaults, "data", out JsonElement data))
			_data = ReadOnce(data.Clone);

		if (TryGetNonNullProperty(itemDefaults, "editRange", out JsonElement editRange))
			_textEdit = ReadOnce(() => ReadTextEditTemplate(editRange, options));
	}

	/// <summary>Folds the list defaults into a completion item that was already bound to its payload.</summary>
	/// <param name="item">The bound completion item.</param>
	/// <param name="itemElement">
	/// The item's raw JSON element, inspected to detect members the item itself carries.
	/// </param>
	/// <returns>
	/// The item with the applicable defaults applied, or <paramref name="item"/> itself when none applies.
	/// </returns>
	/// <remarks>
	/// A default is applied only when the item carries no non-<see langword="null"/> member of that name;
	/// an absent member and a JSON <see langword="null"/> member alike take the default. The member presence
	/// is read from the raw element with the same case-insensitive lookup the protocol serializer options apply,
	/// so a casing variant cannot silently change the result. The <c>editRange</c> default fills <c>textEdit</c>
	/// with the item's <c>textEditText</c>, or its <c>label</c> when the item carries no <c>textEditText</c>.
	/// An empty <c>textEditText</c> is the new text, as LSP 3.17 defines it, so the edit then removes
	/// the replaced range.
	/// </remarks>
	internal CompletionItemPayload Apply(CompletionItemPayload item, JsonElement itemElement)
	{
		IReadOnlyList<string>? commitCharacters = item.CommitCharacters;
		InsertTextFormat? insertTextFormat = item.InsertTextFormat;
		InsertTextMode? insertTextMode = item.InsertTextMode;
		CompletionTextEditPayload? textEdit = item.TextEdit;
		IDictionary<string, JsonElement>? extensionData = item.ExtensionData;
		bool applied = false;

		if (_commitCharacters is not null && !HasNonNullProperty(itemElement, "commitCharacters"))
		{
			commitCharacters = _commitCharacters.Value;
			applied = true;
		}

		if (_insertTextFormat is not null && !HasNonNullProperty(itemElement, "insertTextFormat"))
		{
			insertTextFormat = _insertTextFormat.Value;
			applied = true;
		}

		if (_insertTextMode is not null && !HasNonNullProperty(itemElement, "insertTextMode"))
		{
			insertTextMode = _insertTextMode.Value;
			applied = true;
		}

		if (_data is not null && !HasNonNullProperty(itemElement, "data"))
		{
			extensionData = WithData(extensionData, _data.Value);
			applied = true;
		}

		if (_textEdit is not null && !HasNonNullProperty(itemElement, "textEdit"))
		{
			string? newText = GetDefaultTextEditNewText(itemElement);

			if (newText is not null && _textEdit.Value is { } template)
			{
				textEdit = template with { NewText = newText };
				applied = true;
			}
		}

		return applied
			? item with
			{
				CommitCharacters = commitCharacters,
				InsertTextFormat = insertTextFormat,
				InsertTextMode = insertTextMode,
				TextEdit = textEdit,
				ExtensionData = extensionData,
			}
			: item;
	}

	private static Lazy<T> ReadOnce<T>(Func<T> read) => new(read, LazyThreadSafetyMode.None);

	/// <summary>Finds a member of the given name whose JSON value is not <see langword="null"/>.</summary>
	/// <param name="element">The element to inspect.</param>
	/// <param name="propertyName">The member name to look for.</param>
	/// <param name="value">Receives the member's value.</param>
	/// <returns>
	/// <see langword="true"/> when the member is present
	/// with a non-<see langword="null"/> value; otherwise, <see langword="false"/>.
	/// </returns>
	private static bool TryGetNonNullProperty(JsonElement element, string propertyName, out JsonElement value) =>
		JsonElementReader.TryGetProperty(element, propertyName, out value) && value.ValueKind != JsonValueKind.Null;

	private static bool HasNonNullProperty(JsonElement element, string propertyName) => TryGetNonNullProperty(element, propertyName, out _);

	private static Dictionary<string, JsonElement> WithData(IDictionary<string, JsonElement>? extensionData, JsonElement data)
	{
		Dictionary<string, JsonElement> merged = extensionData is null
			? new Dictionary<string, JsonElement>(StringComparer.Ordinal)
			: new Dictionary<string, JsonElement>(extensionData, StringComparer.Ordinal);

		merged["data"] = data;
		return merged;
	}

	private static string? GetDefaultTextEditNewText(JsonElement itemElement)
	{
		// LSP 3.17 defines the default text-edit text as "textEditText ?? label": when a client synthesizes an edit from
		// itemDefaults.editRange, insertText must not be used even though the item carries it, and an empty textEditText is a value.
		return JsonElementReader.GetString(itemElement, "textEditText") ?? JsonElementReader.GetString(itemElement, "label");
	}

	/// <summary>Reads the <c>editRange</c> default into a text edit that has no new text yet.</summary>
	/// <param name="editRange">The <c>editRange</c> default, either a range or an insert and replace pair.</param>
	/// <param name="options">The serializer options that deserialize the ranges.</param>
	/// <returns>
	/// The text edit to copy for each item, or <see langword="null"/> when the default has neither shape.
	/// </returns>
	private static CompletionTextEditPayload? ReadTextEditTemplate(JsonElement editRange, JsonSerializerOptions options)
	{
		if (LooksLikeProtocolRange(editRange))
			return new CompletionRangeTextEditPayload { Range = editRange.Deserialize<RangePayload>(options) };

		if (
			!TryGetObjectProperty(editRange, "insert", out JsonElement insertRange)
			|| !TryGetObjectProperty(editRange, "replace", out JsonElement replaceRange)
		)
		{
			return null;
		}

		return new CompletionInsertReplaceTextEditPayload
		{
			Insert = insertRange.Deserialize<RangePayload>(options),
			Replace = replaceRange.Deserialize<RangePayload>(options),
		};
	}

	private static bool LooksLikeProtocolRange(JsonElement element)
	{
		return element.ValueKind == JsonValueKind.Object
			&& JsonElementReader.TryGetProperty(element, "start", out _)
			&& JsonElementReader.TryGetProperty(element, "end", out _);
	}

	private static bool TryGetObjectProperty(JsonElement element, string propertyName, out JsonElement propertyValue)
	{
		if (JsonElementReader.TryGetProperty(element, propertyName, out propertyValue) && propertyValue.ValueKind == JsonValueKind.Object)
			return true;

		propertyValue = default;
		return false;
	}
}
