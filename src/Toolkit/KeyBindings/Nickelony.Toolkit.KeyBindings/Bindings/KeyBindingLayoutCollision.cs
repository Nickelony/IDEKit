namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Two bindings that are legal as they are spelled and that the active keyboard layout makes name one key.
/// </summary>
/// <param name="FirstCommandId">The id of the first command in ordinal order.</param>
/// <param name="FirstChord">The chord of the first command, as it is spelled.</param>
/// <param name="SecondCommandId">The id of the second command.</param>
/// <param name="SecondChord">The chord of the second command, as it is spelled.</param>
/// <remarks>
/// <c>Control+[Z]</c> and <c>Control+W</c> collide on AZERTY, where the place <c>Z</c> holds the key <c>W</c>.
/// A key binding editor shows each collision as a warning, because the service refuses such a pair only when a user
/// proposes it.
/// </remarks>
public readonly record struct KeyBindingLayoutCollision(string FirstCommandId, KeyChord FirstChord, string SecondCommandId, KeyChord SecondChord);
