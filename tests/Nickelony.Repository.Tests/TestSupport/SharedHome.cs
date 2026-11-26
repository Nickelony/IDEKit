using System.Collections.Generic;

namespace Nickelony.Repository.Tests;

/// <summary>How the namespace of a file under a shared home is chosen.</summary>
internal enum SharedHomeKind
{
	/// <summary>An editor-binding namespace, chosen by the AVALONIA symbol.</summary>
	Editor,

	/// <summary>A key-binding adapter namespace, chosen by the AVALONIA symbol.</summary>
	KeyBindings,

	/// <summary>A quick-pick toolkit namespace, chosen by the AVALONIA symbol.</summary>
	QuickPick,

	/// <summary>A UI-dispatcher adapter namespace, chosen by the AVALONIA symbol.</summary>
	AsyncCoordination,

	/// <summary>A localization adapter namespace, chosen by the AVALONIA symbol.</summary>
	Localization,

	/// <summary>A command-surface adapter namespace, chosen by the AVALONIA symbol.</summary>
	Commands,

	/// <summary>A modal host adapter namespace, chosen by the AVALONIA symbol.</summary>
	Modal,

	/// <summary>A dialog adapter namespace, chosen by the AVALONIA symbol.</summary>
	Dialogs,

	/// <summary>A message box adapter namespace, chosen by the AVALONIA symbol.</summary>
	MessageBox,

	/// <summary>A tree list adapter namespace, chosen by the AVALONIA symbol.</summary>
	TreeList,

	/// <summary>A color picker adapter namespace, chosen by the AVALONIA symbol.</summary>
	ColorPicker,

	/// <summary>A drag and drop adapter namespace, chosen by the AVALONIA symbol.</summary>
	DragAndDrop,

	/// <summary>A sample-head namespace, chosen by the AVALONIA symbol.</summary>
	Sample,

	/// <summary>One namespace for every file, whatever the symbols.</summary>
	Neutral,
}

/// <summary>
/// A folder of source that more than one project compiles. <paramref name="Namespace"/> is the namespace of the home,
/// and an engine home writes <c>{Engine}</c> where the engine name goes, which is <c>Wpf</c> or <c>Avalonia</c>.
/// A folder-derived home appends the folder path below it to the namespace.
/// </summary>
internal sealed record SharedHome(string Folder, SharedHomeKind Kind, string Namespace, bool FolderDerived);
