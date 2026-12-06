namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Covers what the message of a refused catalog names: the commands and the contexts of the two claims that conflict.
/// </summary>
[TestClass]
public sealed class KeyBindingCatalogConflictMessageTests
{
	private static readonly KeyStroke s_controlK = new(KeyCode.K, KeyModifiers.Control);
	private static readonly KeyStroke s_controlS = new(KeyCode.S, KeyModifiers.Control);

	private static KeyBindingDescriptor Describe(string commandId, string? context, params KeyChord[] defaults) =>
		new(commandId, KeyBindingRemappingPolicy.Remappable, defaults) { Context = context };

	private static string RefusalOf(params KeyBindingDescriptor[] descriptors) =>
		Assert.ThrowsExactly<ArgumentException>(() => new KeyBindingCatalog(descriptors)).Message;

	[TestMethod]
	public void Constructor_AScopedAndAnAlwaysActiveCommandClaimOneChord_NamesBothCommandsAndTheirContexts()
	{
		string message = RefusalOf(Describe("edit.a", "editor", s_controlK), Describe("view.b", context: null, s_controlK));
		Assert.StartsWith("Commands 'edit.a' and 'view.b' both claim the default key binding Control+K (contexts 'editor' and always).", message);
	}

	[TestMethod]
	public void Constructor_AnAlwaysActiveAndAScopedCommandClaimOneChord_NamesTheContextsInTheOrderOfTheCommands()
	{
		string message = RefusalOf(Describe("view.b", context: null, s_controlK), Describe("edit.a", "editor", s_controlK));
		Assert.StartsWith("Commands 'view.b' and 'edit.a' both claim the default key binding Control+K (contexts always and 'editor').", message);
	}

	[TestMethod]
	public void Constructor_TwoAlwaysActiveCommandsClaimOneChord_SaysBothAreAlwaysActive()
	{
		string message = RefusalOf(Describe("edit.a", context: null, s_controlK), Describe("view.b", context: null, s_controlK));

		Assert.StartsWith("Commands 'edit.a' and 'view.b' both claim the default key binding Control+K (both always active).", message);
		Assert.DoesNotContain("context ''", message);
	}

	[TestMethod]
	public void Constructor_TwoCommandsOfOneContextClaimOneChord_NamesTheContextOnce()
	{
		string message = RefusalOf(Describe("edit.a", "editor", s_controlK), Describe("edit.b", "editor", s_controlK));
		Assert.StartsWith("Commands 'edit.a' and 'edit.b' both claim the default key binding Control+K (both in context 'editor').", message);
	}

	[TestMethod]
	public void Constructor_OneCommandClaimsOneKeyTwice_NamesTheCommandOnceWithBothSpellings()
	{
		var byPosition = new KeyStroke(KeyCode.K, KeyModifiers.Control, KeyStrokeKind.Position);
		string message = RefusalOf(Describe("edit.a", context: null, s_controlK, byPosition));

		Assert.StartsWith("Command 'edit.a' claims the default key bindings Control+K and Control+[K], which name one key on US QWERTY", message);
	}

	[TestMethod]
	public void Constructor_AChordThatIsAPrefixOfAnotherCommandsChord_NamesBothCommandsAndTheirContexts()
	{
		KeyChord longer = new(s_controlK, s_controlS);
		string message = RefusalOf(Describe("edit.a", context: null, s_controlK), Describe("view.b", "editor", longer));

		Assert.StartsWith(
			"The default key binding Control+K of command 'edit.a' is a prefix of Control+K, Control+S of command 'view.b' (contexts always and 'editor').",
			message
		);
	}

	[TestMethod]
	public void Constructor_OneCommandThatOwnsAChordAndItsPrefix_NamesTheCommandOnce()
	{
		KeyChord longer = new(s_controlK, s_controlS);
		string message = RefusalOf(Describe("edit.a", context: null, s_controlK, longer));

		Assert.StartsWith(
			"Command 'edit.a' claims the default key bindings Control+K and Control+K, Control+S, and the first is a prefix of the second (both always active).",
			message
		);
	}

	[TestMethod]
	public void Constructor_AScopedPrefixOfAnAlwaysActiveChord_NamesTheOwnerOfTheScopedPrefix()
	{
		KeyChord longer = new(s_controlK, s_controlS);

		string message = RefusalOf(
			Describe("texture.fill", "texture", new KeyChord(new KeyStroke(KeyCode.E, KeyModifiers.Control))),
			Describe("geometry.build", "geometry", s_controlK),
			Describe("view.b", context: null, longer)
		);

		Assert.StartsWith(
			"The default key binding Control+K of command 'geometry.build' is a prefix of Control+K, Control+S of command 'view.b' (contexts 'geometry' and always).",
			message
		);
	}
}
