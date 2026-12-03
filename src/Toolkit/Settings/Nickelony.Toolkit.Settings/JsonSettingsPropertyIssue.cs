namespace Nickelony.Toolkit.Settings;

/// <summary>Holds a top-level property that a load passed over, and the reason.</summary>
/// <param name="PropertyName">The name of the property in the file.</param>
/// <param name="Reason">Why its value could not be read, in the words of the serializer.</param>
public sealed record JsonSettingsPropertyIssue(string PropertyName, string Reason);
