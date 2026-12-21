using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace GoldSrc.GameUI;

public static class StoreArt
{
	private readonly record struct Glow( int X, int Y, int Wide, int Tall, int Dilate, float Sigma, float Gain, int Peak );

	private const string Address = "https://cdn.cloudflare.steamstatic.com/steam/apps/70/";
	private const string PageAddress = $"{Address}page_bg_raw.jpg";

	private const int LayoutWide = 3840;
	private const int LayoutTall = 1600;
	private const int BackgroundDownscale = 2;
	private const float PageScale = 1.978f;
	private const float PageX = -2.6f;
	private const float PageY = -0.68f;
	private const int FillX = 2700;
	private const int FillFade = 136;
	private const int FillSourceX = 990;
	private const int FillSeamY = 780;
	private const int FillSeamFade = 70;

	private const int LogoWide = 800;
	private const int LogoTall = 86;
	private const int LogoCapTall = 45;
	private const int LogoBoundsX = 13;
	private const int LogoBoundsY = 19;
	private const int LogoBoundsWide = 775;
	private const int LogoBoundsTall = 47;
	private const int SolidAlpha = 128;

	private const int BlurredTall = 270;

	private static readonly (int Page, int Original)[] ToneKnots =
	[
		(0, 0), (1, 1), (2, 2), (3, 2), (4, 3), (5, 4), (6, 5), (7, 6), (8, 6), (9, 7), (10, 8), (11, 9), (12, 10),
		(14, 11), (15, 13), (17, 14), (19, 15), (20, 17), (23, 19), (25, 20), (28, 22), (30, 24), (32, 26), (34, 27),
		(35, 28), (36, 28), (37, 29), (38, 32), (39, 32), (41, 34), (110, 95)
	];

	private static readonly (int Left, int Top)[] LogoGlyphs = [(13, 19), (97, 19), (209, 19), (321, 19), (390, 37), (459, 20), (561, 19), (656, 20), (760, 20)];

	private static readonly int[] BlurredWides = [466, 394, 507, 433];

	private static readonly Glow Blurred = new( 132, 87, 1602, 98, 4, 14.5f, 0.46f, 136 );
	private static readonly Glow BlurredBlip = new( 132, 86, 1602, 100, 4, 14.75f, 0.84f, 248 );
	private static readonly Glow Blip = new( 12, 19, 776, 46, 2, 4f, 1.11f, 255 );
	private static readonly Glow Blip2 = new( 13, 17, 774, 50, 5, 2.938f, 1.07f, 255 );

	private static Dictionary<string, Texture> _textures = new( StringComparer.OrdinalIgnoreCase );
	private static Dictionary<Glow, Task<Color32[]>> _glows = [];
	private static Task<bool> _sources;
	private static Bitmap _page;
	private static Bitmap _logo;

	public static void ShowLoadingScreen() => LoadingScreen.Media = PageAddress;

	public static Texture Background()
	{
		return Get( "background", LayoutWide / BackgroundDownscale, LayoutTall / BackgroundDownscale, () => GameTask.RunInThreadAsync( BuildBackground ), 255 );
	}

	public static Texture Find( string name )
	{
		if ( name.Equals( "resource/logo", StringComparison.OrdinalIgnoreCase ) )
			return Get( name, LogoWide, LogoTall, () => GameTask.RunInThreadAsync( () => White( _logo.GetPixels32() ) ) );

		if ( name.Equals( "resource/logo_blip", StringComparison.OrdinalIgnoreCase ) )
			return Get( name, LogoWide, LogoTall, () => GlowTask( Blip, LogoWide, LogoTall ) );

		if ( name.Equals( "resource/logo_blip2", StringComparison.OrdinalIgnoreCase ) )
			return Get( name, LogoWide, LogoTall, () => GlowTask( Blip2, LogoWide, LogoTall ) );

		for ( var i = 0; i < BlurredWides.Length; i++ )
		{
			var index = i;

			if ( name.Equals( $"resource/logo_big_blurred_{i}", StringComparison.OrdinalIgnoreCase ) )
				return Get( name, BlurredWides[i], BlurredTall, () => BlurredTile( Blurred, index ) );

			if ( name.Equals( $"resource/logo_big_blurred_blip_{i}", StringComparison.OrdinalIgnoreCase ) )
				return Get( name, BlurredWides[i], BlurredTall, () => BlurredTile( BlurredBlip, index ) );
		}

		return null;
	}

