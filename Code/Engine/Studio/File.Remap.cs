using System;

namespace GoldSrc.Studio;

partial class File
{
	private const int PaletteEntries = 256;

	private Dictionary<int, TextureRemap> _remaps;

	public byte[] RemapTexture( int index, int topColor, int bottomColor )
	{
		ref readonly var texture = ref Textures[index];

		if ( _remaps is not null || !TextureRemap.TryGetRange( texture.Name, out var low, out var mid, out var high ) )
			return null;

		var size = texture.Width * texture.Height;
		var palette = _textureData.AsSpan( texture.Index + size, PaletteEntries * 3 ).ToArray();

		ReplaceHue( palette, topColor, low, mid );

		if ( high != 0 )
			ReplaceHue( palette, bottomColor, mid + 1, high );

		var pixels = new byte[size * 4];

		for ( var i = 0; i < size; i++ )
		{
			palette.AsSpan( _textureData[texture.Index + i] * 3, 3 ).CopyTo( pixels.AsSpan( i * 4 ) );
			pixels[(i * 4) + 3] = byte.MaxValue;
		}

		return pixels;
	}

	public TextureRemap GetRemap( int index ) => _remaps?.GetValueOrDefault( index );

	private static void ReplaceHue( byte[] palette, int newHue, int start, int end )
	{
		for ( var i = start; i <= end; i++ )
			PaletteHue.Replace( ref palette[i * 3], ref palette[(i * 3) + 1], ref palette[(i * 3) + 2], newHue );
	}
}
