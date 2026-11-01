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

	/// <summary>A sample-head namespace, chosen by the AVALONIAEDIT symbol.</summary>
	Sample,

	/// <summary>One namespace for every file, whatever the symbols.</summary>
	Neutral,
}

/// <summary>
/// A folder of source that more than one project compiles. <paramref name="Suffix"/> extends the binding root of an editor
/// or key-binding home and is the whole namespace of a neutral home. A folder-derived home appends the folder path below it to the namespace.
/// </summary>
internal sealed record SharedHome(
	string Folder,
	SharedHomeKind Kind,
	string Suffix,
	bool FolderDerived
);
