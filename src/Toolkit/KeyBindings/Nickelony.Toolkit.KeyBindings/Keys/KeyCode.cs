using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Identifies the primary input of a <see cref="KeyStroke"/>: a keyboard key, a mouse button or the double tap
/// of a modifier.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The values are dense from <c>1</c>, package-owned, and a persisted contract, so an adapter maps
/// them through an explicit table, not an integer cast.
/// </description>
/// </item>
/// <item>
/// <description>
/// Member names are the canonical serialized names: the unshifted US character or physical position, not the active
/// layout's label.
/// </description>
/// </item>
/// <item><description><c>0</c> (the <see langword="default"/>) is not a member.</description></item>
/// <item>
/// <description>
/// The set keeps every desktop key a host can bind as a shortcut, including the browser,
/// media and application-launch keys, and leaves out only keys that can never be a shortcut, such as the modifier
/// and lock keys.
/// </description>
/// </item>
/// <item>
/// <description>A toolkit adapter converts a toolkit key outside the set to <see langword="null"/>.</description>
/// </item>
/// <item>
/// <description>
/// The members from <see cref="MouseLeft"/> on are gestures: a press of a mouse button and the double tap
/// of a modifier key. A gesture binds through the same service, contexts and conflict rules as a key, and it is a chord
/// of one stroke.
/// </description>
/// </item>
/// <item>
/// <description>
/// The enum can grow as a platform adds a key or a gesture, so a host that switches over it keeps a default branch.
/// A new member takes the next value, and no member is renumbered.
/// </description>
/// </item>
/// </list>
/// </remarks>
public enum KeyCode
{
	/// <summary>The Cancel key, which Windows reports for Control+Break.</summary>
	Cancel = 1,

	/// <summary>The Backspace key, which deletes backward.</summary>
	Backspace = 2,

	/// <summary>The Tab key, which moves the focus or inserts a tab.</summary>
	Tab = 3,

	/// <summary>The numeric-keypad Clear key, pressed with Num Lock off.</summary>
	Clear = 4,

	/// <summary>The Enter key, labeled Return on some keyboards.</summary>
	Enter = 5,

	/// <summary>The Pause key, labeled Break on some keyboards.</summary>
	Pause = 6,

	/// <summary>The Kana (Hangul) mode key.</summary>
	KanaMode = 7,

	/// <summary>The Junja mode key, an input-method key of Korean keyboards.</summary>
	JunjaMode = 8,

	/// <summary>The Final mode key, an input-method key of Korean keyboards.</summary>
	FinalMode = 9,

	/// <summary>The Hanja (Kanji) mode key.</summary>
	HanjaMode = 10,

	/// <summary>The Escape key, which cancels or closes the current action.</summary>
	Escape = 11,

	/// <summary>The IME Convert key, labeled Henkan on Japanese keyboards.</summary>
	ImeConvert = 12,

	/// <summary>The IME Non-convert key, labeled Muhenkan on Japanese keyboards.</summary>
	ImeNonConvert = 13,

	/// <summary>The IME Accept key, which accepts the composed text.</summary>
	ImeAccept = 14,

	/// <summary>The IME mode change key, which switches the input mode.</summary>
	ImeModeChange = 15,

	/// <summary>The Space bar.</summary>
	Space = 16,

	/// <summary>The Page Up key.</summary>
	PageUp = 17,

	/// <summary>The Page Down key.</summary>
	PageDown = 18,

	/// <summary>The End key, which moves to the end of a line or a document.</summary>
	End = 19,

	/// <summary>The Home key, which moves to the start of a line or a document.</summary>
	Home = 20,

	/// <summary>The Left Arrow key.</summary>
	Left = 21,

	/// <summary>The Up Arrow key.</summary>
	Up = 22,

	/// <summary>The Right Arrow key.</summary>
	Right = 23,

	/// <summary>The Down Arrow key.</summary>
	Down = 24,

	/// <summary>The Select key, a legacy key that few keyboards have.</summary>
	Select = 25,

	/// <summary>The Print key, a legacy key that is not the Print Screen key.</summary>
	Print = 26,

