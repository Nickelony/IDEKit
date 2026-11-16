namespace Nickelony.Lsp.Provider;

public sealed partial class CompositeLanguageServerFeatureProvider
{
	/// <inheritdoc/>
	/// <remarks>
	/// The composite leaves the events of each member and disposes the member. A member that fails
	/// to dispose is logged, and the others are disposed. A request after disposal answers its fallback.
	/// </remarks>
	public void Dispose()
	{
		if (!_set.TryClose())
			return;

		_colorOwners.Clear();

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			Unsubscribe(member);

			try
			{
				member.Dispose();
			}
			catch (Exception exception)
			{
				_set.LogDisposeFailure(exception);
			}
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (!_set.TryClose())
			return;

		_colorOwners.Clear();

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			Unsubscribe(member);

			try
			{
				await member.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				_set.LogDisposeFailure(exception);
			}
		}
	}
}
