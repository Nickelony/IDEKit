namespace Nickelony.Toolkit.Settings;

/// <summary>
/// What a load does with a top-level property whose value has a kind its member cannot take, such as text
/// where a number goes.
/// </summary>
/// <remarks>
/// A property is passed over whole, so a member that holds a list or an object takes its default for the whole value.
/// The enum can grow as the store learns another way to treat such a property, so a host that switches over it keeps a
/// default branch.
/// </remarks>
public enum JsonSettingsMismatchPolicy
{
	/// <summary>The file is rejected, so the store keeps it untouched until the user fixes it.</summary>
	Reject = 0,

	/// <summary>
	/// The property takes the default of its member and the load reports
	/// it as a <see cref="JsonSettingsPropertyIssue"/>; the other properties are read as they are.
	/// </summary>
	UseDefault = 1,
}