	/// <summary>The Execute key, a legacy key that few keyboards have.</summary>
	Execute = 27,

	/// <summary>The Print Screen key.</summary>
	PrintScreen = 28,

	/// <summary>The Insert key, which toggles overwrite mode.</summary>
	Insert = 29,

	/// <summary>The Delete key, which deletes forward.</summary>
	Delete = 30,

	/// <summary>The Help key, which few keyboards have.</summary>
	Help = 31,

	/// <summary>The 0 key on the main keyboard row.</summary>
	D0 = 32,

	/// <summary>The 1 key on the main keyboard row.</summary>
	D1 = 33,

	/// <summary>The 2 key on the main keyboard row.</summary>
	D2 = 34,

	/// <summary>The 3 key on the main keyboard row.</summary>
	D3 = 35,

	/// <summary>The 4 key on the main keyboard row.</summary>
	D4 = 36,

	/// <summary>The 5 key on the main keyboard row.</summary>
	D5 = 37,

	/// <summary>The 6 key on the main keyboard row.</summary>
	D6 = 38,

	/// <summary>The 7 key on the main keyboard row.</summary>
	D7 = 39,

	/// <summary>The 8 key on the main keyboard row.</summary>
	D8 = 40,

	/// <summary>The 9 key on the main keyboard row.</summary>
	D9 = 41,

	/// <summary>The key that US layouts label A.</summary>
	A = 42,

	/// <summary>The key that US layouts label B.</summary>
	B = 43,

	/// <summary>The key that US layouts label C.</summary>
	C = 44,

	/// <summary>The key that US layouts label D.</summary>
	D = 45,

	/// <summary>The key that US layouts label E.</summary>
	E = 46,

	/// <summary>The key that US layouts label F.</summary>
	F = 47,

	/// <summary>The key that US layouts label G.</summary>
	G = 48,

	/// <summary>The key that US layouts label H.</summary>
	H = 49,

	/// <summary>The key that US layouts label I.</summary>
	I = 50,

	/// <summary>The key that US layouts label J.</summary>
	J = 51,

	/// <summary>The key that US layouts label K.</summary>
	K = 52,

	/// <summary>The key that US layouts label L.</summary>
	L = 53,

	/// <summary>The key that US layouts label M.</summary>
	M = 54,

	/// <summary>The key that US layouts label N.</summary>
	N = 55,

	/// <summary>The key that US layouts label O.</summary>
	O = 56,

	/// <summary>The key that US layouts label P.</summary>
	P = 57,

	/// <summary>The key that US layouts label Q.</summary>
	Q = 58,

	/// <summary>The key that US layouts label R.</summary>
	R = 59,

	/// <summary>The key that US layouts label S.</summary>
	S = 60,

	/// <summary>The key that US layouts label T.</summary>
	T = 61,

	/// <summary>The key that US layouts label U.</summary>
	U = 62,

	/// <summary>The key that US layouts label V.</summary>
	V = 63,

	/// <summary>The key that US layouts label W.</summary>
	W = 64,

	/// <summary>The key that US layouts label X.</summary>
	X = 65,

	/// <summary>The key that US layouts label Y.</summary>
	Y = 66,

	/// <summary>The key that US layouts label Z.</summary>
	Z = 67,

	/// <summary>The application (menu) key.</summary>
	Apps = 68,

	/// <summary>The Sleep key, which puts the computer to sleep.</summary>
	Sleep = 69,

	/// <summary>The 0 key on the numeric keypad.</summary>
	NumPad0 = 70,

	/// <summary>The 1 key on the numeric keypad.</summary>
	NumPad1 = 71,

	/// <summary>The 2 key on the numeric keypad.</summary>
	NumPad2 = 72,

	/// <summary>The 3 key on the numeric keypad.</summary>
	NumPad3 = 73,

	/// <summary>The 4 key on the numeric keypad.</summary>
	NumPad4 = 74,

	/// <summary>The 5 key on the numeric keypad.</summary>
	NumPad5 = 75,

