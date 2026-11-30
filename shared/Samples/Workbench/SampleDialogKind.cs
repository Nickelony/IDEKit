namespace Nickelony.Samples;

/// <summary>A child window that a command asks the window to open, because only the window knows its toolkit.</summary>
internal enum SampleDialogKind
{
	/// <summary>The prompt for the new name of the symbol at the caret.</summary>
	Rename,

	/// <summary>
	/// The list of the commands and their shortcuts, where a shortcut is recorded, applied and reset.
	/// </summary>
	KeyBindings,

	/// <summary>The file picker for a Lua language server executable or a LuaLS archive.</summary>
	LuaServer,

	/// <summary>The file picker for the Roslyn language server executable.</summary>
	RoslynServer,

	/// <summary>The comparison of the active document with its saved text, side by side or inline.</summary>
	CompareWithSaved,

	/// <summary>The prompt for the name of a new file in the folder the event names.</summary>
	NewFile,

	/// <summary>The prompt for the name of a new folder in the folder the event names.</summary>
	NewFolder,

	/// <summary>The prompt for the new name of the file or folder the event names.</summary>
	RenameEntry,

	/// <summary>The question whether to move the file or folder the event names into the trash.</summary>
	DeleteEntry,

	/// <summary>
	/// A window that shows the color picker as a button with a popup, as a popup anchored to a rectangle
	/// and as an inline panel.
	/// </summary>
	ColorPicker,

#if !AVALONIA
	/// <summary>A window that shows the numeric up-down field with several ranges, formats and cultures.</summary>
	NumericUpDown,
#endif // !AVALONIA

	/// <summary>A message box that shows in a window of its own.</summary>
	MessageBoxInWindow,

	/// <summary>A message box that shows as an overlay inside the main window.</summary>
	MessageBoxAsOverlay,

	/// <summary>A message box that asks for the name of a file, and refuses a name that no file can have.</summary>
	MessageBoxWithPrompt,

	/// <summary>
	/// A message box that holds a form of two fields of the host as an overlay, and accepts it once both fields
	/// are filled.
	/// </summary>
	MessageBoxWithForm,
}
