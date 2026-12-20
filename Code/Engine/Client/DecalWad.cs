using System.Globalization;
using System.IO;

namespace GoldSrc;

public static class DecalWad
{
	private const int MaxDecals = 512;

	private const int MaxNameLength = 15;

	private const string FileName = "decals.wad";

	private static (string Name, int Width, int Height)[] _lumps;
	private static int[] _lumpSizes;
	private static string[] _lumpNames;

	public static (string Name, int Width, int Height)[] Textures
	{
		get
		{
			Load();

			return _lumps;
		}
	}

	public static int[] Sizes
	{
		get
		{
			Load();

			return _lumpSizes;
		}
	}

	public static void Clear()
	{
		_lumps = null;
		_lumpSizes = null;
		_lumpNames = null;
	}

	public static Texture LoadTexture( int index )
	{
		if ( Addons.Find( FileName, out var path ) is { } addon )
			return addon.LoadDecal( path, index );

		if ( !Server.UsingFacepunchMount )
			return Texture.Load( Server.GetMountPath( $"decals/{index}.vtex" ) );

		Load();

		return index >= 0 && index < _lumpNames.Length ? Facepunch.FacepunchTextures.CreateDecal( Texture.Load( $"{Server.GetMountPath( $"textures/decals/{_lumpNames[index]}" )}.vtex" ) ) : null;
	}

	private static void Load()
	{
		if ( _lumps is not null )
			return;

		if ( Server.UsingFacepunchMount && !Addons.FileExists( FileName ) )
		{
			LoadMetadata();
			return;
		}

		if ( Server.LoadMountFile( FileName ) is not { } data )
			throw new InvalidDataException( $"Couldn't find '{FileName}' in \"DEFAULTGAME\" search path\n" );

		using var reader = new BinaryReader( new MemoryStream( data ) );

		reader.ReadInt32();

		var count = reader.ReadInt32();
		var directory = reader.ReadInt32();

		if ( count > MaxDecals )
			throw new InvalidDataException( $"Too many decals: {count} / {MaxDecals}\n" );

		var textures = new (string, int, int)[count];
		var sizes = new int[count];

		for ( var i = 0; i < count; i++ )
		{
			reader.BaseStream.Seek( directory + (i * 32), SeekOrigin.Begin );

			var offset = reader.ReadInt32();

			reader.ReadInt32();

			sizes[i] = reader.ReadInt32();

			reader.BaseStream.Seek( 4, SeekOrigin.Current );

			var name = CleanupName( reader.ReadBytes( 16 ) );

			reader.BaseStream.Seek( offset + 16, SeekOrigin.Begin );

			textures[i] = (name, reader.ReadInt32(), reader.ReadInt32());
		}

		_lumps = textures;
		_lumpSizes = sizes;
	}

	private static void LoadMetadata()
	{
		if ( Server.ReadMetadata( FileName ) is not { } text )
			throw new InvalidDataException( $"Couldn't find '{FileName}' in \"DEFAULTGAME\" search path\n" );

		var lines = text.Split( '\n', System.StringSplitOptions.RemoveEmptyEntries );

		if ( lines.Length > MaxDecals )
			throw new InvalidDataException( $"Too many decals: {lines.Length} / {MaxDecals}\n" );

		var textures = new (string, int, int)[lines.Length];
		var sizes = new int[lines.Length];
		var names = new string[lines.Length];

		for ( var i = 0; i < lines.Length; i++ )
		{
			var fields = lines[i].Split( '\t' );
			var name = new byte[16];

			System.Text.Encoding.Latin1.GetBytes( fields[1], 0, System.Math.Min( fields[1].Length, 16 ), name, 0 );

			names[i] = fields[1];
			sizes[i] = int.Parse( fields[2], CultureInfo.InvariantCulture );
			textures[i] = (CleanupName( name ), int.Parse( fields[3], CultureInfo.InvariantCulture ), int.Parse( fields[4], CultureInfo.InvariantCulture ));
		}

		_lumpNames = names;
		_lumpSizes = sizes;
		_lumps = textures;
	}

	private static string CleanupName( byte[] lump )
	{
		var name = new char[MaxNameLength];
		var length = 0;

		for ( ; length < MaxNameLength && lump[length] != 0; length++ )
			name[length] = lump[length] is >= (byte)'A' and <= (byte)'Z' ? (char)(lump[length] + ' ') : (char)lump[length];

		return new string( name, 0, length );
	}
}
