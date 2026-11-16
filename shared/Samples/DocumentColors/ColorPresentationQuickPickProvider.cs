using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.Toolkit.QuickPick;

namespace Nickelony.Samples;

/// <summary>
/// Lists the ways to write the color that a swatch stands for, in the mode that the prefix <c>~</c> selects,
/// and writes the one the user accepts.
/// </summary>
/// <remarks>
/// A command offers the presentations of one color with <see cref="Offer"/> and opens the mode. The mode lists
/// them in the order the provider prefers, and accepting an item hands the presentation to the callback of the offer.
/// </remarks>
internal sealed class ColorPresentationQuickPickProvider : IQuickPickProvider
{
	private IReadOnlyList<ColorPresentation> _offered = [];
	private Func<ColorPresentation, bool>? _apply;

	public string Prefix => "~";

	public string Name => "Color presentation";

	public string Placeholder => "Choose how to write the color";

	public QuickPickFilterMode FilterMode => QuickPickFilterMode.None;

	/// <summary>Replaces the offered presentations.</summary>
	/// <param name="presentations">The presentations of one color.</param>
	/// <param name="apply">Writes the accepted presentation; it answers whether the document took the edits.</param>
	internal void Offer(IReadOnlyList<ColorPresentation> presentations, Func<ColorPresentation, bool> apply)
	{
		_offered = presentations;
		_apply = apply;
	}

	public Task<IReadOnlyList<QuickPickItem>> GetItemsAsync(QuickPickRequest request, CancellationToken cancellationToken = default)
	{
		return Task.FromResult<IReadOnlyList<QuickPickItem>>([
			.. _offered.Select((presentation, index) => new QuickPickItem($"color:{index}", presentation.Label) { Tag = presentation }),
		]);
	}

	public Task AcceptAsync(QuickPickAcceptRequest request, CancellationToken cancellationToken = default)
	{
		// The accepted item carries its presentation, because the offer can change while the session closes.
		if (request.Item.Tag is ColorPresentation presentation)
			_apply?.Invoke(presentation);

		return Task.CompletedTask;
	}
}
