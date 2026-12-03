#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia;

#else

namespace Nickelony.Toolkit.DragAndDrop.Wpf;

#endif
/// <summary>A drag over or a drop on a target, in the neutral form that a coordinator reads.</summary>
/// <param name="DescriptorText">
/// The text under <see cref="DragHub.DescriptorFormatName"/>, or <see langword="null"/>.
/// </param>
/// <param name="FilePaths">The paths of the files in the data.</param>
/// <param name="Text">The plain text in the data, or <see langword="null"/>.</param>
/// <param name="X">The horizontal position relative to the target.</param>
/// <param name="Y">The vertical position relative to the target.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="AllowedEffects">The effects the operating system allows.</param>
/// <remarks>
/// A drag event is raised for every pointer move, so the input is a value type. The target reads the payload
/// with <see cref="DragHub.ReadPayload"/> from the first three members.
/// </remarks>
public readonly record struct DropInput(
	string? DescriptorText,
	IReadOnlyList<string> FilePaths,
	string? Text,
	double X,
	double Y,
	InputModifiers Modifiers,
	TransferEffects AllowedEffects
);