	private static Texture Get( string name, int wide, int tall, Func<Task<Color32[]>> build, byte alpha = 0 )
	{
		if ( _textures.TryGetValue( name, out var texture ) )
			return texture;

		var initial = new byte[wide * tall * 4];

		for ( var i = 3; i < initial.Length; i += 4 )
			initial[i] = alpha;

		texture = Texture.Create( wide, tall ).WithDynamicUsage().WithData( initial ).Finish();

		_textures[name] = texture;
		_ = Fill( texture, build );

		return texture;
	}

	private static async Task Fill( Texture texture, Func<Task<Color32[]>> build )
	{
		_sources ??= LoadSources();

		if ( !await _sources )
			return;

		texture.Update( await build() );
	}

	private static Task<Color32[]> GlowTask( Glow glow, int wide, int tall )
	{
		if ( !_glows.TryGetValue( glow, out var task ) )
			_glows[glow] = task = GameTask.RunInThreadAsync( () => BuildGlow( glow, wide, tall ) );

		return task;
	}

	private static async Task<bool> LoadSources()
	{
		byte[] page;
		byte[] logo;

		try
		{
			page = await Http.RequestBytesAsync( PageAddress );
			logo = await Http.RequestBytesAsync( $"{Address}logo.png" );
		}
		catch ( HttpRequestException )
		{
			return false;
		}
		catch ( TaskCanceledException )
		{
			return false;
		}
		catch ( InvalidOperationException )
		{
			return false;
		}

		return await GameTask.RunInThreadAsync( () => Decode( page, logo ) );
	}

	private static bool Decode( byte[] pageData, byte[] logoData )
	{
		var page = Bitmap.CreateFromBytes( pageData );

		if ( page is null || Bitmap.CreateFromBytes( logoData ) is not { } logo )
			return false;

		var canvas = BuildLogo( logo );

		logo.Dispose();

		if ( canvas is null )
			return false;

		_page = page;
		_logo = canvas;

		return true;
	}

	private static Bitmap BuildLogo( Bitmap logo )
	{
		var pixels = logo.GetPixels32();
		var wide = logo.Width;
		var tall = logo.Height;
		var runs = new List<(int Start, int End)>();

		for ( var x = 0; x < wide; x++ )
		{
			if ( !ColumnSolid( pixels, wide, tall, x ) )
				continue;

			if ( runs.Count > 0 && runs[^1].End == x - 1 )
				runs[^1] = (runs[^1].Start, x);
			else
				runs.Add( (x, x) );
		}

		if ( runs.Count != LogoGlyphs.Length )
			return null;

		var (capTop, capBottom) = SolidRows( pixels, wide, tall, runs[0].Start, runs[0].End );
		var scale = (float)LogoCapTall / (capBottom - capTop + 1);
		var canvas = new Bitmap( LogoWide, LogoTall );

		for ( var i = 0; i < runs.Count; i++ )
		{
			var left = i == 0 ? 0 : ((runs[i - 1].End + runs[i].Start) / 2) + 1;
			var right = i == runs.Count - 1 ? wide - 1 : (runs[i].End + runs[i + 1].Start) / 2;
			var (top, _) = SolidRows( pixels, wide, tall, runs[i].Start, runs[i].End );

			using var glyph = logo.Crop( new Rect( left, 0, right - left + 1, tall ) );

			Place( canvas, glyph, LogoGlyphs[i].Left - ((runs[i].Start - left) * scale), LogoGlyphs[i].Top - (top * scale), (right - left + 1) * scale, tall * scale );
		}

		return canvas;
	}

