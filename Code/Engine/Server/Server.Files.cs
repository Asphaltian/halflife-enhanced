using System;
using Sandbox.Mounting;

namespace GoldSrc;

partial class Server
{
	public static bool FileExists( string fileName )
	{
		return FileSystem.Data.FileExists( fileName ) || Addons.FileExists( fileName ) || MountFileExists( GetMountPath( fileName ) ) || FindOverlayPath( fileName ) is not null || FindMetadataPath( fileName ) is not null;
	}

	public static byte[] ReadFile( string fileName )
	{
		if ( FileSystem.Data.FileExists( fileName ) )
			return FileSystem.Data.ReadAllBytes( fileName ).ToArray();

		return LoadMountFile( fileName ) is { } data ? data.AsSpan().ToArray() : null;
	}

	public static byte[] ReadRootFile( string fileName )
	{
		var parts = fileName.Split( ['/', '\\'], 2, StringSplitOptions.RemoveEmptyEntries );

		if ( parts.Length < 2 )
			return null;

		if ( parts[0].Equals( GameDirectory, StringComparison.OrdinalIgnoreCase ) && FileSystem.Data.FileExists( parts[1] ) )
			return FileSystem.Data.ReadAllBytes( parts[1] ).ToArray();

		if ( parts[0].Equals( GameDirectory, StringComparison.OrdinalIgnoreCase ) && Addons.ReadFile( parts[1] ) is { } addonData )
			return addonData;

		var path = string.Join( '/', parts[1].Split( ['/', '\\'], StringSplitOptions.RemoveEmptyEntries ) );
		var task = MountUtility.FindLoader( $"mount://{MountIdent}/{parts[0]}/{path}" )?.GetOrCreate();

		if ( task is { IsCompletedSuccessfully: true } && task.Result is byte[] data )
			return data.AsSpan().ToArray();

		return UsingFacepunchMount ? ReadOverlayPath( $"{OverlayDirectory}/{parts[0]}/{path}" ) : null;
	}

	public const string OverlayDirectory = "goldsrc";
	private const string EnhancedDirectory = "enhanced";

	private static Dictionary<string, string> _overlayPaths = new( StringComparer.OrdinalIgnoreCase );
	private static string[] _overlaySearchPaths;
	private static Dictionary<string, byte[]> _overlayFiles = new( StringComparer.OrdinalIgnoreCase );
	private static Dictionary<string, string> _overlayTexts = new( StringComparer.OrdinalIgnoreCase );

	public static string FindOverlayPath( string fileName )
	{
		if ( _overlaySearchPaths != _searchPaths )
		{
			_overlaySearchPaths = _searchPaths;
			_overlayPaths.Clear();
		}

		var path = string.Join( '/', fileName.Split( ['/', '\\'], StringSplitOptions.RemoveEmptyEntries ) );

		if ( _overlayPaths.TryGetValue( path, out var found ) )
			return found;

		if ( path.Any( char.IsControl ) )
			return _overlayPaths[path] = null;

		foreach ( var directory in UsingFacepunchMount ? [.. _searchPaths, PlatformDirectory, EnhancedDirectory] : new[] { EnhancedDirectory } )
		{
			if ( FileSystem.Mounted.FileExists( $"{OverlayDirectory}/{directory}/{path}" ) )
				return _overlayPaths[path] = $"{OverlayDirectory}/{directory}/{path}";
		}

		return _overlayPaths[path] = null;
	}

	private static string MetadataName( string fileName )
	{
		if ( Addons.FileExists( fileName ) )
			return null;

		var extension = System.IO.Path.GetExtension( fileName ).ToLowerInvariant() switch
		{
			".mdl" => ".studio",
			".spr" => ".spriteinfo",
			".wad" => ".lst",
			".wav" => ".cue",
			".tga" => ".font",
			".bmp" => ".pose",
			".scr" => ".txt",
			_ => null
		};

		return extension is null ? null : $"{fileName.ToLowerInvariant()}{extension}";
	}

	public static string FindMetadataPath( string fileName ) => MetadataName( fileName ) is { } name ? FindOverlayPath( name ) : null;

