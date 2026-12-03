namespace Nickelony.CodeKit.Editor.Navigation;

/// <summary>
/// Tells which navigation a <see cref="NavigationStep"/> carries out, and so which list completing it changes.
/// </summary>
internal enum NavigationStepKind
{
	Back = 0,
	Forward = 1,
	Jump = 2,
	PreviousEdit = 3,
	NextEdit = 4,
}
