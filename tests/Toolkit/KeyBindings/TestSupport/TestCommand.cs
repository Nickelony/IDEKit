namespace Nickelony.Toolkit.KeyBindings.Testing;

/// <summary>Command ids used by the key binding test suites; each value is the name of its member.</summary>
internal static class TestCommand
{
	internal const string None = nameof(None);

	internal const string NewFile = nameof(NewFile);
	internal const string Save = nameof(Save);
	internal const string SaveAll = nameof(SaveAll);
	internal const string Build = nameof(Build);
	internal const string Exit = nameof(Exit);
	internal const string Undo = nameof(Undo);
	internal const string Redo = nameof(Redo);
	internal const string Find = nameof(Find);
	internal const string GoToDefinition = nameof(GoToDefinition);
}
