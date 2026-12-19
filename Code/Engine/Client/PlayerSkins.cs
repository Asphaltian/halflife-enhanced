using System;
using GoldSrc.Facepunch;
using GoldSrc.Studio;
using GoldSrcMount;

namespace GoldSrc;

public static class PlayerSkins
{
	private const int MaxSkins = 64;

	private static Dictionary<(Material Material, int TopColor, int BottomColor), Material> _skins = [];
	private static Queue<(Material Material, int TopColor, int BottomColor)> _order = [];

	public static void Clear()
	{
		_skins.Clear();
		_order.Clear();
	}

	public static Material Find( Studio.File file, Material source, Material material, int topColor, int bottomColor )
	{
		var index = Array.FindIndex( file.Textures, x => TextureRemap.IsRemapped( x.Name ) && source.Name.EndsWith( $"/{x.Name}.vmat", StringComparison.OrdinalIgnoreCase ) );

		if ( index < 0 )
			return material;

		var key = (material, topColor, bottomColor);

		if ( _skins.TryGetValue( key, out var skin ) )
			return skin;

		if ( CreateTexture( file, index, source, topColor, bottomColor ) is not { } texture )
			return material;

		if ( _order.Count == MaxSkins )
			_skins.Remove( _order.Dequeue() );

		skin = material.CreateCopy();
		skin.Set( "Color", texture );

		_order.Enqueue( key );

		return _skins[key] = skin;
	}

	private static Sandbox.Texture CreateTexture( Studio.File file, int index, Material source, int topColor, int bottomColor )
	{
		if ( file.GetRemap( index ) is not { } remap )
			return file.RemapTexture( index, topColor, bottomColor ) is { } pixels ? Upload( pixels, file.Textures[index].Width, file.Textures[index].Height ) : null;

		var color = source.GetTexture( "Color" );

		if ( FacepunchTextures.ReadPixels( color, TextureType.Opaque ) is not { } colors )
			return null;

		remap.Apply( colors, topColor, bottomColor );

		return Upload( colors, color.Width, color.Height );
	}

	private static Sandbox.Texture Upload( byte[] pixels, int width, int height )
	{
		var table = TextureUpload.TexGammaTable;

		for ( var i = 0; i < pixels.Length; i += 4 )
		{
			pixels[i] = table[pixels[i]];
			pixels[i + 1] = table[pixels[i + 1]];
			pixels[i + 2] = table[pixels[i + 2]];
		}

		return TextureUpload.CreateTexture( pixels, width, height, false );
	}
}