	public static string ReadMetadata( string fileName ) => MetadataName( fileName ) is { } name ? ReadOverlayText( name ) : null;

	public static string ReadOverlayText( string fileName )
	{
		if ( FindOverlayPath( fileName ) is not { } path )
			return null;

		if ( !_overlayTexts.TryGetValue( path, out var text ) )
			_overlayTexts[path] = text = FileSystem.Mounted.ReadAllText( path );

		return text;
	}

	public static byte[] ReadOverlayFile( string fileName )
	{
		return FindOverlayPath( fileName ) is { } path ? ReadOverlayPath( path ) : null;
	}

	private static byte[] ReadOverlayPath( string path )
	{
		if ( !_overlayFiles.TryGetValue( path, out var data ) )
			_overlayFiles[path] = data = FileSystem.Mounted.FileExists( path ) ? FileSystem.Mounted.ReadAllBytes( path ).ToArray() : null;

		return data?.AsSpan().ToArray();
	}

	public static bool WriteRootFile( string fileName, byte[] data )
	{
		var parts = fileName.Split( ['/', '\\'], 2, StringSplitOptions.RemoveEmptyEntries );

		if ( parts.Length < 2 || !parts[0].Equals( GameDirectory, StringComparison.OrdinalIgnoreCase ) )
			return false;

		WriteFile( parts[1], data );

		return true;
	}

	public static void AppendFile( string fileName, string text )
	{
		using var stream = FileSystem.Data.OpenWrite( fileName, System.IO.FileMode.Append );

		stream.Write( System.Text.Encoding.Latin1.GetBytes( text ) );
	}

	public static void RemoveFile( string fileName )
	{
		if ( FileSystem.Data.FileExists( fileName ) )
			FileSystem.Data.DeleteFile( fileName );
	}

	public static void WriteFile( string fileName, byte[] data )
	{
		var directory = System.IO.Path.GetDirectoryName( fileName );

		if ( !string.IsNullOrEmpty( directory ) )
			FileSystem.Data.CreateDirectory( directory );

		FileSystem.Data.WriteAllBytes( fileName, data );
	}

	public static List<string> FindFiles( string directory, string extension )
	{
		return Find( directory, name =>
		{
			if ( UsingFacepunchMount && name.IndexOf( $"{extension}.", StringComparison.OrdinalIgnoreCase ) is >= 0 and var end )
				name = name[..(end + extension.Length)];

			return !name.Contains( '/' ) && name.EndsWith( extension, StringComparison.OrdinalIgnoreCase ) ? name : null;
		} );
	}

	public static List<string> FindDirectories( string directory )
	{
		return Find( directory, name => name.IndexOf( '/' ) is > 0 and var slash ? name[..slash] : null );
	}

	private static List<string> Find( string directory, Func<string, string> select )
	{
		var found = new List<string>();
		var ident = MountIdent;
		var facepunch = ident == FacepunchMountIdent;
		var resources = Sandbox.Mounting.Directory.Get( ident )?.Resources ?? [];

		foreach ( var addon in Addons.Mounted )
			found.AddRange( new SortedSet<string>( addon.FindFiles( directory ).Select( select ).Where( x => x is not null ), StringComparer.OrdinalIgnoreCase ) );

		foreach ( var searchPath in _searchPaths )
		{
			var prefix = $"mount://{ident}/{searchPath}/{directory}/";
			var names = new SortedSet<string>( StringComparer.OrdinalIgnoreCase );

			foreach ( var resource in resources )
			{
				if ( (!facepunch && resource.Type != ResourceType.Binary) || !resource.Path.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) )
					continue;

				if ( select( resource.Path[prefix.Length..] ) is { } name )
					names.Add( name );
			}

			var overlay = $"{OverlayDirectory}/{searchPath}/{directory}";

			if ( facepunch && FileSystem.Mounted.DirectoryExists( overlay ) )
			{
				foreach ( var file in FileSystem.Mounted.FindFile( overlay, "*", true ) )
				{
					if ( select( file.Replace( '\\', '/' ) ) is { } name )
						names.Add( name );
				}
			}

			found.AddRange( names );
		}

		return found;
	}
}