	/// <summary>The 6 key on the numeric keypad.</summary>
	NumPad6 = 76,

	/// <summary>The 7 key on the numeric keypad.</summary>
	NumPad7 = 77,

	/// <summary>The 8 key on the numeric keypad.</summary>
	NumPad8 = 78,

	/// <summary>The 9 key on the numeric keypad.</summary>
	NumPad9 = 79,

	/// <summary>The multiply key on the numeric keypad.</summary>
	Multiply = 80,

	/// <summary>The add key on the numeric keypad.</summary>
	Add = 81,

	/// <summary>The separator key on the numeric keypad.</summary>
	Separator = 82,

	/// <summary>The subtract key on the numeric keypad.</summary>
	Subtract = 83,

	/// <summary>The decimal key on the numeric keypad.</summary>
	[SuppressMessage(
		"Naming",
		"CA1720:Identifier contains type name",
		Justification = "The member name is the canonical serialized name of the keypad decimal key and follows the established .NET keyboard naming."
	)]
	Decimal = 84,

	/// <summary>The divide key on the numeric keypad.</summary>
	Divide = 85,

	/// <summary>The F1 function key.</summary>
	F1 = 86,

	/// <summary>The F2 function key.</summary>
	F2 = 87,

	/// <summary>The F3 function key.</summary>
	F3 = 88,

	/// <summary>The F4 function key.</summary>
	F4 = 89,

	/// <summary>The F5 function key.</summary>
	F5 = 90,

	/// <summary>The F6 function key.</summary>
	F6 = 91,

	/// <summary>The F7 function key.</summary>
	F7 = 92,

	/// <summary>The F8 function key.</summary>
	F8 = 93,

	/// <summary>The F9 function key.</summary>
	F9 = 94,

	/// <summary>The F10 function key.</summary>
	F10 = 95,

	/// <summary>The F11 function key.</summary>
	F11 = 96,

	/// <summary>The F12 function key.</summary>
	F12 = 97,

	/// <summary>The F13 function key, which only extended keyboards have.</summary>
	F13 = 98,

	/// <summary>The F14 function key, which only extended keyboards have.</summary>
	F14 = 99,

	/// <summary>The F15 function key, which only extended keyboards have.</summary>
	F15 = 100,

	/// <summary>The F16 function key, which only extended keyboards have.</summary>
	F16 = 101,

	/// <summary>The F17 function key, which only extended keyboards have.</summary>
	F17 = 102,

	/// <summary>The F18 function key, which only extended keyboards have.</summary>
	F18 = 103,

	/// <summary>The F19 function key, which only extended keyboards have.</summary>
	F19 = 104,

	/// <summary>The F20 function key, which only extended keyboards have.</summary>
	F20 = 105,

	/// <summary>The F21 function key, which only extended keyboards have.</summary>
	F21 = 106,

	/// <summary>The F22 function key, which only extended keyboards have.</summary>
	F22 = 107,

	/// <summary>The F23 function key, which only extended keyboards have.</summary>
	F23 = 108,

	/// <summary>The F24 function key, which only extended keyboards have.</summary>
	F24 = 109,

	/// <summary>The Browser Back key, which goes back in the history.</summary>
	BrowserBack = 110,

	/// <summary>The Browser Forward key, which goes forward in the history.</summary>
	BrowserForward = 111,

	/// <summary>The Browser Refresh key, which reloads the page.</summary>
	BrowserRefresh = 112,

	/// <summary>The Browser Stop key, which stops loading the page.</summary>
	BrowserStop = 113,

	/// <summary>The Browser Search key, which opens the search page.</summary>
	BrowserSearch = 114,

	/// <summary>The Browser Favorites key, which opens the favorites.</summary>
	BrowserFavorites = 115,

	/// <summary>The Browser Home key, which opens the home page.</summary>
	BrowserHome = 116,

	/// <summary>The Volume Mute key, which silences the system sound.</summary>
	VolumeMute = 117,

	/// <summary>The Volume Down key, which lowers the system sound.</summary>
	VolumeDown = 118,

