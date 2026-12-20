using System;
using System.IO;
using System.Threading.Tasks;
using Sandbox.Mounting;

namespace GoldSrcMount;

public sealed class HalfLifeMount : BaseGameMount, IBrushModelHost, IFileHost
{
	internal const string MountIdent = "halflife";

	public override string Ident => MountIdent;
	public override string Title => "Half-Life";
	public override long? SteamAppId => AppId;

	private const long AppId = 70;
	private const string PlatformDir = "platform";
	private const string DecalWadName = "decals";

	private static readonly string[] GameDirs = ["valve_hd", "valve"];
	private static readonly string[] OptionalDirs = ["valve_lv", "valve_addon", "valve_downloads"];

	internal BaseFileSystem FileSystem { get; private set; }

	private readonly Dictionary<string, Wad> _wads = new( StringComparer.OrdinalIgnoreCase );

	private Dictionary<string, char> _textureTypes;

	protected override void Initialize( InitializeContext context )
	{
		FileSystem = context.GetFileSystem( AppId );
		IsInstalled = FileSystem is not null;
	}

	bool IBrushModelHost.HasLightVolumes => true;

	byte[] IBrushModelHost.ReadFile( string path ) => ReadFile( path );

	byte[] IFileHost.ReadFile( string path ) => ReadFile( path );

	bool IFileHost.FileExists( string path ) => FileSystem.FileExists( path );

	char IBrushModelHost.FindTextureType( string name ) => FindTextureType( name );

	string IBrushModelHost.FindSky( string name ) => FindSky( name );

	MipTex IBrushModelHost.FindTexture( int index, MipTex texture, IEnumerable<string> wadFiles ) => texture.HasPixels ? texture : FindTexture( texture.Name, wadFiles );

	internal byte[] ReadFile( string path )
	{
		using var stream = FileSystem.OpenRead( path );

		var data = new byte[stream.Length];
		stream.ReadExactly( data );

		return data;
	}

	internal MipTex FindTexture( string name, IEnumerable<string> wadFiles )
	{
		foreach ( var wadFile in wadFiles )
		{
			var data = FindWad( wadFile )?.GetLumpData( name );
			if ( data is not null )
				return new MipTex( data );
		}

		return null;
	}

	private Wad FindWad( string fileName )
	{
		if ( _wads.TryGetValue( fileName, out var wad ) )
			return wad;

		if ( FindFile( fileName ) is string path )
		{
			wad = new Wad();
			wad.LoadWadFile( FileSystem, path );
		}

		return _wads[fileName] = wad;
	}

	internal char FindTextureType( string name )
	{
		_textureTypes ??= TextureTypes.Load( FindFile( TextureTypes.FileName ) is string path ? FileSystem.ReadAllText( path ) : null );

		return TextureTypes.Find( _textureTypes, name );
	}

	internal string FindFile( string path )
	{
		return GameDirs
			.Select( dir => $"{dir}/{path}" )
			.FirstOrDefault( FileSystem.FileExists );
	}

	internal string FindSky( string name )
	{
		if ( name.Length == 0 || FindFile( $"{SkyModel.Directory}/{name}{SkyModel.FirstSide}.tga" ) is not string file )
			return null;

		return $"mount://{Ident}/{file[..file.LastIndexOf( '/' )]}/{name}.scene";
	}

	protected override void Shutdown()
	{
		_wads.Clear();
		_textureTypes = null;
	}

