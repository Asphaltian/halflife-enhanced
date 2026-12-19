using System;
using GoldSrcMount;

namespace GoldSrc.Facepunch;

partial class FacepunchMap : IBrushModelHost
{
	private const string TexturesDirectory = "textures";

	private static readonly string[] TextureDirectories = ["valve_hd", "valve"];

	private readonly Dictionary<int, Sandbox.Model> _renderModels = [];
	private GoldSrcMount.BrushModel _brushModel;
	private Dictionary<string, char> _textureTypes;

	string IBrushModelHost.Ident => Server.FacepunchMountIdent;
	bool IBrushModelHost.HasLightVolumes => false;

	public Sandbox.Model CreateRenderModel( int subModel )
	{
		if ( _renderModels.TryGetValue( subModel, out var model ) )
			return model;

		_brushModel ??= new GoldSrcMount.BrushModel( this, $"{Server.GameDirectory}/{Name}" );

		return _renderModels[subModel] = _brushModel.CreateSubModel( subModel, $"{ScenePath}/{subModel}" );
	}

	byte[] IBrushModelHost.ReadFile( string path ) => Bsp;

	string IBrushModelHost.FindSky( string name ) => null;

	char IBrushModelHost.FindTextureType( string name )
	{
		_textureTypes ??= TextureTypes.Load( Server.ReadOverlayText( TextureTypes.FileName ) );

		return TextureTypes.Find( _textureTypes, name );
	}

	MipTex IBrushModelHost.FindTexture( int index, MipTex texture, IEnumerable<string> wadFiles )
	{
		if ( ReadTexture( _textures.GetValueOrDefault( index ), texture ) is { } drawn )
			return drawn;

		return ReadWadTexture( texture.Name, texture, wadFiles )
			?? (texture.Name.StartsWith( '-' ) && texture.Name.Length > 2 ? ReadWadTexture( $"-0{texture.Name[2..]}", texture, wadFiles ) : null);
	}

	private static MipTex ReadWadTexture( string name, MipTex texture, IEnumerable<string> wadFiles )
	{
		foreach ( var wadFile in wadFiles )
		{
			foreach ( var directory in TextureDirectories )
			{
				var path = $"mount://{Server.FacepunchMountIdent}/{directory}/{TexturesDirectory}/{System.IO.Path.GetFileNameWithoutExtension( wadFile )}/{name}.vtex";

				if ( Sandbox.Mounting.MountUtility.FindLoader( path ) is not null && ReadTexture( Texture.Load( path ), texture ) is { } found )
					return found;
			}
		}

		return null;
	}

	private static MipTex ReadTexture( Texture source, MipTex texture )
	{
		if ( source is null || source.Width <= 1 || source.Height <= 1 )
			return null;

		var pixels = FacepunchTextures.ReadPixels( source, texture.IsTransparent ? TextureType.Alpha : TextureType.Opaque );

		return pixels is null ? null : new MipTex( texture.Name, source.Width, source.Height, pixels );
	}
}
