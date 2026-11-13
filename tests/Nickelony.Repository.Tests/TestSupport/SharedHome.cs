using System.Collections.Generic;

namespace Nickelony.Repository.Tests;

/// <summary>How the namespace of a file under a shared home is chosen.</summary>
internal enum SharedHomeKind
{
	/// <summary>An editor-binding namespace, chosen by the AVALONIAEDIT symbol.</summary>
	Editor,

	/// <summary>A key-binding adapter namespace, chosen by the AVALONIAKEYBINDINGS symbol.</summary>
	KeyBindings,

	/// <summary>A quick-pick toolkit namespace, chosen by the AVALONIAQUICKPICK symbol.</summary>
	QuickPick,

	/// <summary>A UI-dispatcher adapter namespace, chosen by the AVALONIAASYNCCOORDINATION symbol.</summary>
	AsyncCoordination,

	/// <summary>A localization adapter namespace, chosen by the AVALONIALOCALIZATION symbol.</summary>
	Localization,

	/// <summary>A command-surface adapter namespace, chosen by the AVALONIACOMMANDS symbol.</summary>
	Commands,

	/// <summary>A message box adapter namespace, chosen by the AVALONIAMESSAGEBOX symbol.</summary>
	MessageBox,

	/// <summary>A tree list adapter namespace, chosen by the AVALONIATREELIST symbol.</summary>
	TreeList,

	/// <summary>A drag and drop adapter namespace, chosen by the AVALONIADRAGDROP symbol.</summary>
	DragDrop,

	/// <summary>A sample-head namespace, chosen by the AVALONIAEDIT symbol.</summary>
	Sample,

	/// <summary>One namespace for every file, whatever the symbols.</summary>
	Neutral,
}

/// <summary>
/// A folder of source that more than one project compiles. <paramref name="Namespace"/> is the namespace of the home, and an engine
/// home writes <c>{Engine}</c> where the engine name goes, which is <c>Wpf</c> or <c>Avalonia</c>. A folder-derived home appends the folder path
/// below it to the namespace.
/// </summary>
internal sealed record SharedHome(string Folder, SharedHomeKind Kind, string Namespace, bool FolderDerived);