	protected override Task Mount( MountContext context )
	{
		if ( FileSystem is null )
			return Task.CompletedTask;

		foreach ( var dir in GameDirs.Concat( OptionalDirs ).Append( PlatformDir ) )
		{
			if ( !FileSystem.DirectoryExists( dir ) )
				continue;

			foreach ( var file in FileSystem.FindFile( dir, "*", true ) )
			{
				var ext = Path.GetExtension( file ).ToLowerInvariant();
				if ( ext.Length == 0 )
					continue;

				var path = $"{dir}/{file}";

				if ( ext == ".wad" )
				{
					try
					{
						var wad = new Wad();
						wad.LoadWadFile( FileSystem, path );
						var wadName = Path.GetFileNameWithoutExtension( path );

						if ( wadName.Equals( DecalWadName, StringComparison.OrdinalIgnoreCase ) )
						{
							context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );

							for ( var i = 0; i < wad.Lumps.Count; i++ )
								context.Add( ResourceType.Texture, $"{dir}/decals/{i}", new DecalTextureLoader( wad, wad.Lumps[i].Name ) );
						}

						foreach ( var lump in wad.Lumps )
						{
							if ( lump.Type == Wad.TypePic )
							{
								context.Add( ResourceType.Binary, $"{path}/{lump.Name.ToLowerInvariant()}", new WadLumpLoader( wad, lump.Name ) );
								context.Add( ResourceType.Texture, $"{dir}/{wadName}/{lump.Name.ToLowerInvariant()}", new PicTextureLoader( wad, lump.Name ) );
							}

							if ( lump.Type != Wad.TypeMipTex ) continue;

							context.Add( ResourceType.Binary, $"{path}/{lump.Name.ToLowerInvariant()}", new WadLumpLoader( wad, lump.Name ) );

							var texture = new WadTextureLoader( wad, lump.Name );
							context.Add( ResourceType.Texture, $"{dir}/textures/{wadName}/{lump.Name}", texture );
							context.Add( ResourceType.Material, $"{dir}/materials/{wadName}/{lump.Name}", new MaterialLoader( texture.Path, lump.Name.StartsWith( '{' ) ) );
						}
					}
					catch ( Exception ex )
					{
						Log.Warning( $"Failed to load WAD {path}: {ex.Message}" );
					}

					continue;
				}

				if ( ext == ".mdl" )
				{
					context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );

					using var stream = FileSystem.OpenRead( path );
					using var reader = new BinaryReader( stream );

					if ( reader.ReadInt32() != 0x54534449 || reader.ReadInt32() != 10 )
						continue;

					stream.Seek( 204, SeekOrigin.Begin );
					if ( reader.ReadInt32() <= 0 )
						continue;

					context.Add( ResourceType.Model, path, new ModelLoader( path ) );
				}
				else if ( ext == ".spr" )
				{
					context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );

					using var stream = FileSystem.OpenRead( path );
					using var reader = new BinaryReader( stream );

					if ( reader.ReadInt32() != Sprite.Ident || reader.ReadInt32() != Sprite.Version )
						continue;

					stream.Seek( Sprite.NumFramesOffset, SeekOrigin.Begin );

					var sprite = new Sprite( this, path );
					var numFrames = reader.ReadInt32();

					for ( var i = 0; i < numFrames; i++ )
					{
						context.Add( ResourceType.Texture, $"{path}/{i}", new SpriteTextureLoader( sprite, i ) );
						context.Add( ResourceType.Material, $"{path}/{i}", new SpriteMaterialLoader( sprite, i ) );
					}
				}
				else if ( ext == ".wav" )
				{
					context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );
					context.Add( ResourceType.Sound, path, new WavSoundLoader( path ) );
				}
				else if ( ext == ".mp3" )
				{
					context.Add( ResourceType.Sound, path, new Mp3SoundLoader( path ) );
				}
				else if ( ext is ".lmp" or ".nod" or ".bmp" )
				{
					context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );
				}
				else if ( ext == ".tga" )
				{
					context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );
					context.Add( ResourceType.Texture, path, new TgaTextureLoader( path ) );

					if ( SkyboxLoader.IsFirstSide( path ) )
					{
						var sky = path[..^(SkyModel.FirstSide.Length + ext.Length)];

						context.Add( ResourceType.Model, sky, new SkyboxLoader( Path.GetFileName( sky ) ) );
						context.Add( ResourceType.Scene, sky, new SkyboxSceneLoader { Flags = ResourceFlags.DeveloperOnly } );
					}
				}
				else if ( ext is ".txt" or ".cfg" or ".sc" or ".res" or ".gam" or ".lst" or ".scr" or ".inf" or ".vdf" )
				{
					context.Add( ResourceType.Text, path, new TextLoader( path ) );
				}
				else if ( ext == ".bsp" )
				{
					var brushModel = new BrushModel( this, path );
					var numSubModels = Bsp.File.ReadNumModels( FileSystem, path );

					context.Add( ResourceType.Binary, path, new BinaryLoader( path ) );
					context.Add( ResourceType.Scene, path, new MapLoader( brushModel ) );
					context.Add( ResourceType.Model, path, new BrushModelLoader( brushModel, 0 ) { Flags = ResourceFlags.DeveloperOnly } );

					for ( var i = 1; i < numSubModels; i++ )
						context.Add( ResourceType.Model, $"{path}/{i}", new BrushModelLoader( brushModel, i ) { Flags = ResourceFlags.DeveloperOnly } );
				}
			}
		}

		IsMounted = true;
		return Task.CompletedTask;
	}
}
