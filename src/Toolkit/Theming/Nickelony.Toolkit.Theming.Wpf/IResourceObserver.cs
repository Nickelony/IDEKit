namespace Nickelony.Toolkit.Theming.Wpf;

/// <summary>Receives the value that an element resolves for a resource key.</summary>
internal interface IResourceObserver
{
	/// <summary>Takes the resolved value, or <see langword="null"/> while no resource answers the key.</summary>
	void Accept(object? resolved);
}
