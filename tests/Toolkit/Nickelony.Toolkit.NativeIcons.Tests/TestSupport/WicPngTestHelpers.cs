namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Holds small PNG files that the Windows Imaging Component wrote, with the 8-bit RGBA pixels each must decode to.
/// </summary>
internal static class WicPngTestHelpers
{
	/// <summary>The name, PNG file, expected pixels, width and height of each file.</summary>
	internal static IEnumerable<object[]> Cases()
	{
		yield return
		[
			"Gray1",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFAQAAAACh4ct1AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAASSURBVBjTY/BgOMOwimEFQw8ADfwC84hC3JEAAAAASUVORK5CYII="
			),

			Convert.FromBase64String(
				"AAAA//////8AAAD/AAAA//////8AAAD/AAAA////////////AAAA/wAAAP///////////wAAAP//////AAAA//////8AAAD//////wAAAP///////////wAAAP//////AAAA//////8AAAD/AAAA//////8AAAD/AAAA/wAAAP///////////wAAAP8="
			),

			7,
			5,
		];

		yield return
		[
			"Gray2",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFAgAAAADmQbGlAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAXSURBVBjTY5AUYXi5gWGWAsPkBob9GgAfiQR77zAe0QAAAABJRU5ErkJggg=="
			),

			Convert.FromBase64String(
				"AAAA/1VVVf+qqqr/VVVV/wAAAP9VVVX/VVVV//////+qqqr/qqqq/1VVVf+qqqr//////wAAAP+qqqr/VVVV/6qqqv+qqqr/AAAA/6qqqv8AAAD/qqqq/1VVVf8AAAD//////6qqqv8AAAD/AAAA/6qqqv////////////////8AAAD/qqqq/6qqqv8="
			),