	private static void Place( Bitmap canvas, Bitmap source, float x, float y, float wide, float tall )
	{
		using var scaled = source.Resize( (int)MathF.Round( wide ), (int)MathF.Round( tall ) );

		canvas.DrawBitmap( scaled, new Rect( MathF.Round( x ), MathF.Round( y ), scaled.Width, scaled.Height ) );
	}

	private static bool ColumnSolid( Color32[] pixels, int wide, int tall, int x )
	{
		for ( var y = 0; y < tall; y++ )
		{
			if ( pixels[(y * wide) + x].a >= SolidAlpha )
				return true;
		}

		return false;
	}

	private static (int Top, int Bottom) SolidRows( Color32[] pixels, int wide, int tall, int x0, int x1 )
	{
		var top = -1;
		var bottom = -1;

		for ( var y = 0; y < tall; y++ )
		{
			for ( var x = x0; x <= x1; x++ )
			{
				if ( pixels[(y * wide) + x].a < SolidAlpha )
					continue;

				if ( top < 0 )
					top = y;

				bottom = y;
				break;
			}
		}

		return (top, bottom);
	}

	private static Color32[] BuildBackground()
	{
		var wide = LayoutWide / BackgroundDownscale;
		var tall = LayoutTall / BackgroundDownscale;
		var scale = PageScale / BackgroundDownscale;
		var tone = new byte[256];

		for ( var i = 0; i < tone.Length; i++ )
			tone[i] = Tone( i );

		using var canvas = new Bitmap( wide, tall );

		canvas.Clear( Color.Black );
		Place( canvas, _page, PageX / BackgroundDownscale, PageY / BackgroundDownscale, _page.Width * scale, _page.Height * scale );

		var source = canvas.GetPixels32();
		var levels = new byte[source.Length];

		for ( var i = 0; i < levels.Length; i++ )
			levels[i] = tone[((source[i].r * 299) + (source[i].g * 587) + (source[i].b * 114)) / 1000];

		var pixels = new Color32[source.Length];

		for ( var y = 0; y < tall; y++ )
		{
			for ( var x = 0; x < wide; x++ )
			{
				var value = (float)levels[(y * wide) + x];
				var fill = x - (FillX / BackgroundDownscale);

				if ( fill > 0 )
					value = MathX.Lerp( value, FillLevel( levels, wide, tall, fill, y ), fill / (float)(FillFade / BackgroundDownscale) );

				var level = (byte)MathF.Round( value );

				pixels[(y * wide) + x] = new Color32( level, level, level, 255 );
			}
		}

		return pixels;
	}

	private static float FillLevel( byte[] levels, int wide, int tall, int x, int y )
	{
		var sourceX = FillSourceX / BackgroundDownscale;
		var seam = FillSeamY / BackgroundDownscale;
		var last = wide - (FillX / BackgroundDownscale) - 1;
		var upper = levels[(Math.Clamp( (2 * seam) - y, 0, tall - 1 ) * wide) + sourceX + last - x];
		var lower = levels[(y * wide) + sourceX + x];

		return MathX.Lerp( upper, lower, (y - seam) / (float)(FillSeamFade / BackgroundDownscale) );
	}

	private static byte Tone( int luminance )
	{
		if ( luminance <= ToneKnots[0].Page )
			return (byte)ToneKnots[0].Original;

		for ( var i = 1; i < ToneKnots.Length; i++ )
		{
			if ( luminance > ToneKnots[i].Page )
				continue;

			var (p0, o0) = ToneKnots[i - 1];
			var (p1, o1) = ToneKnots[i];

			return (byte)MathF.Round( o0 + ((o1 - o0) * (float)(luminance - p0) / (p1 - p0)) );
		}

		return (byte)ToneKnots[^1].Original;
	}

