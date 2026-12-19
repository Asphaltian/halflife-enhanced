using System;
using TextureFlags = GoldSrc.Studio.TextureFlags;

namespace GoldSrc.Facepunch;

public static class FacepunchMaterials
{
	private static Dictionary<Material, Material> _materials = [];

	public static void Clear() => _materials.Clear();

	public static Material Find( Material source ) => source is null ? null : _materials.GetValueOrDefault( source, source );

	public static void Add( Sandbox.Model model, Studio.File file )
	{
		if ( model is null || model.IsError )
			return;

		foreach ( var source in model.Materials )
		{
			if ( source is null || _materials.ContainsKey( source ) )
				continue;

			var index = Array.FindIndex( file.Textures, x => source.Name.EndsWith( $"/{x.Name}.vmat", StringComparison.OrdinalIgnoreCase ) );

			if ( index >= 0 )
				_materials[source] = Create( source, file.Textures[index] );
		}
	}

	private static Material Create( Material source, in Studio.Texture texture )
	{
		var masked = (texture.Flags & TextureFlags.Masked) != 0;
		var material = Material.Create( source.Name, "goldsrc_studio" );

		material.Set( "Color", FacepunchTextures.CreateStudio( source.GetTexture( "Color" ), masked, (texture.Flags & TextureFlags.NoMips) == 0 ) );
		material.Set( "g_vTextureSize", new Vector2( texture.Width, texture.Height ) );
		material.SetFeature( "F_FLATSHADE", (texture.Flags & TextureFlags.FlatShade) != 0 ? 1 : 0 );
		material.SetFeature( "F_CHROME", (texture.Flags & TextureFlags.Chrome) != 0 ? 1 : 0 );
		material.SetFeature( "F_ADDITIVE", (texture.Flags & TextureFlags.Additive) != 0 ? 1 : 0 );
		material.SetFeature( "F_MASKED", masked ? 1 : 0 );

		return material;
	}
}
