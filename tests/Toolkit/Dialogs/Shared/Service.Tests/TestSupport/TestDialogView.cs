#if AVALONIA
using Avalonia.Controls;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Avalonia.Tests;

#else
using System.Windows.Controls;
using Nickelony.Toolkit.Modal;

namespace Nickelony.Toolkit.Dialogs.Wpf.Tests;

#endif // AVALONIA

/// <summary>The view of a test dialog: a field, which the content asks the host to focus first when it is told to.</summary>
internal sealed class TestDialogView : StackPanel, IModalContent
{
	internal TestDialogView() => Children.Add(Field);

	internal TextBox Field { get; } = new();

	/// <summary>Whether the focus starts at the field, which a test clears to leave the choice to the frame.</summary>
	internal bool FocusesField { get; set; }

	internal int FocusRequests { get; private set; }

	internal int AcceptingCalls { get; private set; }

	/// <inheritdoc/>
	bool IModalContent.TryFocusInitial()
	{
		FocusRequests++;

		return FocusesField && Field.Focus();
	}

	/// <inheritdoc/>
	void IModalContent.OnAccepting() => AcceptingCalls++;
}
