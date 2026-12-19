using System;
using GoldSrcMount;

namespace GoldSrc.Facepunch;

public static class FacepunchTextures
{
	private const int SpriteIndexAlpha = 2;
	private const int SpriteAlphaTest = 3;

	private static Dictionary<(Texture Source, TextureType Type, bool Mipmap), Texture> _textures = [];

	public static void Clear() => _textures.Clear();

	public static Texture CreateSprite( Texture source, int format )
	{
		return Create( source, format switch
		{
			SpriteIndexAlpha => TextureType.AlphaGradient,
			SpriteAlphaTest => TextureType.Alpha,
			_ => TextureType.Opaque
		} );
	}

	public static Texture CreateDecal( Texture source ) => Create( source, TextureType.AlphaGradient );

	public static Texture CreateStudio( Texture source, bool masked, bool mipmap ) => Create( source, masked ? TextureType.Alpha : TextureType.Opaque, mipmap );

	internal static byte[] ReadPixels( Texture source, TextureType type )
	{
		if ( source is null || source.IsError )
			return null;

		var pixels = new byte[source.Width * source.Height * 4];

		source.GetPixels( (0, 0, source.Width, source.Height), 0, 0, pixels.AsSpan(), ImageFormat.RGBA8888 );

		for ( var i = 0; i < pixels.Length; i += 4 )
		{
			if ( type == TextureType.Opaque )
				pixels[i + 3] = byte.MaxValue;
			else if ( type == TextureType.Alpha && pixels[i + 3] == 0 )
				pixels.AsSpan( i, 4 ).Clear();
		}

		return pixels;
	}

	private static Texture Create( Texture source, TextureType type, bool mipmap = true )
	{
		if ( source is not null && _textures.TryGetValue( (source, type, mipmap), out var texture ) )
			return texture;

		if ( ReadPixels( source, type ) is not { } pixels )
			return source;

		TextureUpload.ApplyGamma( pixels, source.Width, source.Height, type );

		return _textures[(source, type, mipmap)] = TextureUpload.CreateTexture( pixels, source.Width, source.Height, mipmap );
	}
}
