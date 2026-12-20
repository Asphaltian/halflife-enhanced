using System;

namespace GoldSrc.Facepunch;

public static class FacepunchSurfaces
{
	private const string SurfacePrefix = "_goldsrc_";
	private const string SkyTexture = "sky";

	private static readonly Dictionary<string, char> Types = new( StringComparer.OrdinalIgnoreCase )
	{
		["concrete"] = 'C',
		["metal"] = 'M',
		["dirt"] = 'D',
		["vent"] = 'V',
		["grate"] = 'G',
		["tile"] = 'T',
		["slosh"] = 'S',
		["wood"] = 'W',
		["computer"] = 'P',
		["glass"] = 'Y',
		["flesh"] = 'F'
	};

	private static Dictionary<char, string> _names;
	private static string _mount;

	public static void Clear() => _names = null;

	public static string TextureName( MeshCollision mesh, Vector3 start, Vector3 end )
	{
		if ( mesh is null )
			return null;

		var result = mesh.Sweep( start, end, Vector3.Zero, Vector3.Zero );

		if ( !result.Hit || SurfaceType( mesh, result ) is not { } type )
			return null;

		if ( type.Equals( SkyTexture, StringComparison.OrdinalIgnoreCase ) )
			return SkyTexture;

		return Types.TryGetValue( type, out var textureType ) ? Names().GetValueOrDefault( textureType ) : null;
	}

	public static bool IsSky( MeshCollision mesh, in PhysicsTraceResult result )
	{
		return SurfaceType( mesh, result )?.Equals( SkyTexture, StringComparison.OrdinalIgnoreCase ) ?? false;
	}

	private static string SurfaceType( MeshCollision mesh, in PhysicsTraceResult result )
	{
		if ( mesh.SurfaceAt( result ) is not { } surface )
			return null;

		var name = System.IO.Path.GetFileNameWithoutExtension( surface.ResourcePath ?? "" );
		var prefix = name.IndexOf( SurfacePrefix, StringComparison.OrdinalIgnoreCase );

		return prefix < 0 ? null : name[(prefix + SurfacePrefix.Length)..];
	}

	private static Dictionary<char, string> Names()
	{
		if ( _names is not null && _mount == Server.MountIdent )
			return _names;

		_mount = Server.MountIdent;
		_names = [];

		foreach ( var line in Server.LoadMountText( "sound/materials.txt" )?.Split( '\n' ) ?? [] )
		{
			var fields = line.Trim().Split( [' ', '\t'], StringSplitOptions.RemoveEmptyEntries );

			if ( fields.Length < 2 || fields[0].Length != 1 || !char.IsAsciiLetter( fields[0][0] ) )
				continue;

			_names.TryAdd( char.ToUpperInvariant( fields[0][0] ), fields[1] );
		}

		return _names;
	}
}
