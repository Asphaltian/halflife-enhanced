using System;
using Sandbox.Mounting;

namespace GoldSrc;

partial class SoundEngine
{
	private const string SoundExtension = ".vsnd";
	private const int RiffId = 0x46464952;
	private const int WaveId = 0x45564157;
	private const int CueId = 0x20657563;
	private const int RiffHeaderSize = 12;
	private const int ChunkHeaderSize = 8;

	private static bool HasCue( byte[] data )
	{
		if ( data is null || data.Length < RiffHeaderSize || BitConverter.ToInt32( data, 0 ) != RiffId || BitConverter.ToInt32( data, 8 ) != WaveId )
			return false;

		var position = RiffHeaderSize;

		while ( position + ChunkHeaderSize <= data.Length )
		{
			var length = BitConverter.ToInt32( data, position + 4 );

			if ( length < 0 )
				return false;

			if ( BitConverter.ToInt32( data, position ) == CueId )
				return true;

			position += ChunkHeaderSize + ((length + 1) & ~1);
		}

		return false;
	}

	private static string SoundPath( string name ) => name[0] == '/' ? $"sound{name}" : $"sound/{name}";

	private static bool LoadSoundFile( string path, out SoundFile file )
	{
		if ( Addons.Find( path, out var addonPath ) is { } addon )
		{
			file = addon.LoadSound( addonPath );
			return true;
		}

		var loader = MountUtility.FindLoader( $"{Server.GetMountPath( path )}{SoundExtension}" );

		file = loader is null ? null : SoundFile.Load( loader.Path );

		return loader is not null;
	}

	internal static SoundFile LoadWave( string name )
	{
		if ( !LoadSoundFile( SoundPath( name ), out var file ) || file is not { IsValid: true } )
			return null;

		file.Preload();

		return file.IsLoaded ? file : null;
	}

	private static bool LoadSound( Sfx sfx, bool stream = false )
	{
		var name = sfx.Name;

		if ( name[0] == '*' )
		{
			if ( !stream )
				return false;

			name = name.Length > 64 ? name[1..64] : name[1..];
		}

		if ( name[0] == '?' )
			return false;

		if ( sfx.File is { IsValid: true } )
			return true;

		var path = SoundPath( name );

		if ( !LoadSoundFile( path, out var file ) && !LoadSoundFile( path = name[0] == '/' ? name : $"/{name}", out file ) )
		{
			Con.DPrintf( $"S_LoadSound: Couldn't load {path}\n" );
			return false;
		}

		if ( file is null || !file.IsValid )
		{
			Con.DPrintf( $"Failed loading {name}\n" );
			return false;
		}

		file.Preload();

		if ( !file.IsLoaded )
		{
			Con.DPrintf( $"Failed loading {name}\n" );
			return false;
		}

		if ( file.Channels != 1 )
		{
			Con.DPrintf( $"{name} is a stereo sample\n" );
			return false;
		}

		if ( sfx.Name[0] == '*' && file.BitsPerSample != 8 )
		{
			Con.Printf( $"{name} is a 16 bit sample\n" );
			return false;
		}

		if ( sfx.Name[0] == '*' && file.Rate != MixSpeed )
		{
			Con.Printf( $"{name} ignored, not stored at playback sample rate!\n" );
			return false;
		}

		sfx.File = file;
		sfx.Loop = HasCue( Server.LoadMountFile( path ) ) || Server.FindMetadataPath( path ) is not null;
		sfx.Duration = file.Duration;
		sfx.Bits = file.BitsPerSample;
		sfx.Rate = file.Rate;

		return true;
	}
}
