using System;
using GoldSrcMount;
using Sprite = GoldSrcMount.Sprite;

namespace GoldSrc;

public sealed class Addon : IFileHost, IBrushModelHost
{
	private const string WadExtension = ".wad";
	private const string InfoFile = "liblist.gam";
	private const string ScriptExtension = ".csx";

	private static readonly string[] PrivateFiles = [InfoFile, "config.cfg", "autoexec.cfg", "userconfig.cfg"];

	public string Name { get; }

	private readonly BaseFileSystem _fileSystem;
	private readonly string _info;
	private readonly Dictionary<string, string> _files = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, Wad> _wads = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, (GoldSrcMount.StudioModel Source, Sandbox.Model Model)> _studioModels = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, (Sprite Source, Dictionary<int, Material> Materials)> _sprites = new( StringComparer.OrdinalIgnoreCase );
	private readonly Dictionary<string, Texture> _textures = new( StringComparer.OrdinalIgnoreCase );

	private Dictionary<string, GoldSrcMount.BrushModel> _brushModels = new( StringComparer.OrdinalIgnoreCase );
	private Dictionary<string, GoldSrcMount.BrushModel> _oldBrushModels = new( StringComparer.OrdinalIgnoreCase );
	private Dictionary<string, char> _textureTypes;

	public Addon( string name, BaseFileSystem fileSystem )
	{
		Name = name;
		_fileSystem = fileSystem;

		foreach ( var file in fileSystem.FindFile( "/", "*", true ) )
			_files[Normalize( file )] = file;

		_info = ReadText( InfoFile );

		foreach ( var file in PrivateFiles )
			_files.Remove( file );
	}

	public string GetInfo( string key ) => _info is null ? null : GameUI.ModInfo.Find( _info, key );

	public IEnumerable<string> Scripts => _files.Keys.Where( x => x.EndsWith( ScriptExtension, StringComparison.OrdinalIgnoreCase ) );

	public void FindScripts()
	{
		var scripts = Scripts.ToList();

		foreach ( var directory in scripts.Select( x => System.IO.Path.GetDirectoryName( x ) ).Distinct( StringComparer.OrdinalIgnoreCase ) )
		{
			foreach ( var file in _fileSystem.FindFile( $"/{directory}", $"*{ScriptExtension}" ) )
				_files[Normalize( $"{directory}/{file}" )] = Normalize( $"{directory}/{file}" );
		}

		foreach ( var script in scripts.Where( x => !_fileSystem.FileExists( _files[x] ) ) )
			_files.Remove( script );
	}

	public static string Normalize( string path ) => string.Join( '/', path.Split( ['/', '\\'], StringSplitOptions.RemoveEmptyEntries ) );

	public bool FileExists( string path ) => _files.ContainsKey( path );

