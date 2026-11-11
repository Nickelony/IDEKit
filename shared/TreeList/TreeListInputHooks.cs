#if AVALONIATREELIST
namespace Nickelony.Toolkit.TreeList.Avalonia;

#else

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif
/// <summary>The callbacks through which the seam reports the events of the toolkit to the view.</summary>
internal sealed class TreeListInputHooks
{
	/// <summary>A pointer button went down on the list.</summary>
	internal required Action<TreeListPointerInput> Pressed { get; init; }

	/// <summary>The pointer moved over the list or while it holds the capture.</summary>
	internal required Action<TreeListPointerInput> Moved { get; init; }

	/// <summary>A pointer button went up.</summary>
	internal required Action<TreeListPointerInput> Released { get; init; }

	/// <summary>The list lost the pointer capture.</summary>
	internal required Action CaptureLost { get; init; }

	/// <summary>The wheel turned; the value is the number of rows to scroll, positive downward.</summary>
	internal required Action<int> Wheel { get; init; }

	/// <summary>A key went down or text was typed; the result tells whether the view used it.</summary>
	internal required Func<TreeListKeyInput, bool> Key { get; init; }

	/// <summary>A drag moved over the list; the result is the effect to hand back to the system.</summary>
	internal required Func<TreeListDropInput, TransferEffects> DragOver { get; init; }

	/// <summary>A drag left the list.</summary>
	internal required Action DragLeave { get; init; }

	/// <summary>A drag was dropped on the list; the result is the effect to hand back to the system.</summary>
	internal required Func<TreeListDropInput, TransferEffects> Drop { get; init; }
}
