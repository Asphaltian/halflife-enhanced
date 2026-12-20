using System;
using GoldSrcMount;

namespace GoldSrc;

public static class Addons
{
	private const string DownloadsDirectory = $"{Server.GameDirectory}_downloads";

	private static List<Addon> _mounted = [];
	private static Addon _downloads;
	private static Dictionary<string, (SceneFile Scene, Sandbox.Model Model, List<Material> Materials)> _skies = new( StringComparer.OrdinalIgnoreCase );

	public static IReadOnlyList<Addon> Mounted => _mounted;

	public static int Revision { get; private set; }

	public static void Mount( IEnumerable<Addon> addons )
	{
		Clear();

		_mounted = [.. addons];
		Revision++;

		Client.FlushContent();
	}

	public static void LoadDownloads()
	{
		_downloads = FileSystem.Data.DirectoryExists( DownloadsDirectory ) ? new Addon( DownloadsDirectory, FileSystem.Data.CreateSubSystem( DownloadsDirectory ) ) : null;
	}

	public static void WriteDownload( string fileName, byte[] data )
	{
		var path = Addon.Normalize( fileName ).ToLowerInvariant();

		Server.WriteFile( $"{DownloadsDirectory}/{path}", data );

		if ( _downloads is null )
			LoadDownloads();
		else
			_downloads.Add( path );
	}

	public static void ClearBrushModels()
	{
		foreach ( var addon in _mounted )
			addon.ClearBrushModels();

		_downloads?.ClearBrushModels();
	}

	public static void Clear()
	{
		_skies.Clear();

		foreach ( var addon in _mounted )
			addon.Clear();

		_downloads?.Clear();
	}

	public static Addon Find( string fileName, out string path )
	{
		path = null;

		if ( _mounted.Count == 0 && _downloads is null )
			return null;

		path = Addon.Normalize( fileName );

		foreach ( var addon in _mounted )
		{
			if ( addon.FileExists( path ) )
				return addon;
		}

		return _downloads?.FileExists( path ) == true ? _downloads : null;
	}

	public static bool FileExists( string fileName ) => Find( fileName, out _ ) is not null;

	public static byte[] ReadFile( string fileName )
	{
		if ( Find( fileName, out var path ) is { } addon )
			return addon.ReadFile( path );

		return path is not null && Addon.SplitWadPath( path, out var wadFile, out var lump ) ? FindWad( wadFile )?.GetLumpData( lump ) : null;
	}

	public static string ReadText( string fileName ) => Find( fileName, out var path )?.ReadText( path );

	public static Texture LoadTexture( string fileName ) => Find( fileName, out var path )?.LoadTexture( path );

	public static Texture LoadPicture( string wadFile, string name ) => Find( wadFile, out var path )?.LoadPicture( path, name );

	public static SceneFile LoadSky( string directory, string name )
	{
		if ( SkyModel.Sides.Select( side => Find( $"{directory}/{name}{side}.tga", out _ ) ).FirstOrDefault( x => x is not null ) is not { } addon )
			return null;

		if ( _skies.TryGetValue( name, out var sky ) )
			return sky.Scene;

		var materials = new List<Material>();
		var model = SkyModel.Create( $"{addon.ResourcePath( $"{directory}/{name}" )}.vmdl", LoadSide, materials );
		var scene = Facepunch.FacepunchSky.CreateScene( model );

		_skies[name] = (scene, model, materials);

		return scene;

		(byte[] Pixels, int Width, int Height) LoadSide( string side )
		{
			return Server.LoadMountFile( $"{directory}/{name}{side}.tga" ) is { } data ? TgaTextureLoader.Decode( data ) : Facepunch.FacepunchSky.LoadSide( name, side );
		}
	}

	internal static Wad FindWad( string fileName ) => Find( fileName, out var path )?.FindWad( path );

	internal static MipTex FindTexture( MipTex texture, IEnumerable<string> wadFiles )
	{
		return FindTexture( texture.Name, texture, wadFiles )
			?? (Facepunch.FacepunchMap.FirstFrame( texture.Name ) is { } frame ? FindTexture( frame, texture, wadFiles ) : null);
	}

	private static MipTex FindTexture( string name, MipTex texture, IEnumerable<string> wadFiles )
	{
		foreach ( var wadFile in wadFiles )
		{
			if ( (FindWad( wadFile ) is { } wad ? wad.GetLumpData( name ) : Server.LoadMountFile( $"{wadFile}/{name.ToLowerInvariant()}" )) is { } data )
				return new MipTex( data );

			if ( Server.UsingFacepunchMount && !FileExists( wadFile ) && Facepunch.FacepunchMap.ReadWadTexture( name, texture, wadFile ) is { } found )
				return found;
		}

		return null;
	}
}