	public IEnumerable<string> FindFiles( string directory )
	{
		var prefix = $"{Normalize( directory )}/";

		return _files.Keys.Where( x => x.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) ).Select( x => x[prefix.Length..] );
	}

	public byte[] ReadFile( string path ) => _files.TryGetValue( path, out var file ) ? _fileSystem.ReadAllBytes( file ).ToArray() : null;

	public string ReadText( string path ) => _files.TryGetValue( path, out var file ) ? _fileSystem.ReadAllText( file ) : null;

	public Texture LoadImage( string path ) => _files.TryGetValue( path, out var file ) ? Texture.LoadFromFileSystem( file, _fileSystem ) : null;

	public string ResourcePath( string path ) => $"addon_{Name}/{path}";

	internal Wad FindWad( string fileName )
	{
		if ( _wads.TryGetValue( fileName, out var wad ) )
			return wad;

		if ( _files.TryGetValue( fileName, out var file ) )
		{
			wad = new Wad();
			wad.LoadWadFile( _fileSystem, file );
		}

		return _wads[fileName] = wad;
	}

	public bool HasStudioFiles( string path )
	{
		using var reader = new System.IO.BinaryReader( new System.IO.MemoryStream( ReadFile( path ) ) );

		var header = new Studio.Header( reader );
		var name = System.IO.Path.ChangeExtension( path, null );

		if ( header.NumTextures == 0 && Server.LoadMountFile( $"{name}t.mdl" ) is null )
			return false;

		return Enumerable.Range( 1, Math.Max( header.NumSeqGroups - 1, 0 ) ).All( group => Server.LoadMountFile( $"{name}{group:D2}.mdl" ) is not null );
	}

	public void Add( string path ) => _files[path] = path;

	public void Hide( string path ) => _files.Remove( path );

	public Sandbox.Model LoadStudioModel( string path )
	{
		if ( _studioModels.TryGetValue( path, out var loaded ) )
			return loaded.Model;

		var source = new GoldSrcMount.StudioModel( this, path, $"{ResourcePath( path )}.vmdl" );
		var model = source.Create();

		_studioModels[path] = (source, model);

		return model;
	}

	public Sandbox.Model LoadBrushModel( string path, int subModel )
	{
		if ( !_brushModels.TryGetValue( path, out var source ) )
		{
			if ( !_oldBrushModels.Remove( path, out source ) )
				source = new GoldSrcMount.BrushModel( this, path );

			_brushModels[path] = source;
		}

		return source.CreateSubModel( subModel, $"{ResourcePath( path )}/{subModel}.vmdl" );
	}

	public Material LoadSpriteMaterial( string path, int frame )
	{
		var (source, materials) = LoadSprite( path );

		if ( !materials.TryGetValue( frame, out var material ) )
			materials[frame] = material = source.CreateMaterial( frame, $"{ResourcePath( path )}/{frame}.vmat" );

		return material;
	}

	public Texture LoadSpriteTexture( string path, int frame ) => LoadSprite( path ).Source.GetFrame( frame );

	private (Sprite Source, Dictionary<int, Material> Materials) LoadSprite( string path )
	{
		if ( !_sprites.TryGetValue( path, out var sprite ) )
			_sprites[path] = sprite = (new Sprite( this, path ), []);

		return sprite;
	}

	public Texture LoadTexture( string path )
	{
		if ( !_textures.TryGetValue( path, out var texture ) )
			_textures[path] = texture = TgaTextureLoader.Create( ReadFile( path ) );

		return texture;
	}

	public Texture LoadPicture( string wadFile, string name )
	{
		var path = $"{wadFile}/{name}";

		if ( !_textures.TryGetValue( path, out var texture ) )
			_textures[path] = texture = FindWad( wadFile )?.GetLumpData( name ) is { } data ? PicTextureLoader.Create( data ) : null;

		return texture;
	}

	public Texture LoadDecal( string wadFile, int index )
	{
		var path = $"{wadFile}/{index}";

		if ( _textures.TryGetValue( path, out var texture ) )
			return texture;

		var wad = FindWad( wadFile );

		if ( index >= 0 && index < wad.Lumps.Count && new MipTex( wad.GetLumpData( wad.Lumps[index].Name ) ) is { HasPixels: true } mipTex )
			texture = mipTex.CreateDecalTexture();

		return _textures[path] = texture;
	}

	public SoundFile LoadSound( string path )
	{
		var name = $"{ResourcePath( path )}.vsnd";
		var data = ReadFile( path );

		try
		{
			return path.EndsWith( ".mp3", StringComparison.OrdinalIgnoreCase ) ? SoundFile.FromMp3( name, data ) : SoundFile.FromWav( name, data );
		}
		catch ( Exception )
		{
			return null;
		}
	}

	public void ClearBrushModels()
	{
		_oldBrushModels = _brushModels;
		_brushModels = new( StringComparer.OrdinalIgnoreCase );
	}

	public void Clear()
	{
		_wads.Clear();
		_studioModels.Clear();
		_sprites.Clear();
		_textures.Clear();
		_brushModels.Clear();
		_oldBrushModels.Clear();
		_textureTypes = null;
	}

	byte[] IFileHost.ReadFile( string path ) => Server.LoadMountFile( path );

	bool IFileHost.FileExists( string path ) => Server.LoadMountFile( path ) is not null;

	string IBrushModelHost.Ident => ResourcePath( "" ).TrimEnd( '/' );

	bool IBrushModelHost.HasLightVolumes => false;

	string IBrushModelHost.FindSky( string name ) => null;

	char IBrushModelHost.FindTextureType( string name )
	{
		_textureTypes ??= TextureTypes.Load( Server.LoadMountText( TextureTypes.FileName ) );

		return TextureTypes.Find( _textureTypes, name );
	}

	MipTex IBrushModelHost.FindTexture( int index, MipTex texture, IEnumerable<string> wadFiles )
	{
		return texture.HasPixels ? texture : Addons.FindTexture( texture, wadFiles );
	}

	public static bool SplitWadPath( string path, out string wadFile, out string lump )
	{
		var end = path.IndexOf( $"{WadExtension}/", StringComparison.OrdinalIgnoreCase );

		wadFile = end < 0 ? null : path[..(end + WadExtension.Length)];
		lump = end < 0 ? null : path[(end + WadExtension.Length + 1)..];

		return end >= 0;
	}
}