			7,
			5,
		];

		yield return
		[
			"Gray4",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFBAAAAABpAUQFAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAiSURBVBjTY/j4UpmBYSJrogHD7h1sCQzP3YwdGG6maTcAAG3KCIj9nEKpAAAAAElFTkSuQmCC"
			),

			Convert.FromBase64String(
				"/////xEREf/u7u7/mZmZ/yIiIv8zMzP/AAAA/5mZmf8RERH/AAAA/1VVVf9mZmb/ERER/zMzM/+7u7v/u7u7/7u7u/+IiIj/AAAA/2ZmZv9mZmb/7u7u/3d3d/9ERET/ZmZm/zMzM/8zMzP/RERE/93d3f+ZmZn/ZmZm/2ZmZv8iIiL/u7u7/4iIiP8="
			),

			7,
			5,
		];

		yield return
		[
			"Gray8",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFCAAAAACs8akEAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAzSURBVBhXASgA1/8AY7/07GkTHgBCFalQ8+XxARAuF8k4yu0BnQKQvg3K/wTkIcNOI0GoZYcRrk1UGCIAAAAASUVORK5CYII="
			),

			Convert.FromBase64String(
				"Y2Nj/7+/v//09PT/7Ozs/2lpaf8TExP/Hh4e/0JCQv8VFRX/qamp/1BQUP/z8/P/5eXl//Hx8f8QEBD/Pj4+/1VVVf8eHh7/VlZW/yAgIP8NDQ3/nZ2d/5+fn/8vLy//7e3t//r6+v/ExMT/w8PD/4GBgf+ioqL/8vLy/0BAQP9jY2P/pKSk/0xMTP8="
			),

			7,
			5,
		];

		yield return
		[
			"Gray16",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFEAAAAAD8YXVHAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAABWSURBVBhXAUsAtP8D/npJzT0GU/MB0B4Og/YD3+MKu3824yALIQH1TnEDKdyaOywljQgDXg+9IgkAIBjFVv8EbiZPAlqnwOYCUq/y+RGuItvyLkofURRc3x1JNrD8iwAAAABJRU5ErkJggg=="
			),

			Convert.FromBase64String(
				"/f39/8fHx/+goKD/o6Oj/1JSUv9HR0f/paWl/15eXv+dnZ3/Hx8f/0RERP9VVVX/T09P/8jIyP9ZWVn/FBQU/0VFRf/R0dH/lpaW/4GBgf/Gxsb/ICAg/8XFxf/+/v7/bm5u/09PT/9aWlr/wMDA/3Jycv+3t7f/ERER/4+Pj/9BQUH/pKSk/xISEv8="
			),

			7,
			5,
		];

		yield return
		[
			"Palette1",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFAQMAAACzVGSbAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAGUExURcLZuWUW11fr4SMAAAACdFJOU/+ACA+zagAAAAlwSFlzAAAOwwAADsMBx2+oZAAAABJJREFUGNNjkGLIYljGcI1hFwAKVAK7ddbEKgAAAABJRU5ErkJggg=="
			),

			Convert.FromBase64String(
				"wtm5/8LZuf/C2bn/ZRbXgGUW14DC2bn/ZRbXgMLZuf9lFteAZRbXgMLZuf9lFteAwtm5/2UW14BlFteAwtm5/2UW14DC2bn/wtm5/2UW14BlFteAZRbXgGUW14DC2bn/ZRbXgMLZuf9lFteAZRbXgGUW14DC2bn/ZRbXgGUW14BlFteAwtm5/2UW14A="
			),

			7,
			5,
		];

		yield return
		[
			"Palette2",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFAgMAAAD09B5LAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAMUExURZUGaojsGp9jYYryGqPLEOcAAAAEdFJOU////4CtkirUAAAACXBIWXMAAA7DAAAOwwHHb6hkAAAAF0lEQVQY02Ng8WGY8IYhuIHhqQeD7w8AIM4FEoOciY4AAAAASUVORK5CYII="
			),

			Convert.FromBase64String(
				"lQZq/5UGav+I7Br/lQZq/4jsGv+VBmr/ivIagJ9jYf+I7Br/lQZq/5UGav+K8hqAn2Nh/4ryGoCI7Br/iOwa/5UGav+K8hqAn2Nh/5UGav+VBmr/ivIagJ9jYf+I7Br/iOwa/4jsGv+VBmr/n2Nh/4jsGv+VBmr/ivIagIjsGv+K8hqAivIagJ9jYf8="
			),

			7,
			5,
		];

		yield return
		[
			"Palette4",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFBAMAAAB7tOvrAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAwUExURREBTmDNDedCZ+zBeGs+zB8cxWVNUuC3KB8RZ7+meZ45ri7K0fXk93/l2+qV4RBIDEOxGFIAAAAQdFJOU////////////////////4ANm945AAAACXBIWXMAAA7DAAAOwwHHb6hkAAAAIklEQVQY02P4us0vgYGl63sCwxvRuQEMtYeqAhh23NpnAACF8Aq2WD+vIQAAAABJRU5ErkJggg=="
			),

			Convert.FromBase64String(
				"EEgMgB8cxf8uytH/ZU1S/2s+zP/qleH/ZU1S/xEBTv9rPsz/HxFn/545rv8QSAyA4Lco/2VNUv/qleH/9eT3/2DNDf8fHMX/v6Z5/3/l2/8fHMX/4Lco/3/l2//15Pf/50Jn/+C3KP+eOa7/HxzF/y7K0f8fEWf/f+Xb/545rv8uytH/6pXh/+zBeP8="
			),

			7,
			5,
		];

		yield return
		[
			"Palette8",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFBAMAAAB7tOvrAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAwUExURfng6C6ZLJmH0KM72L0//EdZRguZ9YJg6SOtizso3jHyS1mhDWVZLxDZclmUkQ2qNnNQi9gAAAAQdFJOU////////////////////4ANm945AAAACXBIWXMAAA7DAAAOwwHHb6hkAAAAIklEQVQY02M44FC7gaFLsDqA4dQsPwGGnbJuExhkHu2aAABypQlKaq6y8wAAAABJRU5ErkJggg=="
			),

			Convert.FromBase64String(
				"ZVkv//ng6P+9P/z/+eDo/4Jg6f8Q2XL/WaEN/yOti/8x8kv/Lpks/y6ZLP+CYOn/WaEN/0dZRv9lWS//MfJL/zso3v8x8kv/vT/8/1mUkf8umSz/WaEN/zso3v8umSz/ENly/70//P8LmfX/Oyje/y6ZLP9lWS//WZSR/5mH0P9ZoQ3/MfJL/zso3v8="
			),

			7,
			5,
		];

		yield return
		[
			"Rgb8",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFCAIAAAAG+GGPAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAB5SURBVBhXAW4Akf8BaPFOF5jl5wT3CLYk+dEtGTOmiVElALLt+FcCw6eyTk3p9AAQGwMVCmJz5AN6O/7Z6+6GMFSO8rum8OGEO5RmalwD8AGCoRF8J5H2rvn+KCFMXcAyOwVlAwEyN6GENTDYgTNhwO4e9lrzxh/dui+ENAVVdUWhAAAAAElFTkSuQmCC"
			),

			Convert.FromBase64String(
				"aPFO/3+JM/9mjSr/bkNO/2cUe/+ARyH/CZhG/7Lt+P9XAsP/p7JO/03p9P8AEBv/AxUK/2Jz5P/TsXr/bkSM/xCrwf+8vJX/BFY5/4dwtf/a2yj/WVm//wRfIf8xFmf/JGJ8/zx9pv++Nt//B43o/y1elv+54pD/pVT8/5e8fP9Xuof/5Gt5/5RZav8="
			),

			7,
			5,
		];

		yield return
		[
			"Rgba8",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFCAYAAACJmvbYAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAACcSURBVBhXAZEAbv8DWRnel5vMI4vcXfHj28W2BM1pJ1bbTnlxw9ktkQOtvvYz6KK4m9RbnZjH7WEtWswaAoHjvswDuKytAQqzGHNmMP38qt7a8D7zgjfftLyt8uX0AV7kSdMDWRnjDMa8HsapSSgRMTNdSKOjESgV9M5C0FQIZAPZjRPBZsLG/Bg7vqXnT0/u0qFCqt7ZwagAYnE6IENMIek+C74AAAAASUVORK5CYII="
			),

			Convert.FromBase64String(
				"WRnel8fYktY/yTpO+inTK0p9kGsAjMGmwx+N5NnKZX64czNFT/nT4Wt+NLO0SXyR201cZ9LuIFIKsxhzcOMVbxrB719YtHGWN2gtQylNIUSHMWoXXnLvRS1moCDM3O9Qw/sNuyBULqc5RPW3MI63ywjGiuOAWFt9vtVjC6c3h1E15pwmFW6JFiLgEao="
			),

			7,
			5,
		];

		yield return
		[
			"Rgb8Interlaced",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFCAIAAAFx/1EZAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAB/SURBVBhXAXQAi/8AjqY4AFdGegO61XE/Mc0D0ymVM6nVAfOKMLfxDwPws30IY9hL8gMzUhgDYTURhNvguxvlAxKReenwSO4OEwHzx9E0P9rf/csD0Rro2v3l0avvvSPEoQdtd4rdFEsCAHoX4QKkfegRmhv5P2dqHl/X4PQEABR3NpEsdUu3AAAAAElFTkSuQmCC"
			),

			Convert.FromBase64String(
				"jqY4/2E1Ef/TKZX/tPXo/1dGev8VlVn/nL0f/9Ea6P9CCln/8rAb/zZ70f+8RNX/1axH/36hJf/ws33/QquB/4C8Fv9kwPz/i1AO/yq4vf94eh//ehfh/wKkff/oEZr/G/k//2dqHv9f1+D/9AQA/7rVcf/zx9H/84ow/ycGq/+cmwX/BgN2/6p7P/8="
			),

			7,
			5,
		];

		yield return
		[
			"Rgba8Interlaced",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFCAYAAAH+ncZOAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAACiSURBVBhXAZcAaP8AxryXSAAO3atqAEETx3OfqwvdAB/L4XXOGPTKAvaq7un4Jxp9A1TTKNjC9V/P59LNvUKjk0UDJObw3C/9DFF0vUWUAHNaFw3LKZYiC7TiQQNXk949QTV61v/VuiwAWNRpwNpJiBjWifQNEq0M34Gy5ytXt1ooIxEwogNjxUgWO/uk2hSep5roMBrAH+s116y2XAOdJyYM1adHo20AGhEAAAAASUVORK5CYII="
			),

			Convert.FromBase64String(
				"xryXSCTm8Nwfy+F1QXCEvw7dq2qU9Yfzzhj0yljUacDaSYgY1on0DRKtDN+BsucrV7daKCMRMKJU0yjYc1oXDexeczvLKZYiXQEG2gu04kFwo5ayjy98du83JiH2/jSxbAU6iJVGxTAiNOsvv0mzdEETx3OQwOlDFXXPXu6pOQifqwvde4NHUMY/Dkc="
			),

			7,
			5,
		];

		yield return
		[
			"Rgb16",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFEAIAAABWaL3MAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAADiSURBVBhXAdcAKP8AgBOZEAOM9FfbfX9J9abzY773hL9JgSCvrT8SKYcrTW7h1614xXQj7vnsAcRCnHr8bdM/Sx00EYnpbqUg4dwmxfVzmu0b6bDDGZoQRIsAb/eEneBBAQGN0vecrpDaJGWoN+k9IzQSsMlLqkYs5l7kF+VPgfY0RKEE909HrHlmq0EDKC4N4dgH8vBRWoTkgbIgP0kmroh8mrUdtoGz7QdBMZrm6cBx/jH67TCpAbsdDMxDr408CQUFYEEiZ8yihwkgr9clepfB9MZgXVbk7AYpRFjwl78u8QoaaZ2xC582AAAAAElFTkSuQmCC"
			),

			Convert.FromBase64String(
				"gJgE//Pbf//18r7/hEkh/60Sh/9N4a3/xST5/8Oc+/+X5zD/IFVQ//waw//pBIb/g0eG/3rjx/+N967/aFzl/6OQlf/v1nv/07v8/wdc8/9O1J7/bogv/1zDDv8ByZr/J0s//zI2pP9OL4v/S3zE/7oNQ/9IFkj/iXzq/5IrD/8pH2//fwuY/9aixv8="
			),

			7,
			5,
		];

		yield return
		[
			"Rgba16",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAcAAAAFEAYAAADZCiqbAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAEoSURBVChTAR0B4v4D+tfIzItNO/0kBiH8EpKcwt0SJmHYafzLwxx/MXoBvyuoPFSFiQcCTUPoWXMxPuRyCoayo80HJhAAzp0kS/Khc9PZUP5CwEVD/7hhDFt0X8KtMcPDXL1LKgknrrYlUBprv/QKk6D24+ruEPgrYnmMSwICZtVHQRnLJZGV3SQGKl7FAL2Pg5cLOxhRwnJ0B3bz3vgStE1l9cAe+v5+17ECL5B9qPqAEsja7/oDEy/SbF2lYbw3a2HFac7y3oQcWWEN7XyRXygrnXG5jH+u/hqx/BEs7MzYf6v5PnLlWd4jKd8Bp2wBc3qRAN9xwrltaB6m/CashU00IgV7sQ+0+r8VvrHK4HWINVD3qe3h1QcvKvWT4QWZfLAkape7+7FdPYzoX50+JgAAAABJRU5ErkJggg=="
			),

			Convert.FromBase64String(
				"+siLPKGFV7ktaARZ2LN76xStxXdNr5QgMAkXNc4k8nPY/cBEuAx0wjLDvSootVBr85P26hEreUs0awuYbiLqCXWPf9ryNzMIOQRGifJq93q4q0E7LQhirYR1D00B21QP2LSzlzZ1eLxg7rEN5e9YyXOQ38Lgr9tuLdFWfSjmB12uNrA+tmBERDOE2j4="
			),

			7,
			5,
		];

		yield return
		[
			"Rgb8Interlaced3x3",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAMAAAADCAIAAAGuTRJ+AAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAqSURBVBhXY9hdv5VB3iOWMcjSgdnFlWHXoxBmfnV3Bve/ppdSfsXP/QYArL8MFypx4FkAAAAASUVORK5CYII="
			),

			Convert.FromBase64String("u3+1/7riVP8fSF3/R/01/9Jk+v9fnfb/UjlA/2yYcf9VfYX/"),
			3,
			3,
		];

		yield return
		[
			"Rgb8Interlaced1x1",

			Convert.FromBase64String(
				"iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAAHncGNIAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAJcEhZcwAADsMAAA7DAcdvqGQAAAAMSURBVBhXY1BYdgcAAowBo1kznwkAAAAASUVORK5CYII="
			),

			Convert.FromBase64String("IKbc/w=="),
			1,
			1,
		];
	}
}
