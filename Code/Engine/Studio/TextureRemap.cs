using System;
using System.Globalization;

namespace GoldSrc.Studio;

public sealed class TextureRemap
{
	private const string PlayerTexture = "DM_Base.bmp";
	private const string RemapPrefix = "Remap";
	private const int RemapNameLength = 22;
	private const int RemapCNameLength = 18;
	private const int ColorLength = 6;

	public static TextureRemap None { get; } = new( "", "" );

	private readonly HashSet<int> _top;
	private readonly HashSet<int> _bottom;

	public TextureRemap( string top, string bottom )
	{
		_top = ReadColors( top );
		_bottom = ReadColors( bottom );
	}

	public static bool IsRemapped( string name ) => TryGetRange( name, out _, out _, out _ );

	public static bool TryGetRange( string name, out int low, out int mid, out int high )
	{
		low = 160;
		mid = 191;
		high = 223;

		if ( name.Equals( PlayerTexture, StringComparison.OrdinalIgnoreCase ) )
			return true;

		if ( !name.StartsWith( RemapPrefix, StringComparison.OrdinalIgnoreCase ) )
			return false;

		if ( name.Length != RemapNameLength && (name.Length != RemapCNameLength || name[5] is not ('C' or 'c')) )
			return false;

		low = Common.Atoi( name.Substring( 7, 3 ) );
		mid = Common.Atoi( name.Substring( 11, 3 ) );
		high = name.Length == RemapNameLength ? Common.Atoi( name.Substring( 15, 3 ) ) : 0;

		return true;
	}

	private static HashSet<int> ReadColors( string text )
	{
		var colors = new HashSet<int>();

		for ( var i = 0; i + ColorLength <= text.Length; i += ColorLength )
			colors.Add( int.Parse( text.AsSpan( i, ColorLength ), NumberStyles.HexNumber, CultureInfo.InvariantCulture ) );

		return colors;
	}

	public void ToMask( byte[] pixels )
	{
		for ( var i = 0; i < pixels.Length; i += 4 )
		{
			var color = (pixels[i] << 16) | (pixels[i + 1] << 8) | pixels[i + 2];

			pixels[i] = _top.Contains( color ) ? byte.MaxValue : byte.MinValue;
			pixels[i + 1] = _bottom.Contains( color ) ? byte.MaxValue : byte.MinValue;
			pixels[i + 2] = byte.MinValue;
		}
	}

	public void Apply( byte[] pixels, int? topColor, int? bottomColor )
	{
		for ( var i = 0; i < pixels.Length; i += 4 )
		{
			var color = (pixels[i] << 16) | (pixels[i + 1] << 8) | pixels[i + 2];
			var hue = _top.Contains( color ) ? topColor : _bottom.Contains( color ) ? bottomColor : null;

			if ( hue is { } newHue )
				PaletteHue.Replace( ref pixels[i], ref pixels[i + 1], ref pixels[i + 2], newHue );
		}
	}
}
