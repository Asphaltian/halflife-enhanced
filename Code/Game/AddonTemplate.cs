using System.Text;
using GoldSrc;

namespace HalfLife;

public static class AddonTemplate
{
	private const string Script = """
		using GoldSrc;
		using HalfLife;

		// Starts with the map. Save it while playing and it reloads.
		public class {class} : Plugin
		{
			public override void PlayerSpawn( Player player )
			{
				player.GiveNamedItem( "weapon_crowbar" );
			}

			// Commands the game doesn't know end up here. Return true if it's yours.
			public override bool ClientCommand( Player player, string command )
			{
				if ( command != "{name}" )
					return false;

				Util.ClientPrint( player, UserMessages.HudPrintCenter, "Hello from {name}!" );

				return true;
			}
		}

		""";

	[ConCmd( "workshop_create_addon", Help = "Create an addon folder with a script to start from" )]
	private static void CreateCommand( string name = "" )
	{
		if ( !WorkshopUpload.IsValidName( name ) )
		{
			Con.Printf( "Usage:  workshop_create_addon <name>\nThe name can have letters, digits, _ and -\n" );
			return;
		}

		if ( WorkshopUpload.IsFolder( name ) )
		{
			Con.Printf( $"{WorkshopUpload.GetFullPath( name )} already exists\n" );
			return;
		}

		WorkshopUpload.CreateFolder( name );
		Server.WriteFile( $"{Workshop.Directory}/{name}/scripts/{name}.csx", Encoding.UTF8.GetBytes( Script.Replace( "{class}", ClassName( name ) ).Replace( "{name}", name ) ) );

		Workshop.FindLocal();
		Workshop.RemountAll();

		Con.Printf( $"Created {WorkshopUpload.GetFullPath( name )}\n" );
	}

	private static string ClassName( string name )
	{
		var words = name.Split( '_', '-' ).Where( x => x.Length > 0 ).Select( x => char.ToUpperInvariant( x[0] ) + x[1..] );

		return $"Addon{string.Concat( words )}";
	}
}