	/// <summary>The Volume Up key, which raises the system sound.</summary>
	VolumeUp = 119,

	/// <summary>The Media Next Track key, which skips to the next track.</summary>
	MediaNextTrack = 120,

	/// <summary>The Media Previous Track key, which returns to the previous track.</summary>
	MediaPreviousTrack = 121,

	/// <summary>The Media Stop key, which stops playback.</summary>
	MediaStop = 122,

	/// <summary>The Media Play/Pause key, which toggles playback.</summary>
	MediaPlayPause = 123,

	/// <summary>The Launch Mail key, which opens the default mail application.</summary>
	LaunchMail = 124,

	/// <summary>The Select Media key, which opens the default media player.</summary>
	SelectMedia = 125,

	/// <summary>The first launch-application key, which opens the application that the system assigns to it.</summary>
	LaunchApplication1 = 126,

	/// <summary>The second launch-application key, which opens the application that the system assigns to it.</summary>
	LaunchApplication2 = 127,

	/// <summary>The semicolon key (<c>;</c> and <c>:</c> on US layouts).</summary>
	Semicolon = 128,

	/// <summary>The equals key (<c>=</c> and <c>+</c> on US layouts).</summary>
	Equals = 129,

	/// <summary>The comma key (<c>,</c> and <c>&lt;</c> on US layouts).</summary>
	Comma = 130,

	/// <summary>The minus key (<c>-</c> and <c>_</c> on US layouts).</summary>
	Minus = 131,

	/// <summary>The period key (<c>.</c> and <c>&gt;</c> on US layouts).</summary>
	Period = 132,

	/// <summary>The slash key (<c>/</c> and <c>?</c> on US layouts).</summary>
	Slash = 133,

	/// <summary>The grave accent key (<c>`</c> and <c>~</c> on US layouts).</summary>
	Grave = 134,

	/// <summary>The ABNT C1 key on Brazilian keyboards.</summary>
	AbntC1 = 135,

	/// <summary>The ABNT C2 key on Brazilian keyboards.</summary>
	AbntC2 = 136,

	/// <summary>The left bracket key (<c>[</c> and <c>{</c> on US layouts).</summary>
	LeftBracket = 137,

	/// <summary>The backslash key (<c>\</c> and <c>|</c> on US layouts).</summary>
	Backslash = 138,

	/// <summary>The right bracket key (<c>]</c> and <c>}</c> on US layouts).</summary>
	RightBracket = 139,

	/// <summary>The apostrophe key (<c>'</c> and <c>"</c> on US layouts).</summary>
	Apostrophe = 140,

	/// <summary>The OEM-specific key (layout-dependent).</summary>
	Oem8 = 141,

	/// <summary>The additional backslash key on 102-key (ISO) layouts.</summary>
	IntlBackslash = 142,

	/// <summary>
	/// A press of the left mouse button, which a stroke with modifiers makes a modified click
	/// such as <c>Control+MouseLeft</c>.
	/// </summary>
	MouseLeft = 143,

	/// <summary>A press of the middle mouse button, usually the wheel.</summary>
	MouseMiddle = 144,

	/// <summary>A press of the right mouse button.</summary>
	MouseRight = 145,

	/// <summary>A press of the back button at the side of a mouse.</summary>
	MouseBack = 146,

	/// <summary>A press of the forward button at the side of a mouse.</summary>
	MouseForward = 147,

	/// <summary>The second press of the left mouse button in a quick double click.</summary>
	MouseLeftDouble = 148,

	/// <summary>The Shift key tapped twice in quick succession with no other input between the taps.</summary>
	ShiftDoubleTap = 149,

	/// <summary>The Control key tapped twice in quick succession with no other input between the taps.</summary>
	ControlDoubleTap = 150,

	/// <summary>
	/// The Alt key (Option on macOS) tapped twice in quick succession with no other input between the taps.
	/// </summary>
	AltDoubleTap = 151,

	/// <summary>
	/// The operating-system key tapped twice in quick succession with no other input between the taps.
	/// </summary>
	MetaDoubleTap = 152,
}