	private static async Task<Color32[]> BlurredTile( Glow glow, int index )
	{
		var total = 0;

		foreach ( var wide in BlurredWides )
			total += wide;

		var pixels = await GlowTask( glow, total, BlurredTall );
		var left = 0;

		for ( var i = 0; i < index; i++ )
			left += BlurredWides[i];

		var tile = new Color32[BlurredWides[index] * BlurredTall];

		for ( var y = 0; y < BlurredTall; y++ )
			Array.Copy( pixels, (y * total) + left, tile, y * BlurredWides[index], BlurredWides[index] );

		return tile;
	}

	private static Color32[] BuildGlow( Glow glow, int wide, int tall )
	{
		using var bounds = _logo.Crop( new Rect( LogoBoundsX, LogoBoundsY, LogoBoundsWide, LogoBoundsTall ) );
		using var canvas = new Bitmap( wide, tall );

		Place( canvas, bounds, glow.X, glow.Y, glow.Wide, glow.Tall );

		var source = canvas.GetPixels32();
		var alpha = new float[source.Length];

		for ( var i = 0; i < source.Length; i++ )
			alpha[i] = source[i].a;

		alpha = Gaussian( Dilate( alpha, wide, tall, glow.Dilate ), wide, tall, glow.Sigma );

		var pixels = new Color32[alpha.Length];

		for ( var i = 0; i < pixels.Length; i++ )
			pixels[i] = new Color32( 255, 255, 255, (byte)MathF.Round( Math.Min( alpha[i] * glow.Gain, glow.Peak ) ) );

		return pixels;
	}

	private static Color32[] White( Color32[] pixels )
	{
		for ( var i = 0; i < pixels.Length; i++ )
			pixels[i] = new Color32( 255, 255, 255, pixels[i].a );

		return pixels;
	}

	private static float[] Dilate( float[] source, int wide, int tall, int radius )
	{
		var result = source.AsSpan().ToArray();

		for ( var dy = -radius; dy <= radius; dy++ )
		{
			for ( var dx = -radius; dx <= radius; dx++ )
			{
				if ( (dx * dx) + (dy * dy) > radius * radius )
					continue;

				for ( var y = 0; y < tall; y++ )
				{
					var sy = (((y - dy) % tall) + tall) % tall;

					for ( var x = 0; x < wide; x++ )
					{
						var sx = (((x - dx) % wide) + wide) % wide;

						result[(y * wide) + x] = Math.Max( result[(y * wide) + x], source[(sy * wide) + sx] );
					}
				}
			}
		}

		return result;
	}

	private static float[] Gaussian( float[] source, int wide, int tall, float sigma )
	{
		var radius = (int)MathF.Ceiling( sigma * 3 );
		var kernel = new float[(radius * 2) + 1];
		var sum = 0f;

		for ( var i = -radius; i <= radius; i++ )
			sum += kernel[i + radius] = MathF.Exp( -(i * i) / (2 * sigma * sigma) );

		for ( var i = 0; i < kernel.Length; i++ )
			kernel[i] /= sum;

		var rows = new float[source.Length];
		var result = new float[source.Length];

		for ( var y = 0; y < tall; y++ )
		{
			for ( var x = 0; x < wide; x++ )
			{
				var value = 0f;

				for ( var k = -radius; k <= radius; k++ )
				{
					if ( x + k >= 0 && x + k < wide )
						value += source[(y * wide) + x + k] * kernel[k + radius];
				}

				rows[(y * wide) + x] = value;
			}
		}

		for ( var y = 0; y < tall; y++ )
		{
			for ( var x = 0; x < wide; x++ )
			{
				var value = 0f;

				for ( var k = -radius; k <= radius; k++ )
				{
					if ( y + k >= 0 && y + k < tall )
						value += rows[((y + k) * wide) + x] * kernel[k + radius];
				}

				result[(y * wide) + x] = value;
			}
		}

		return result;
	}
}
