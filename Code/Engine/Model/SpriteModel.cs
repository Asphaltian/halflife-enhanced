using System;
using System.Globalization;
using System.IO;

namespace GoldSrc;

public enum SpriteType
{
	ParallelUpright,
	FacingUpright,
	Parallel,
	Oriented,
	ParallelOriented
}

public sealed class SpriteFrame
{
	public float Up { get; init; }
	public float Down { get; init; }
	public float Left { get; init; }
	public float Right { get; init; }
	public Material Material { get; init; }
	public Texture Texture { get; init; }
}

public sealed partial class SpriteModel : Model
{
	public const int Id = 0x50534449;
	public const int Version = 2;

	public override ModelType Type => ModelType.Sprite;
	public SpriteType SpriteType { get; private init; }
	public SpriteFrame[] Frames { get; private init; }

	public static SpriteModel Load( string name, byte[] data, Func<int, Material> loadMaterial )
	{
		using var reader = new BinaryReader( new MemoryStream( data ) );

		reader.ReadInt32();

		var version = reader.ReadInt32();
		if ( version != Version )
			throw new InvalidDataException( $"{name} has wrong version number ({version} should be {Version})" );

		var type = (SpriteType)reader.ReadInt32();
		reader.ReadInt32();
		reader.ReadSingle();
		var width = reader.ReadInt32();
		var height = reader.ReadInt32();
		var numFrames = reader.ReadInt32();
		reader.ReadSingle();
		reader.ReadInt32();

		reader.BaseStream.Seek( reader.ReadInt16() * 3, SeekOrigin.Current );

		if ( numFrames < 1 )
			throw new InvalidDataException( $"Mod_LoadSpriteModel: Invalid # of frames: {numFrames}\n" );

		var frames = new SpriteFrame[numFrames];

		for ( var i = 0; i < numFrames; i++ )
		{
			if ( reader.ReadInt32() == 0 )
			{
				frames[i] = ReadFrame( reader, loadMaterial( i ) );
				continue;
			}

			var groupFrames = reader.ReadInt32();

			for ( var interval = 0; interval < groupFrames; interval++ )
			{
				if ( reader.ReadSingle() <= 0f )
					throw new InvalidDataException( "Mod_LoadSpriteGroup: interval<=0" );
			}

			for ( var frame = 0; frame < groupFrames; frame++ )
				ReadFrame( reader, null );
		}

		return new SpriteModel
		{
			Name = name,
			SpriteType = type,
			Frames = frames,
			Mins = new Vector3( -(width / 2), -(width / 2), -(height / 2) ),
			Maxs = new Vector3( width / 2, width / 2, height / 2 )
		};
	}

	public static SpriteModel LoadMetadata( string name, string text, string mountPath )
	{
		var lines = text.Split( '\n', StringSplitOptions.RemoveEmptyEntries );
		var header = lines[0].Split( '\t' );
		var type = (SpriteType)Int( header[1] );
		var format = Int( header[2] );
		var width = Int( header[4] );
		var height = Int( header[5] );
		var numFrames = Int( header[6] );

		if ( numFrames < 1 )
			throw new InvalidDataException( $"Mod_LoadSpriteModel: Invalid # of frames: {numFrames}\n" );

		var frames = new SpriteFrame[numFrames];
		var line = 1;
		var texture = 0;

		for ( var i = 0; i < numFrames; i++ )
		{
			var fields = lines[line++].Split( '\t' );

			if ( fields[0] == "frame" )
			{
				frames[i] = MetadataFrame( fields, $"{name}/{i}", Facepunch.FacepunchTextures.CreateSprite( Texture.Load( $"{mountPath}/frame{texture++}.vtex" ), format ) );
				continue;
			}

			var groupFrames = Int( fields[1] );

			for ( var interval = 0; interval < groupFrames; interval++ )
			{
				if ( float.Parse( fields[interval + 2], CultureInfo.InvariantCulture ) <= 0f )
					throw new InvalidDataException( "Mod_LoadSpriteGroup: interval<=0" );
			}

			line += groupFrames;
			texture += groupFrames;
		}

		return new SpriteModel
		{
			Name = name,
			SpriteType = type,
			Frames = frames,
			Mins = new Vector3( -(width / 2), -(width / 2), -(height / 2) ),
			Maxs = new Vector3( width / 2, width / 2, height / 2 )
		};
	}

	public static Texture FrameTexture( string name, int frame )
	{
		if ( Addons.Find( name, out var path ) is { } addon )
			return addon.LoadSpriteTexture( path, frame );

		if ( Server.UsingFacepunchMount )
			return (ModelCache.ForName( name ) as SpriteModel)?.Frames.ElementAtOrDefault( frame )?.Texture;

		return Texture.Load( $"{Server.GetMountPath( name )}/{frame}.vtex" );
	}

	private static int Int( string value ) => int.Parse( value, CultureInfo.InvariantCulture );

	private static SpriteFrame MetadataFrame( string[] fields, string materialName, Texture texture )
	{
		var originX = Int( fields[1] );
		var originY = Int( fields[2] );
		var width = Int( fields[3] );
		var height = Int( fields[4] );
		var material = Material.Create( materialName, "goldsrc_sprite" );

		material.SetFeature( "F_TRANSLUCENT", 1 );
		material.Set( "Color", texture );

		return new SpriteFrame
		{
			Up = originY,
			Down = originY - height,
			Left = originX,
			Right = originX + width,
			Material = material,
			Texture = texture
		};
	}

	private static SpriteFrame ReadFrame( BinaryReader reader, Material material )
	{
		var originX = reader.ReadInt32();
		var originY = reader.ReadInt32();
		var width = reader.ReadInt32();
		var height = reader.ReadInt32();

		reader.BaseStream.Seek( width * height, SeekOrigin.Current );

		return new SpriteFrame
		{
			Up = originY,
			Down = originY - height,
			Left = originX,
			Right = originX + width,
			Material = material
		};
	}
}
