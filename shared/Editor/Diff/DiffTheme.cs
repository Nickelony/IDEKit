#if AVALONIAEDIT
using Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows.Media;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Brush = System.Windows.Media.Brush;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>The colors of a <see cref="DiffPanel"/>: a tint for the changed lines of each side and a stronger tint for the changed words.</summary>
/// <remarks>
/// Every brush starts with a translucent sample color that reads on a light and on a dark background. Assign the brushes of the host's theme
/// with a <see langword="with"/> expression on <see cref="Default"/>.
/// </remarks>
public sealed record DiffTheme
{
	private readonly Brush _addedLineBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x30, r: 0x2E, g: 0xA0, b: 0x43));
	private readonly Brush _addedWordBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x70, r: 0x2E, g: 0xA0, b: 0x43));
	private readonly Brush _removedLineBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x30, r: 0xF8, g: 0x51, b: 0x49));
	private readonly Brush _removedWordBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x70, r: 0xF8, g: 0x51, b: 0x49));
	private readonly Brush _actionIconBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xE0, r: 0x80, g: 0x80, b: 0x80));

	/// <summary>The theme a panel starts with.</summary>
	public static DiffTheme Default { get; } = new();

	/// <summary>The background of a line that the modified side added.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Brush AddedLineBrush
	{
		get => _addedLineBrush;
		init => _addedLineBrush = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The background of a changed word on the modified side.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Brush AddedWordBrush
	{
		get => _addedWordBrush;
		init => _addedWordBrush = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The background of a line that the original side has and the modified side lacks.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Brush RemovedLineBrush
	{
		get => _removedLineBrush;
		init => _removedLineBrush = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The background of a changed word on the original side.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Brush RemovedWordBrush
	{
		get => _removedWordBrush;
		init => _removedWordBrush = value ?? throw new ArgumentNullException(nameof(value));
	}

	/// <summary>The fill of the revert and stage icons in the gutters.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Brush ActionIconBrush
	{
		get => _actionIconBrush;
		init => _actionIconBrush = value ?? throw new ArgumentNullException(nameof(value));
	}

}
