using System;
using System.Globalization;
using System.Text.Json.Nodes;

namespace GoldSrc.Facepunch;

partial class FacepunchMap
{
	private sealed class Pairs : List<KeyValuePair<string, string>>
	{
		public void Set( string key, string value )
		{
			if ( value is null )
				return;

			RemoveAll( x => x.Key == key );
			Add( new( key, value ) );
		}

		public void Set( string key, float value ) => Set( key, Format( value ) );

		public void Set( string key, Vector3 value ) => Set( key, $"{Format( value.x )} {Format( value.y )} {Format( value.z )}" );

		public void NonZero( string key, float value )
		{
			if ( value != 0f )
				Set( key, value );
		}

		public void Text( string key, JsonNode node )
		{
			if ( Str( node ) is { Length: > 0 } text )
				Set( key, text );
		}

		public void Flags( int flags )
		{
			if ( flags != 0 )
				Set( "spawnflags", flags );
		}
	}

	private static readonly string[] SpawnObjects =
	[
		null, "item_battery", "item_healthkit", "weapon_9mmhandgun", "ammo_9mmclip", "weapon_9mmAR", "ammo_9mmAR", "ammo_ARgrenades",
		"weapon_shotgun", "ammo_buckshot", "weapon_crossbow", "ammo_crossbow", "weapon_357", "ammo_357", "weapon_rpg", "ammo_rpgclip",
		"ammo_gaussclip", "weapon_handgrenade", "weapon_tripmine", "weapon_satchel", "weapon_snark", "weapon_hornetgun"
	];

	private static readonly string[] SpeakerPresets = ["C1A0_", "C1A1_", "C1A2_", "C1A3_", "C1A4_", "C2A1_", "C2A2_", "C2A3_", "C2A4_", "C2A5_", "C3A1_", "C3A2_"];

	private static readonly string[] PlatMoveSounds =
	[
		"plats/bigmove1.wav", "plats/bigmove2.wav", "plats/elevmove1.wav", "plats/elevmove2.wav", "plats/elevmove3.wav", "plats/freightmove1.wav",
		"plats/freightmove2.wav", "plats/heavymove1.wav", "plats/rackmove1.wav", "plats/railmove1.wav", "plats/squeekmove1.wav", "plats/talkmove1.wav", "plats/talkmove2.wav"
	];

	private static readonly string[] PlatStopSounds =
	[
		"plats/bigstop1.wav", "plats/bigstop2.wav", "plats/freightstop1.wav", "plats/heavystop2.wav", "plats/rackstop1.wav", "plats/railstop1.wav",
		"plats/squeekstop1.wav", "plats/talkstop1.wav"
	];

	private static readonly string[] ButtonSounds =
	[
		null, "buttons/button1.wav", "buttons/button2.wav", "buttons/button3.wav", "buttons/button4.wav", "buttons/button5.wav", "buttons/button6.wav",
		"buttons/button7.wav", "buttons/button8.wav", "buttons/button9.wav", "buttons/button10.wav", "buttons/button11.wav", "buttons/latchlocked1.wav",
		"buttons/latchunlocked1.wav", "buttons/lightswitch2.wav", null, null, null, null, null, null, "buttons/lever1.wav", "buttons/lever2.wav",
		"buttons/lever3.wav", "buttons/lever4.wav", "buttons/lever5.wav"
	];

	private static readonly string[] TrainSounds = [null, "plats/ttrain1.wav", "plats/ttrain2.wav", "plats/ttrain3.wav", "plats/ttrain4.wav", "plats/ttrain6.wav", "plats/ttrain7.wav"];

	private static readonly string[] Priority =
	[
		"SpriteCycler", "ModelCycler", "PlacedCharge", "BreakableBrush", "BrushMover", "TriggerVolume", "Counter", "ScreenFade", "TrackTrain", "WallCharger", "BrushTurret", "GunTarget"
	];

	private Dictionary<string, string> _titles;

	private static string Format( float value ) => value.ToString( "0.######", CultureInfo.InvariantCulture );

	private static float Round( float value ) => MathF.Round( value * 1000f ) / 1000f;

	private static string SoundFile( JsonNode node ) =>
		MountFile( node, ".wav" ) is { } path && path.StartsWith( "sound/", StringComparison.OrdinalIgnoreCase ) ? path[6..] : null;

	private static int SoundIndex( JsonNode node, string[] table, int first )
	{
		if ( SoundFile( node ) is not { } file )
			return 0;

		for ( var i = 0; i < table.Length; i++ )
		{
			if ( table[i] is not null && string.Equals( table[i], file, StringComparison.OrdinalIgnoreCase ) )
				return i + first;
		}

		return 0;
	}

	private static int NumberedSound( JsonNode node, string prefix )
	{
		if ( SoundFile( node ) is not { } file || !file.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) || !file.EndsWith( ".wav", StringComparison.OrdinalIgnoreCase ) )
			return 0;

		return int.TryParse( file.AsSpan( prefix.Length, file.Length - prefix.Length - 4 ), NumberStyles.None, CultureInfo.InvariantCulture, out var index ) ? index : 0;
	}

	private static JsonObject SoundData( JsonNode node ) => node?["data"] as JsonObject;

	private static float SoundAttenuation( JsonNode node, float fallback )
	{
		if ( SoundData( node ) is not { } data )
			return fallback;

		if ( !Bool( data["DistanceAttenuation"] ) )
			return 0f;

		var distance = Num( data["Distance"] );
		return distance > 0f ? MathF.Round( 1000f / distance * 100f ) / 100f : fallback;
	}

	private static float SoundVolume( JsonNode node )
	{
		if ( SoundData( node )?["Volume"] is not { } volume )
			return 1f;

		if ( Str( volume ) is { } text && text.Contains( ',' ) )
			return Float( text.Split( ',' )[0] );

		return Num( volume, 1f );
	}

	private static Vector3 Bytes( Color color ) => new( MathF.Round( color.r * 255f ), MathF.Round( color.g * 255f ), MathF.Round( color.b * 255f ) );

	private string TitleName( string text )
	{
		if ( text is null )
			return null;

		if ( _titles is null )
		{
			_titles = new Dictionary<string, string>( StringComparer.Ordinal );

			if ( Server.LoadMountText( "titles.txt" ) is { } file )
			{
				var lines = file.Split( '\n' );

				for ( var i = 0; i < lines.Length; i++ )
				{
					var line = lines[i].Trim();

					if ( line.Length == 0 || line.StartsWith( "//", StringComparison.Ordinal ) || line[0] == '$' )
						continue;

					if ( i + 1 >= lines.Length || lines[i + 1].Trim() != "{" )
						continue;

					var body = new List<string>();

					for ( i += 2; i < lines.Length && lines[i].Trim() != "}"; i++ )
						body.Add( lines[i].TrimEnd() );

					_titles.TryAdd( string.Join( '\n', body ).Trim( '\n' ), line );
				}
			}
		}

		return _titles.GetValueOrDefault( text ) ?? text.Replace( "\n", "\\n" );
	}

	private string MessageText( JsonNode message ) => Str( message?["Text"] ) is { Length: > 0 } text ? TitleName( text ) : null;

	private SceneObject Referenced( JsonNode node ) => Str( node?["component_id"] ) is { } id ? _byComponent.GetValueOrDefault( id ) : null;

	private string ReferencedName( JsonNode node ) => Referenced( node )?.TargetName;

	private string OutputName( JsonNode node )
	{
		foreach ( var id in ComponentRefs( node ) )
		{
			if ( _byComponent.GetValueOrDefault( id ) is { TargetName: { Length: > 0 } name } )
				return name;
		}

		return null;
	}

	private static JsonNode Field( SceneObject item, string name ) => item.FindEntity()?[name] ?? item.Override( name );

	private static int EntityIndex( SceneObject item ) => Field( item, "EntityIndex" ) is { } index ? Int( index, -1 ) : -1;

	private static Vector3 AnglesOf( Rotation rotation )
	{
		var angles = rotation.Angles();
		return new Vector3( Round( angles.pitch ), Round( angles.yaw ), Round( angles.roll ) );
	}

	private static void Direction( Pairs pairs, Vector3 direction )
	{
		if ( direction.IsNearlyZero() )
			return;

		direction = direction.Normal;

		if ( direction.z > 0.9999f )
		{
			pairs.Set( "angle", "-1" );
			return;
		}

		if ( direction.z < -0.9999f )
		{
			pairs.Set( "angle", "-2" );
			return;
		}

		pairs.Set( "angles", AnglesOf( Rotation.LookAt( direction ) ) );
	}

	private static void AxisFlags( Vector3 axis, ref int flags, int roll, int pitch )
	{
		if ( MathF.Abs( axis.z ) > 0.5f )
			flags |= roll;
		else if ( MathF.Abs( axis.x ) > 0.5f )
			flags |= pitch;
	}

	private static float AxisValue( Vector3 axis ) => axis.z != 0f ? axis.z : axis.x != 0f ? axis.x : axis.y;

	private List<List<KeyValuePair<string, string>>> BuildEntities()
	{
		var indexed = new List<(int Index, int Order, Pairs Pairs)>();
		Pairs world = null;
		var order = 0;

		foreach ( var item in _objects )
		{
			order++;

			if ( item.ClassName == "worldspawn" )
			{
				world = Worldspawn( item );
				continue;
			}

			if ( item.Find( "ChapterTitle" ) is not null || Entity( item ) is not { } pairs )
				continue;

			var index = EntityIndex( item );
			indexed.Add( (index < 0 ? int.MaxValue : index, order, pairs) );
		}

		foreach ( var item in _objects )
		{
			if ( item.Find( "MapState" ) is not { } state )
				continue;

			foreach ( var (key, className) in new[] { ("GroundNodes", "info_node"), ("AirNodes", "info_node_air") } )
			{
				if ( state[key] is not JsonArray nodes )
					continue;

				foreach ( var node in nodes )
				{
					var pairs = new Pairs();
					pairs.Set( "classname", className );
					pairs.Set( "origin", Vec( node ) );
					indexed.Add( (int.MaxValue, ++order, pairs) );
				}
			}
		}

		foreach ( var item in _objects )
		{
			if ( TrainControls( item ) is { } controls )
				indexed.Add( (int.MaxValue, ++order, controls) );
		}

		var result = new List<List<KeyValuePair<string, string>>> { world ?? Worldspawn( null ) };

		foreach ( var (_, _, pairs) in indexed.OrderBy( x => x.Index ).ThenBy( x => x.Order ) )
			result.Add( pairs );

		return result;
	}

	private Pairs Worldspawn( SceneObject item )
	{
		var pairs = new Pairs();
		pairs.Set( "classname", "worldspawn" );

		foreach ( var other in _objects )
		{
			if ( other.Find( "SkyBox2D" ) is { } sky && Str( sky["SkyMaterial"] ) is { } material )
				pairs.Set( "skyname", System.IO.Path.GetFileNameWithoutExtension( material ) );

			if ( other.Find( "ChapterTitle" ) is { } chapter && MessageText( chapter["Message"] ) is { } title )
				pairs.Set( "chaptertitle", title );
		}

		if ( item?.Find( "GameTitle" ) is not null )
			pairs.Set( "gametitle", "1" );

		if ( item?.Find( "LevelFadeIn" ) is not null )
			pairs.Set( "startdark", "1" );

		return pairs;
	}

	private Pairs Begin( SceneObject item, string className = null )
	{
		var pairs = new Pairs();
		pairs.Set( "classname", className ?? item.ClassName );

		if ( item.TargetName is { Length: > 0 } targetName )
			pairs.Set( "targetname", targetName );

		pairs.Text( "target", Field( item, "Target" ) );
		pairs.Text( "master", Field( item, "Master" ) );
		pairs.Text( "killtarget", Field( item, "OutputKillTarget" ) );
		pairs.NonZero( "delay", Num( Field( item, "OutputDelay" ) ) );

		if ( item.ModelIndex > 0 )
		{
			pairs.Set( "model", $"*{item.ModelIndex}" );

			if ( !item.ModelOrigin.IsNearlyZero() )
				pairs.Set( "origin", item.ModelOrigin );

			if ( IsRotating( item.ClassName ) && StartAngles( item ) is { } start )
				pairs.Set( "angles", start );
			else if ( IsRotating( item.ClassName ) && item.Rotation != Rotation.Identity )
				pairs.Set( "angles", AnglesOf( item.Rotation ) );

			BrushRender( pairs, item );
		}
		else
		{
			pairs.Set( "origin", item.Position );

			if ( item.Rotation != Rotation.Identity )
				pairs.Set( "angles", AnglesOf( item.Rotation ) );
		}

		if ( item.Find( "RenderAppearance" ) is { } render )
			Render( pairs, render );

		return pairs;
	}

	private static Vector3? StartAngles( SceneObject item )
	{
		foreach ( var component in item.Components )
		{
			if ( component["StartAngles"] is { } node && Vec( node ) is var angles && !angles.IsNearlyZero() )
				return new Vector3( Round( angles.x ), Round( angles.y ), Round( angles.z ) );
		}

		return null;
	}

	private static void Render( Pairs pairs, JsonObject component )
	{
		pairs.NonZero( "rendermode", Num( component["RenderMode"] ) );
		pairs.NonZero( "renderamt", Num( component["RenderAmount"] ) );
		pairs.NonZero( "renderfx", Num( component["RenderFx"] ) );

		if ( component["RenderColor"] is { } value && Bytes( Col( value ) ) is var rgb && !rgb.IsNearlyZero() )
			pairs.Set( "rendercolor", rgb );
	}

	private void BrushRender( Pairs pairs, SceneObject item )
	{
		if ( item.Find( "ModelRenderer" ) is not { } renderer || BrushIndex( Str( renderer["Model"] ), out var suffix ) <= 0 || suffix.Length < 2 )
			return;

		var tint = Col( renderer["Tint"] );
		var mode = suffix[1] switch
		{
			'1' => tint.r == 1f && tint.g == 1f && tint.b == 1f ? 2 : 1,
			'2' => 5,
			_ => 0
		};

		if ( mode == 0 )
			return;

		pairs.Set( "rendermode", mode );
		pairs.Set( "renderamt", MathF.Round( tint.a * 255f ) );

		if ( mode == 1 )
			pairs.Set( "rendercolor", Bytes( tint ) );
	}

	private static int Buoyancy( int stored, Vector3 size )
	{
		var area = size.x * size.y * 0.0005f;

		if ( stored <= 0 || area <= 0f )
			return 0;

		for ( var value = Math.Max( 0, (int)(stored / area) - 2 ); value <= (int)(stored / area) + 2; value++ )
		{
			if ( (int)(value * size.x * size.y * 0.0005f) == stored )
				return value;
		}

		return (int)MathF.Round( stored / area );
	}

	private Vector3 ModelSize( SceneObject item ) => item.ModelIndex > 0 ? SubModels[item.ModelIndex].Maxs - SubModels[item.ModelIndex].Mins : Vector3.Zero;

	private static bool IsBrushClass( string className ) => className.StartsWith( "func_", StringComparison.Ordinal )
		|| className is "trigger_once" or "trigger_multiple" or "trigger_hurt" or "trigger_push" or "trigger_teleport" or "trigger_gravity" or "trigger_monsterjump"
			or "trigger_changelevel" or "trigger_transition" or "trigger_autosave" or "trigger_endsection" or "env_bubbles" or "momentary_door" or "momentary_rot_button"
			or "button_target";

	private static bool Solid( SceneObject item ) => item.Find( "PhysicsCollider" ) is { } collider && !Bool( collider["IsTrigger"] );

	private Pairs Entity( SceneObject item )
	{
		var className = item.ClassName;

		if ( item.Find( "SpawnPoint" ) is not null )
		{
			var spawn = new Pairs();
			spawn.Set( "classname", className );

			if ( item.TargetName is { Length: > 0 } spawnName )
				spawn.Set( "targetname", spawnName );

			spawn.Set( "origin", item.Position );
			spawn.Set( "angle", Round( item.Rotation.Angles().yaw ) );
			return spawn;
		}

		if ( className == "info_intermission" && item.Tags.Contains( "map_preview" ) )
		{
			var preview = new Pairs();
			preview.Set( "classname", className );
			preview.Set( "origin", item.Position );
			preview.Set( "angles", AnglesOf( item.Rotation ) );
			return preview;
		}

		if ( className == "infodecal" && item.Find( "Decal" ) is { } decal )
			return StaticDecal( item, decal );

		if ( item.Parent is not null || (EntityIndex( item ) < 0 && item.Prefab is null && className != "func_ladder") )
			return null;

		if ( IsBrushClass( className ) && item.ModelIndex <= 0 )
			return null;

		if ( item.Find( "Monster" ) is not null || item.Prefab?.Contains( "/entities/npcs/", StringComparison.Ordinal ) == true )
			return Monster( item );

		if ( item.Prefab is not null && className.StartsWith( "xen_", StringComparison.Ordinal ) )
			return Scenery( item );

		if ( className.StartsWith( "weapon_", StringComparison.Ordinal ) || className.StartsWith( "ammo_", StringComparison.Ordinal )
			|| className.StartsWith( "item_", StringComparison.Ordinal ) || className is "weaponbox" or "world_items" )
			return Pickup( item );

		foreach ( var type in Priority )
		{
			if ( item.Find( type ) is { } first && Component( item, type, first ) is { } pairs )
				return pairs;
		}

		foreach ( var component in item.Components )
		{
			if ( Component( item, item.TypeOf( component ), component ) is { } pairs )
				return pairs;
		}

		return Begin( item );
	}

	private Pairs StaticDecal( SceneObject item, JsonObject decal )
	{
		if ( MountFile( decal["Decals"], ".decal" ) is not { } path )
			return null;

		var pairs = new Pairs();
		pairs.Set( "classname", "infodecal" );
		pairs.Set( "origin", item.Position );
		pairs.Set( "texture", Uri.UnescapeDataString( System.IO.Path.GetFileNameWithoutExtension( path ) ) );

		if ( item.Find( "CampaignDecal" ) is not null )
			pairs.Set( "spawnflags", 2048 );

		return pairs;
	}

	private Pairs Monster( SceneObject item )
	{
		var p = Begin( item );
		var flags = 0;

		if ( item.Tags.Contains( "goldsrc_hitmonsterclip" ) )
			flags |= 4;

		if ( Bool( item.Override( "IsPrisoner" ) ) )
			flags |= 16;

		if ( Bool( item.Override( "PreDisaster" ) ) )
			flags |= 256;

		if ( Bool( item.Override( "FadeCorpse" ) ) )
			flags |= 512;

		if ( Bool( item.Override( "Gagged" ) ) )
			flags |= 2;

		if ( Bool( item.Override( "NonSolid" ) ) )
			flags |= 4;

		if ( Bool( item.Override( "WaitUntilProvoked" ) ) || Bool( item.Override( "WaitingForTrigger" ) ) || Bool( item.Override( "StartInactive" ) ) )
			flags |= 64;

		if ( item.ClassName is "monster_turret" or "monster_miniturret" or "monster_sentry" && (item.Override( "AutoActivate" ) is not { } autoActivate || Bool( autoActivate )) )
			flags |= 32;

		p.Flags( flags );
		p.NonZero( "body", Num( item.Override( "Body" ) ) );
		p.NonZero( "health", Num( item.Override( "Health", false ) ) );
		p.Text( "netname", item.Override( "AlertGroup" ) );
		p.Text( "netname", item.Override( "PathNode" ) );

		if ( item.ClassName != "monster_human_grunt" )
			p.NonZero( "skin", Num( item.Override( "Skin" ) ) );

		if ( item.ClassName is "monster_generic" or "monster_furniture"
			&& MountFile( item.Override( "ModelPath", false ) ?? item.Find( "ModelPhysics" )?["Model"], ".mdl" ) is { } model )
			p.Set( "model", model );

		if ( item.Override( "Pose" ) is { } pose )
		{
			p.Set( "pose", Enum( pose, item.ClassName switch
			{
				"monster_hevsuit_dead" => ["Back", "Sitting", "Stomach", "Table"],
				"monster_hgrunt_dead" => ["Stomach", "Side", "Sitting"],
				"monster_scientist_dead" => ["Back", "Stomach", "Sitting", "Hanging", "TableOne", "TableTwo", "TableThree"],
				_ => ["Back", "Side", "Stomach"]
			} ) );
		}

		if ( item.ClassName == "monster_hgrunt_dead" )
		{
			var commander = Bool( item.Override( "Commander" ) );
			var gun = item.Override( "HasGun" ) is not { } hasGun || Bool( hasGun );
			p.NonZero( "body", commander ? (gun ? 1 : 3) : (gun ? 0 : 2) );
		}

		if ( item.ClassName == "monster_scientist_dead" )
			p.NonZero( "body", Num( item.Override( "Head" ) ) );

		if ( item.Override( "Weapon" ) is { } weapon )
		{
			var weapons = Enum( weapon, ["FromModelBody", "Rifle", "Shotgun", "RifleWithGrenadeLauncher", "ShotgunWithGrenadeLauncher"] ) switch
			{
				2 => 8,
				3 => 1 | 4,
				4 => 8 | 4,
				_ => 1
			};

			if ( Bool( item.Override( "HandGrenades" ) ) )
				weapons |= 2;

			p.Set( "weapons", weapons );
		}

		if ( item.Override( "ImpactSurface" ) is { } surface )
			p.NonZero( "sound", Num( surface ) );

		if ( item.Override( "SweepArc" ) is { } arc )
			p.Set( "sweeparc", Num( arc ) );

		if ( item.Find( "NpcTrigger" ) is { } trigger )
		{
			p.Set( "TriggerCondition", Enum( trigger["When"], ["", "", "Damage", "", "Death", "", "", "", "", "", "SeePlayer"] ) );
			p.Text( "TriggerTarget", trigger["Target"] );
		}

		return p;
	}

	private static int Enum( JsonNode node, string[] names )
	{
		if ( node is JsonValue value && value.TryGetValue<int>( out var number ) )
			return number;

		var index = Array.IndexOf( names, Str( node ) );
		return index >= 0 ? index : (int)Num( node );
	}

	private Pairs Scenery( SceneObject item )
	{
		var p = Begin( item );

		if ( item.ChildRotation is { } rotation && rotation != Rotation.Identity )
			p.Set( "angles", AnglesOf( rotation ) );

		if ( Bool( item.Override( "SynchronizedHair" ) ) )
			p.Flags( 1 );

		return p;
	}

	private Pairs Pickup( SceneObject item )
	{
		var p = Begin( item );
		var flags = 0;

		if ( item.ClassName == "world_items" && item.Prefab is { } prefab )
		{
			var type = System.IO.Path.GetFileNameWithoutExtension( prefab ) switch
			{
				"item_antidote" => 42,
				"item_security" => 43,
				"item_battery" => 44,
				"item_suit" => 45,
				_ => 0
			};

			p.NonZero( "type", type );
		}

		if ( item.Find( "SuitItem" ) is { } suit && suit["Ammo"] is JsonObject ammo )
		{
			foreach ( var (path, count) in ammo )
			{
				var pool = System.IO.Path.GetFileNameWithoutExtension( path );
				var key = pool switch { "grenades" => "Hand Grenade", "tripmines" => "Trip Mine", "satchels" => "Satchel Charge", _ => pool };
				p.Set( key, Num( count ) );
			}
		}

		if ( Bool( item.Override( "ShortLogon" ) ) )
			flags |= 1;

		if ( item.ClassName != "weaponbox" && item.Override( "RespawnInMultiplayer" ) is { } respawn && !Bool( respawn ) )
			flags |= 1 << 30;

		p.Flags( flags );
		return p;
	}

	private Pairs TrainControls( SceneObject item )
	{
		if ( item.ClassName != "func_tracktrain" || item.Find( "TrackTrain" ) is not { } train || item.ModelIndex <= 0 || train["ControlBounds"] is not JsonObject bounds )
			return null;

		var sub = SubModels[item.ModelIndex];
		var mins = Vec( bounds["Mins"] ) + 1f;
		var maxs = Vec( bounds["Maxs"] ) - 1f;

		if ( (mins - sub.Mins).Length < 0.01f && (maxs - (sub.Maxs + (Vector3.Up * 72f))).Length < 0.01f )
			return null;

		var placed = Vec( train["PlacedOrigin"] );
		var index = SubModels.Count;

		SubModels.Add( new SubModel { Box = new BBox( mins + placed, maxs + placed ), Mins = mins + placed, Maxs = maxs + placed, HasBounds = true } );

		var pairs = new Pairs();
		pairs.Set( "classname", "func_traincontrols" );
		pairs.Set( "target", item.TargetName );
		pairs.Set( "model", $"*{index}" );
		return pairs;
	}

	private Pairs Component( SceneObject item, string type, JsonObject c )
	{
		var flags = 0;
		Pairs p;

		switch ( type )
		{
			case "Relay":
				p = Begin( item );

				if ( item.ClassName is "trigger_relay" or "trigger_auto" )
				{
					if ( Bool( c["FireOnce"] ) )
						flags |= 1;

					p.Set( "triggerstate", Str( Field( item, "OutputUse" ) ) switch { "Off" => 0, "On" => 1, _ => 2 } );
					p.Text( "globalstate", c["GlobalState"] );
				}

				break;

			case "MultiManager":
				p = Begin( item );
				p.RemoveAll( x => x.Key == "target" );

				if ( Bool( c["Threaded"] ) )
					flags |= 1;

				if ( c["Events"] is JsonArray events )
				{
					var used = new Dictionary<string, int>( StringComparer.Ordinal );

					foreach ( var entry in events )
					{
						if ( Str( entry?["Target"] ) is not { Length: > 0 } name )
							continue;

						var count = used.GetValueOrDefault( name );
						used[name] = count + 1;
						p.Add( new( count == 0 ? name : $"{name}#{count}", Format( Num( entry["Delay"] ) ) ) );
					}
				}

				break;

			case "TriggerVolume":
				p = Begin( item );

				if ( Bool( c["Hurt"] ) )
				{
					if ( Bool( c["TargetOnce"] ) )
						flags |= 1;

					if ( Bool( c["StartOff"] ) )
						flags |= 2;

					if ( Bool( c["NoClients"] ) )
						flags |= 8;

					if ( Bool( c["ClientsOnlyFire"] ) )
						flags |= 16;

					if ( Bool( c["ClientsOnly"] ) )
						flags |= 32;

					p.Set( "dmg", Num( c["Damage"] ) );
					p.NonZero( "damagetype", Num( c["DamageTypes"] ) );
				}
				else
				{
					if ( Bool( c["AllowMonsters"] ) )
						flags |= 1;

					if ( Bool( c["NoClients"] ) )
						flags |= 2;

					if ( Bool( c["AllowPushables"] ) )
						flags |= 4;

					if ( item.Find( "HudMessage" ) is { } triggerMessage )
						p.Set( "message", MessageText( triggerMessage["Message"] ) );
				}

				p.Set( "wait", Num( c["Wait"] ) );
				break;

			case "ChangeLevel":
				p = Begin( item );

				if ( Str( c["Destination"] ) is { } destination )
				{
					var file = System.IO.Path.GetFileName( destination );
					p.Set( "map", file.IndexOf( '.' ) is var dot and > 0 ? file[..dot] : file );
				}

				p.Text( "landmark", c["LandmarkName"] );
				p.Text( "changetarget", c["ChangeTargetName"] );
				p.NonZero( "changedelay", Num( c["ChangeDelay"] ) );

				if ( item.Find( "PhysicsCollider" ) is null )
					flags |= 2;

				break;

			case "EndSection":
				p = Begin( item );
				p.Text( "section", c["Section"] );

				if ( item.Find( "PhysicsCollider" ) is null )
					flags |= 1;

				break;

			case "MovementTrigger":
				p = Begin( item );

				if ( Bool( c["AllowMonsters"] ) )
					flags |= 1;

				if ( Bool( c["NoClients"] ) )
					flags |= 2;

				if ( item.ClassName == "trigger_gravity" )
					p.Set( "gravity", Num( c["Gravity"] ) );

				break;

			case "PushTrigger":
				p = Begin( item );
				var push = Vec( c["PushVelocity"] );
				p.Set( "speed", Round( push.Length ) );
				Direction( p, push );

				if ( Bool( c["Once"] ) )
					flags |= 1;

				if ( item.Find( "PhysicsCollider" ) is { } pushVolume && Str( pushVolume["__enabled"] ) is "false" or "False" )
					flags |= 2;

				break;

			case "MonsterJump":
				p = Begin( item );
				Direction( p, Vec( c["Velocity"] ).WithZ( 0f ) );
				break;

			case "CdAudio":
				p = Begin( item );
				p.Set( "health", Num( c["Track"] ) );
				p.NonZero( "radius", Num( c["Radius"] ) );
				break;

			case "CameraTrigger":
				p = Begin( item );
				p.Set( "wait", Num( c["Wait"] ) );
				p.Text( "moveto", c["Path"] );
				p.NonZero( "speed", Num( c["Speed"] ) );
				p.NonZero( "acceleration", Num( c["Acceleration"] ) );
				p.NonZero( "deceleration", Num( c["Deceleration"] ) );

				if ( Bool( c["StartAtPlayer"] ) )
					flags |= 1;

				if ( Bool( c["LookAtPlayer"] ) )
					flags |= 2;

				if ( Bool( c["TakeControl"] ) )
					flags |= 4;

				break;

			case "FrictionVolume":
				p = Begin( item );
				p.Set( "modifier", Round( Num( c["Multiplier"] ) * 100f ) );
				break;

			case "AutoSave" or "MonsterClip" or "Landmark" or "MapPoint" or "TransitionVolume" or "HalfLifeLadder" or "WallCharger" or "WeaponStrip" or "GruntRepel" or "TurretControls":
				p = Begin( item );
				break;

			case "BrushMover":
				p = Mover( item, c, ref flags );
				break;

			case "WallBrush":
				p = Begin( item );

				if ( Bool( c["VisualOnly"] ) )
					flags |= 1;

				if ( Bool( c["Conveyor"] ) )
				{
					p.Set( "speed", Num( c["Speed"] ) );
					Direction( p, Vec( c["Direction"] ) );

					if ( !Solid( item ) )
						flags |= 2;
				}

				break;

			case "ToggleBrush":
				p = Begin( item );

				if ( Bool( c["StartHidden"] ) )
					flags |= 1;

				break;

			case "BreakableBrush":
				p = Breakable( item, c, ref flags );
				break;

			case "RotatingBrush":
				p = Begin( item );
				p.Set( "speed", Num( c["Speed"] ) );
				p.Set( "fanfriction", Round( Num( c["Friction"] ) * 100f ) );
				p.NonZero( "dmg", Num( c["Damage"] ) );
				p.Set( "Volume", Round( Num( c["Volume"] ) * 10f ) );

				var axis = Vec( c["Axis"] );

				if ( axis.x + axis.y + axis.z < 0f )
					flags |= 2;

				AxisFlags( axis, ref flags, 4, 8 );

				if ( Bool( c["StartOn"] ) )
					flags |= 1;

				if ( Bool( c["Accelerate"] ) )
					flags |= 16;

				if ( Bool( c["HurtTouch"] ) )
					flags |= 32;

				if ( !Solid( item ) )
					flags |= 64;

				if ( SoundFile( c["MoveSound"] ) is { } fan )
				{
					p.Set( "message", fan );
					flags |= SoundAttenuation( c["MoveSound"], 0.8f ) switch { 2f => 128, 1.25f => 256, _ => 0 };
				}

				break;

			case "PendulumBrush":
				p = Begin( item );
				p.Set( "distance", Num( c["Distance"] ) );
				p.Set( "speed", Num( c["MaxSpeed"] ) );
				p.NonZero( "damp", Round( Num( c["Damping"] ) * 1000f ) );
				p.NonZero( "dmg", Num( c["Damage"] ) );
				AxisFlags( Vec( c["Axis"] ), ref flags, 64, 128 );

				if ( Bool( c["StartOn"] ) )
					flags |= 1;

				if ( !Solid( item ) )
					flags |= 8;

				if ( Bool( c["AutoReturn"] ) )
					flags |= 16;

				break;

			case "MomentaryRotButton":
				p = Begin( item );
				p.Set( "distance", Num( c["Distance"] ) );
				p.Set( "speed", Num( c["Speed"] ) );
				p.NonZero( "returnspeed", Num( c["ReturnSpeed"] ) );
				AxisFlags( Vec( c["Axis"] ), ref flags, 64, 128 );

				if ( !Bool( c["UseEnabled"] ) )
					flags |= 1;

				if ( Bool( c["AutoReturn"] ) )
					flags |= 16;

				p.NonZero( "sounds", SoundIndex( c["MoveSound"], ButtonSounds, 0 ) );
				break;

			case "MomentaryDoor":
				p = Begin( item );
				Slide( p, item, Vec( c["SlideOffset"] ), 0f );

				if ( Bool( c["StartOpen"] ) )
					flags |= 1;

				p.NonZero( "movesnd", NumberedSound( c["MoveSound"], "doors/doormove" ) );
				break;

			case "PlatformBrush" or "TrackChange":
				p = Platform( item, type, c, ref flags );
				break;

			case "TrackTrain":
				p = Train( item, c, ref flags );
				break;

			case "PathNode":
				p = Begin( item );
				p.NonZero( "speed", Num( c["Speed"] ) );
				p.NonZero( "wait", Num( c["Wait"] ) );

				if ( Bool( c["IsTrack"] ) )
				{
					if ( Bool( c["Disabled"] ) )
						flags |= 1;

					if ( Bool( c["FireOnce"] ) )
						flags |= 2;

					if ( Bool( c["AlternateReverse"] ) )
						flags |= 4;

					if ( Bool( c["DisablesControls"] ) )
						flags |= 8;

					if ( Bool( c["UseAlternate"] ) )
						flags |= 0x8000;

					p.Set( "altpath", ReferencedName( c["Alternate"] ) );
					p.Set( "netname", OutputName( c["OnDeadEnd"] ) );
				}
				else
				{
					if ( Bool( c["WaitForTrigger"] ) )
						flags |= 1;

					if ( Bool( c["FireOnce"] ) )
						flags |= 4;
				}

				if ( Bool( c["Teleport"] ) )
					flags |= 2;

				p.Set( "message", OutputName( c["OnPass"] ) );
				break;

			case "AmbientSound":
				p = Begin( item );
				p.Set( "message", Str( c["Sentence"] ) is { Length: > 0 } sentence ? sentence : SoundFile( c["Sound"] ) );
				p.Set( "health", Round( Num( c["Volume"] ) * 10f ) );

				foreach ( var (key, name) in new[] { ("preset", "Preset"), ("pitch", "Pitch"), ("pitchstart", "PitchStart"), ("spinup", "SpinUp"), ("spindown", "SpinDown"),
					("volstart", "VolumeStart"), ("fadein", "FadeIn"), ("fadeout", "FadeOut"), ("lfotype", "LfoType"), ("lforate", "LfoRate"),
					("lfomodpitch", "LfoPitch"), ("lfomodvol", "LfoVolume"), ("cspinup", "IncrementalSpinUp") } )
					p.NonZero( key, Num( c[name] ) );

				flags |= Num( c["Attenuation"] ) switch { 0f => 1, 2f => 2, 0.8f => 8, _ => 0 };

				if ( Bool( c["StartSilent"] ) )
					flags |= 16;

				if ( Bool( c["OneShot"] ) )
					flags |= 32;

				break;

			case "AnnouncementSpeaker":
				p = Begin( item );

				if ( Str( c["Sentence"] ) is { } speech )
				{
					var preset = Array.IndexOf( SpeakerPresets, speech );

					if ( preset >= 0 )
						p.Set( "preset", preset + 1 );
					else
						p.Set( "message", speech );
				}

				p.Set( "health", Round( Num( c["Volume"] ) * 10f ) );

				if ( Bool( c["StartSilent"] ) )
					flags |= 1;

				break;

			case "SoundRoom":
				p = Begin( item );
				p.Set( "roomtype", Num( c["RoomType"] ) );
				p.Set( "radius", Num( c["Radius"] ) );
				break;

			case "Light":
				p = Begin( item );
				p.NonZero( "style", Num( c["Style"] ) );
				p.Text( "pattern", c["Pattern"] );

				if ( !Bool( c["IsOn"] ) )
					flags |= 1;

				break;

			case "SpriteEffect":
				p = Sprite( item, c, ref flags );
				break;

			case "SpriteCycler":
				p = Begin( item );

				if ( Referenced( c["Studio"] )?.Find( "SkinnedModelRenderer" ) is { } studio )
					p.Set( "model", MountFile( studio["Model"], ".mdl" ) );
				else if ( item.Find( "SpriteEffect" ) is { } cycled )
					p.Set( "model", MountFile( cycled["Frames"], ".spr" ) );

				p.NonZero( "framerate", Num( c["FrameRate"] ) );
				break;

			case "ModelCycler":
				p = Begin( item );

				if ( Referenced( c["Renderer"] ) is { } cyclerModel && cyclerModel.Find( "SkinnedModelRenderer" ) is { } cyclerRenderer )
				{
					p.Set( "model", MountFile( cyclerRenderer["Model"], ".mdl" ) );

					if ( cyclerModel.Rotation != Rotation.Identity )
						p.Set( "angles", AnglesOf( cyclerModel.Rotation ) );
				}

				break;

			case "BeamEffect":
				p = Beam( item, c, ref flags );
				break;

			case "SparkEffect":
				p = Begin( item );
				p.Set( "MaxDelay", Num( c["MaxDelay"] ) );

				if ( Bool( c["Toggleable"] ) )
					flags |= 32;

				if ( Bool( c["StartOn"] ) )
					flags |= 64;

				break;

			case "ExplosionEffect":
				p = Begin( item );
				p.Set( "iMagnitude", Num( c["Magnitude"] ) );

				var explosionFlags = new[] { "NoDamage", "Repeatable", "NoFireball", "NoSmoke", "NoDecal", "NoSparks" };

				for ( var i = 0; i < explosionFlags.Length; i++ )
				{
					if ( Bool( c[explosionFlags[i]] ) )
						flags |= 1 << i;
				}

				break;

			case "GibShooter":
				p = Shooter( item, c, ref flags );
				break;

			case "Funnel":
				p = Begin( item );

				if ( Bool( c["Reverse"] ) )
					flags |= 1;

				break;

			case "Shake":
				p = Begin( item );
				p.Set( "amplitude", Num( c["Amplitude"] ) );
				p.Set( "frequency", Num( c["Frequency"] ) );
				p.Set( "duration", Num( c["Duration"] ) );

				if ( Num( c["Radius"] ) == 0f )
					flags |= 1;
				else
					p.Set( "radius", Num( c["Radius"] ) );

				break;

			case "ScreenFade":
				p = Begin( item );
				var tint = Col( c["Tint"] );
				p.Set( "rendercolor", Bytes( tint ) );
				p.Set( "renderamt", MathF.Round( tint.a * 255f ) );
				p.Set( "duration", Round( Num( c["Duration"] ) ) );
				p.Set( "holdtime", Round( Num( c["Hold"] ) ) );

				if ( item.Find( "RestartLevel" ) is { } restart )
				{
					p.Set( "message", MessageText( restart["Message"] ) );
					p.Set( "messagetime", Num( restart["MessageTime"] ) );
					p.Set( "loadtime", Num( restart["LoadTime"] ) );
					break;
				}

				if ( Bool( c["FadeIn"] ) )
					flags |= 1;

				if ( Bool( c["Modulate"] ) )
					flags |= 2;

				if ( Bool( c["OnlyActivator"] ) )
					flags |= 4;

				break;

			case "HudMessage" when item.ClassName == "env_message":
				p = Begin( item );
				p.Set( "message", MessageText( c["Message"] ) );

				if ( Bool( c["FireOnce"] ) )
					flags |= 1;

				if ( Bool( c["AllPlayers"] ) )
					flags |= 2;

				if ( SoundFile( c["Sound"] ) is { } messageSound )
				{
					p.Set( "messagesound", messageSound );
					p.Set( "messagevolume", Round( SoundVolume( c["Sound"] ) * 10f ) );
					p.NonZero( "messageattenuation", SoundAttenuation( c["Sound"], 2f ) switch { 1.25f => 1, 0.8f => 2, 0f => 3, _ => 0 } );
				}

				break;

			case "RenderController":
				p = Begin( item );
				flags = Int( c["Mask"] );
				Render( p, c );
				break;

			case "ScriptedSequence":
				p = Begin( item );
				p.Text( "m_iszEntity", c["ActorName"] );
				p.Text( "m_iszPlay", c["PlaySequence"] );
				p.Text( "m_iszIdle", c["IdleSequence"] );
				p.NonZero( "m_flRadius", Num( c["SearchRadius"] ) );
				p.NonZero( "m_fMoveTo", Num( c["MoveTo"] ) );

				if ( !Bool( c["RemoveOnFinish"] ) )
					flags |= 4;

				if ( Bool( c["LeaveCorpse"] ) )
					flags |= 8;

				break;

			case "ScriptedSentence":
				p = Begin( item );
				p.Text( "sentence", c["Sentence"] );
				p.Text( "entity", c["Speaker"] );
				p.Text( "listener", c["Listener"] );
				p.Set( "duration", Num( c["Duration"] ) );
				p.NonZero( "refire", Num( c["Repeat"] ) );
				p.NonZero( "radius", Num( c["Radius"] ) );
				p.Set( "volume", Round( Num( c["Volume"], 1f ) * 10f ) );
				p.NonZero( "attenuation", Num( c["Attenuation"] ) switch { 1.25f => 1, 0.8f => 2, 0f => 3, _ => 0 } );
				flags = Int( c["SpawnFlags"] );
				break;

			case "MonsterMaker":
				p = Begin( item );
				p.Text( "monstertype", c["ChildClass"] );
				p.Text( "netname", c["ChildName"] );
				p.Set( "monstercount", Num( c["Count"] ) );
				p.Set( "m_imaxlivechildren", Num( c["MaxLive"] ) );
				p.Set( "delay", Num( c["Interval"] ) );

				if ( item.TargetName is { Length: > 0 } && Bool( c["StartActive"] ) )
					flags |= 1;

				if ( Bool( c["Cyclic"] ) )
					flags |= 4;

				if ( Bool( c["HitMonsterClip"] ) )
					flags |= 8;

				break;

			case "MultiSource":
				p = Begin( item );
				p.Text( "globalstate", c["GlobalState"] );
				break;

			case "GlobalSwitch":
				p = Begin( item );
				p.Text( "globalstate", c["GlobalState"] );
				p.NonZero( "triggermode", Num( c["Mode"] ) );

				if ( Str( c["GlobalState"] ) is { } global && Globals( global ) is { } initial )
				{
					flags |= 1;
					p.NonZero( "initialstate", initial );
				}

				break;

			case "Counter":
				p = Begin( item );
				p.Set( "count", Num( c["Remaining"] ) );

				if ( Bool( c["NoMessage"] ) )
					flags |= 1;

				if ( item.Find( "HudMessage" ) is { } counterMessage )
					p.Set( "message", MessageText( counterMessage["Message"] ) );

				break;

			case "TargetChanger":
				p = Begin( item );
				p.Text( "m_iszNewTarget", c["NewTarget"] );
				break;

			case "BubbleVolume":
				p = Begin( item );
				var current = Vec( c["Current"] );

				if ( !current.WithZ( 0f ).IsNearlyZero() )
				{
					p.Set( "angles", new Vector3( 0f, Round( MathF.Atan2( current.y, current.x ).RadianToDegree() ), 0f ) );
					p.Set( "current", MathF.Round( current.Length ) );
				}

				p.Set( "density", Num( c["Density"] ) );
				p.Set( "frequency", MathF.Round( (2.5f - Num( c["Interval"] )) * 10f ) );

				if ( !Bool( c["StartOn"] ) )
					flags |= 1;

				break;

			case "MortarField":
				p = Begin( item );
				p.Set( "m_flSpread", Num( c["Spread"] ) );
				p.Set( "m_iCount", Num( c["Count"] ) );
				p.Set( "m_fControl", Num( c["Control"] ) );
				p.Text( "m_iszXController", c["XController"] );
				p.Text( "m_iszYController", c["YController"] );
				break;

			case "BrushTurret":
				p = Turret( item, c, ref flags );
				break;

			case "GunTarget":
				p = Begin( item );
				p.Set( "speed", Num( c["Speed"] ) );
				p.NonZero( "health", Num( c["MaxHealth"] ) );
				p.Text( "message", c["HitTarget"] );

				if ( Bool( c["StartOn"] ) )
					flags |= 1;

				break;

			case "XenPlantLight":
				p = Begin( item );

				if ( ChildObject( item, "Model" )?.Rotation is { } plantRotation && plantRotation != Rotation.Identity )
					p.Set( "angles", AnglesOf( plantRotation ) );

				var glow = Col( c["GlowColor"] );
				p.Set( "rendercolor", Bytes( glow ) );
				p.Set( "renderamt", MathF.Round( glow.a * 255f ) );
				break;

			case "BoidFlock":
				p = Begin( item );
				p.Set( "iFlockSize", Num( c["Count"] ) );
				p.Set( "flFlockRadius", Num( c["Radius"] ) );
				break;

			case "GonarchNode":
				p = Begin( item );
				p.NonZero( "radius", Num( c["Radius"] ) );
				p.NonZero( "health", Num( c["StageHealth"] ) );
				p.NonZero( "reachdelay", Num( c["Delay"] ) );
				p.Text( "presequence", c["BeforeMove"] );
				p.Text( "reachsequence", c["OnArrival"] );
				p.Text( "reachtarget", c["ReachTarget"] );

				if ( Bool( c["Run"] ) )
					flags |= 1;

				if ( Bool( c["Wait"] ) )
					flags |= 2;

				break;

			case "BloodEmitter":
				p = Begin( item );
				p.NonZero( "color", Str( c["Blood"] ) == "Yellow" ? 1 : 0 );
				p.Set( "amount", Num( c["Amount"] ) );
				Direction( p, Vec( c["Direction"] ) );

				if ( Bool( c["RandomDirection"] ) )
					flags |= 1;

				if ( Bool( c["Stream"] ) )
					flags |= 2;

				if ( Bool( c["AtPlayer"] ) )
					flags |= 4;

				if ( Bool( c["LeaveDecal"] ) )
					flags |= 8;

				break;

			case "GameText":
				p = Begin( item );

				if ( c["Message"] is JsonObject message )
				{
					p.Set( "message", Str( message["Text"] )?.Replace( "\n", "\\n" ) );

					if ( Str( message["Position"] )?.Split( ',' ) is { Length: 2 } position )
					{
						p.Set( "x", Float( position[0] ) );
						p.Set( "y", Float( position[1] ) );
					}

					p.Set( "color", Bytes( Col( message["Color"] ) ) );
					p.Set( "color2", Bytes( Col( message["Color2"] ) ) );
					p.NonZero( "effect", Num( message["Effect"] ) );
					p.Set( "fadein", Num( message["FadeIn"] ) );
					p.Set( "fadeout", Num( message["FadeOut"] ) );
					p.NonZero( "fxtime", Num( message["FxTime"] ) );
					p.Set( "holdtime", Num( message["HoldTime"] ) );
				}

				p.NonZero( "channel", Num( c["Channel"] ) );

				if ( Bool( c["AllPlayers"] ) )
					flags |= 1;

				break;

			case "BeverageDispenser":
				p = Begin( item );
				p.Set( "health", Num( c["Stock"] ) );
				p.NonZero( "skin", Num( c["Skin"] ) );
				break;

			case "PlacedCharge":
				p = Begin( item );
				var mine = AnglesOf( item.Rotation );
				p.Set( "angles", new Vector3( -mine.x, mine.y, mine.z ) );

				if ( Bool( c["FastPowerUp"] ) )
					flags |= 1;

				break;

			case "TriggeredDecal":
				p = Begin( item, "infodecal" );

				if ( MountFile( c["Definition"], ".decal" ) is { } definition )
					p.Set( "texture", Uri.UnescapeDataString( System.IO.Path.GetFileNameWithoutExtension( definition ) ) );

				if ( Bool( c["CampaignOnly"] ) )
					flags |= 2048;

				break;

			default:
				return null;
		}

		p.Flags( flags );
		return p;
	}

	private SceneObject ChildObject( SceneObject parent, string name )
	{
		foreach ( var item in _objects )
		{
			if ( item.Parent == parent && item.Name == name )
				return item;
		}

		return null;
	}

	private int? Globals( string name )
	{
		foreach ( var item in _objects )
		{
			if ( item.Find( "MapState" )?["Globals"] is JsonObject globals && globals[name] is { } value )
				return Int( value );
		}

		return null;
	}

	private void Slide( Pairs pairs, SceneObject item, Vector3 slide, float lipDefault )
	{
		if ( slide.IsNearlyZero() )
			return;

		var direction = slide.Normal;
		var size = ModelSize( item );
		var extent = MathF.Abs( direction.x * size.x ) + MathF.Abs( direction.y * size.y ) + MathF.Abs( direction.z * size.z );
		var lip = Round( extent - slide.Length );

		Direction( pairs, direction );

		if ( lip != lipDefault )
			pairs.Set( "lip", lip );
	}

	private Pairs Mover( SceneObject item, JsonObject c, ref int flags )
	{
		var p = Begin( item );
		var button = Bool( c["IsButton"] );
		var rotating = Bool( c["Rotating"] );

		p.Set( "speed", Num( c["Speed"] ) );
		p.Set( "wait", Num( c["Wait"] ) );
		p.NonZero( "dmg", Num( c["Damage"] ) );

		if ( button && Bool( c["Shootable"] ) )
			p.Set( "health", 1f );

		if ( !button && Bool( c["StartOpen"] ) )
			flags |= 1;

		if ( Bool( c["OneWay"] ) )
			flags |= 16;

		if ( Bool( c["Toggle"] ) )
			flags |= 32;

		if ( button ? !Bool( c["UseEnabled"] ) : Bool( c["UseEnabled"] ) )
			flags |= 256;

		if ( rotating )
		{
			var offset = Vec( c["AngleOffset"] );
			var distance = AxisValue( offset );

			AxisFlags( offset, ref flags, 64, 128 );

			if ( distance < 0f )
				flags |= 2;

			p.Set( "distance", MathF.Abs( distance ) );

			if ( item.ClassName == "func_rot_button" && !Solid( item ) )
				flags |= 1;
		}
		else
		{
			var slide = Vec( c["SlideOffset"] );

			if ( button && slide.IsNearlyZero() )
				flags |= 1;

			Slide( p, item, slide, button ? 4f : 0f );
		}

		if ( button && !rotating && c["Sparks"] is JsonObject )
			flags |= 64;

		if ( !button && !Solid( item ) && !HasWater( item ) )
			flags |= 8;

		if ( button )
			p.NonZero( "sounds", SoundIndex( c["MoveSound"], ButtonSounds, 0 ) );
		else
		{
			p.NonZero( "movesnd", NumberedSound( c["MoveSound"], "doors/doormove" ) );
			p.NonZero( "stopsnd", NumberedSound( c["StopSound"], "doors/doorstop" ) );
			p.Set( "netname", OutputName( c["OnClose"] ) );
		}

		p.NonZero( "locked_sound", SoundIndex( c["LockedSound"], ButtonSounds, 0 ) );
		p.NonZero( "unlocked_sound", SoundIndex( c["UnlockedSound"], ButtonSounds, 0 ) );

		if ( HasWater( item ) )
			p.Set( "skin", (int)GoldSrc.Bsp.Contents.Water );

		return p;
	}

	private bool HasWater( SceneObject item )
	{
		foreach ( var other in _objects )
		{
			if ( other.Parent == item && other.Find( "LiquidBrush" ) is not null )
				return true;
		}

		return false;
	}

	private Pairs Breakable( SceneObject item, JsonObject c, ref int flags )
	{
		var p = Begin( item );
		p.Set( "health", Num( c["Health"] ) );
		p.Set( "material", Num( c["MaterialType"] ) );
		p.NonZero( "delay", Num( c["PressureDelay"] ) );

		if ( Str( c["DropPrefab"] ) is { } drop )
		{
			var name = System.IO.Path.GetFileNameWithoutExtension( drop );
			var index = Array.FindIndex( SpawnObjects, x => string.Equals( x, name, StringComparison.OrdinalIgnoreCase ) );

			if ( index > 0 )
				p.Set( "spawnobject", index );
		}

		if ( Referenced( c["Explosion"] )?.Find( "ExplosionEffect" ) is { } explosion )
			p.NonZero( "explodemagnitude", Num( explosion["Magnitude"] ) );

		if ( Bool( c["TriggerOnly"] ) )
			flags |= 1;

		if ( Bool( c["BreakOnTouch"] ) )
			flags |= 2;

		if ( Bool( c["BreakOnPressure"] ) )
			flags |= 4;

		if ( Bool( c["PushableBreakable"] ) )
			flags |= 128;

		if ( Bool( c["CrowbarSensitive"] ) )
			flags |= 256;

		if ( item.Find( "PushableBrush" ) is { } pushable )
		{
			var size = item.Find( "BoxCollider" )?["Scale"] is { } scale ? Vec( scale ) : ModelSize( item );
			p.NonZero( "buoyancy", Buoyancy( Int( pushable["Buoyancy"] ), size ) );

			p.NonZero( "friction", 400f - Num( pushable["MaxSpeed"], 400f ) );
		}

		return p;
	}

	private Pairs Platform( SceneObject item, string type, JsonObject c, ref int flags )
	{
		var p = Begin( item );

		p.Set( "height", Num( c["Height"] ) );
		p.Set( "speed", Num( c["Speed"] ) );
		p.Set( "volume", Num( c["Volume"] ) );
		p.NonZero( "movesnd", SoundIndex( c["MoveSound"], PlatMoveSounds, 1 ) );
		p.NonZero( "stopsnd", SoundIndex( c["StopSound"], PlatStopSounds, 1 ) );

		var offset = Vec( c["AngleOffset"] );

		if ( AxisValue( offset ) is var rotation and not 0f )
		{
			p.Set( "rotation", rotation );
			AxisFlags( offset, ref flags, 64, 128 );
		}

		if ( type == "TrackChange" )
		{
			p.Set( "toptrack", ReferencedName( c["TopTrack"] ) );
			p.Set( "bottomtrack", ReferencedName( c["BottomTrack"] ) );
			p.Set( "train", ReferencedName( c["Train"] ) );

			if ( !Bool( c["StartAtTop"] ) )
				flags |= 8;

			if ( Bool( c["DontMove"] ) )
				flags |= 16;
		}
		else if ( Bool( c["Toggle"] ) )
		{
			flags |= 1;
		}

		return p;
	}

	private Pairs Train( SceneObject item, JsonObject c, ref int flags )
	{
		var tracked = item.ClassName == "func_tracktrain";
		var p = Begin( item );

		p.Set( "origin", Vec( c["PlacedOrigin"] ) );
		p.Text( "globalname", c["GlobalName"] );
		p.Set( "speed", Num( c["MaxSpeed"] ) );
		p.Set( "dmg", Num( c["Damage"] ) );
		p.Set( "volume", Round( Num( c["Volume"] ) * (tracked ? 10f : 1f) ) );
		p.Set( "target", ReferencedName( c["Path"] ) ?? Str( Field( item, "Target" ) ) );

		if ( Bool( c["NoPitch"] ) )
			flags |= 1;

		if ( tracked )
		{
			p.NonZero( "startspeed", Num( c["StartSpeed"] ) );
			p.NonZero( "bank", Num( c["Bank"] ) );
			p.NonZero( "wheels", Num( c["WheelBase"] ) );
			p.NonZero( "height", Num( c["Height"] ) );

			if ( Bool( c["NoControl"] ) )
				flags |= 2;

			if ( Bool( c["ForwardOnly"] ) )
				flags |= 4;

			p.NonZero( "sounds", SoundIndex( c["MoveSound"], TrainSounds, 0 ) );
		}
		else
		{
			if ( item.TargetName is not { Length: > 0 } && Bool( c["WaitForTrigger"] ) )
				flags |= 1;

			p.NonZero( "movesnd", SoundIndex( c["MoveSound"], PlatMoveSounds, 1 ) );
			p.NonZero( "stopsnd", SoundIndex( c["StopSoundEvent"], PlatStopSounds, 1 ) );
		}

		if ( !Solid( item ) )
			flags |= 8;

		return p;
	}

	private Pairs Sprite( SceneObject item, JsonObject c, ref int flags )
	{
		var p = Begin( item );
		p.Set( "model", MountFile( c["Frames"], ".spr" ) );
		p.NonZero( "framerate", Num( c["FrameRate"] ) );
		p.Set( "scale", Num( c["Scale"], 1f ) );
		p.NonZero( "rendermode", Num( c["RenderMode"] ) );
		p.NonZero( "renderamt", Num( c["RenderAmount"] ) );

		if ( Bytes( Col( c["RenderColor"] ) ) is var rgb && !rgb.IsNearlyZero() )
			p.Set( "rendercolor", rgb );

		if ( Bool( c["NoDissipation"] ) )
			p.Set( "renderfx", 14 );

		if ( item.TargetName is { Length: > 0 } && Bool( c["StartOn"] ) )
			flags |= 1;

		if ( Bool( c["PlayOnce"] ) )
			flags |= 2;

		return p;
	}

	private Pairs Beam( SceneObject item, JsonObject c, ref int flags )
	{
		var laser = Bool( c["Laser"] );
		var p = Begin( item );

		p.Text( "LightningStart", c["StartTarget"] );
		p.Text( laser ? "LaserTarget" : "LightningEnd", c["EndTarget"] );
		p.Set( "texture", MountFile( c["Texture"], ".spr" ) );

		if ( laser )
			p.Set( "EndSprite", MountFile( c["EndSprite"], ".spr" ) );

		p.NonZero( "life", Num( c["Life"] ) );
		p.NonZero( "StrikeTime", Num( c["Restrike"] ) );
		p.NonZero( "Radius", Num( c["Radius"] ) );
		p.Set( laser ? "width" : "BoltWidth", Num( c["Width"] ) );
		p.NonZero( "NoiseAmplitude", Num( c["NoiseAmplitude"] ) );
		p.NonZero( "TextureScroll", Num( c["TextureScroll"] ) );
		p.NonZero( "framestart", Num( c["FrameStart"] ) );
		p.NonZero( "framerate", Num( c["FrameRate"] ) );
		p.NonZero( "damage", Num( c["Damage"] ) );
		p.NonZero( "renderamt", Num( c["RenderAmount"] ) );

		if ( Bytes( Col( c["RenderColor"] ) ) is var rgb && !rgb.IsNearlyZero() )
			p.Set( "rendercolor", rgb );

		var beamFlags = new[] { "StartOn", "Toggleable", "RandomRestrike", "Ring", "SparkStart", "SparkEnd", "Decals", "ShadeIn", "ShadeOut" };

		for ( var i = 0; i < beamFlags.Length; i++ )
		{
			if ( Bool( c[beamFlags[i]] ) )
				flags |= 1 << i;
		}

		return p;
	}

	private Pairs Shooter( SceneObject item, JsonObject c, ref int flags )
	{
		var p = Begin( item );
		var human = Bool( c["Human"] );

		if ( !human && Str( c["Asset"] ) is { Length: > 0 } asset )
			p.Set( "shootmodel", asset.StartsWith( "mount://", StringComparison.Ordinal ) ? MountFile( c["Asset"], ".mdl" ) : $"sprites/{asset}.spr" );

		p.Set( "m_iGibs", Num( c["Count"] ) );
		p.Set( "m_flVelocity", Num( c["Speed"] ) );
		p.Set( "m_flVariance", Num( c["Variance"] ) );
		p.Set( "delay", Num( c["Interval"] ) );
		p.Set( "m_flGibLife", Num( c["Lifetime"] ) );
		Direction( p, Vec( c["Direction"] ) );

		if ( Bool( c["Repeatable"] ) )
			flags |= 1;

		if ( human )
			return p;

		p.Set( "scale", Num( c["Scale"], 1f ) );
		p.NonZero( "skin", Num( c["Skin"] ) );

		var tint = Col( c["Tint"] );
		var colored = tint.r != 1f || tint.g != 1f || tint.b != 1f;
		var mode = Bool( c["Additive"] ) ? 5 : colored || tint.a != 1f ? 2 : 0;

		if ( mode != 0 )
		{
			p.Set( "rendermode", mode );
			p.Set( "renderamt", MathF.Round( tint.a * 255f ) );

			if ( colored )
				p.Set( "rendercolor", Bytes( tint ) );
		}

		p.Set( "shootsounds", Str( c["ImpactSound"] ) switch { "debris/glass" => 0, "debris/wood" => 1, "debris/metal" => 2, "debris/flesh" => 3, "debris/concrete" => 4, _ => -1 } );

		return p;
	}

	private Pairs Turret( SceneObject item, JsonObject c, ref int flags )
	{
		var p = Begin( item );
		var range = Vec( c["Range"] );
		var rate = Vec( c["Rate"] );
		var tolerance = Vec( c["Tolerance"] );
		var barrel = Vec( c["Barrel"] );

		p.NonZero( "pitchrange", range.x );
		p.NonZero( "yawrange", range.y );
		p.NonZero( "pitchrate", rate.x );
		p.NonZero( "yawrate", rate.y );
		p.NonZero( "pitchtolerance", tolerance.x );
		p.NonZero( "yawtolerance", tolerance.y );
		p.NonZero( "barrel", barrel.x );
		p.NonZero( "barrely", -barrel.y );
		p.NonZero( "barrelz", barrel.z );

		if ( Str( c["SightRange"] )?.Split( ',' ) is { Length: 2 } sight )
		{
			p.NonZero( "minRange", Float( sight[0] ) );
			p.NonZero( "maxRange", Float( sight[1] ) );
		}

		p.NonZero( "persistence", Num( c["Persistence"] ) );
		p.Set( "firerate", Num( c["FireRate"] ) );
		p.NonZero( "firespread", Num( c["Spread"] ) switch { 0.025f => 1, 0.05f => 2, 0.1f => 3, 0.25f => 4, _ => 0 } );
		p.NonZero( "iMagnitude", Num( c["Magnitude"] ) );
		p.Text( "laserentity", c["LaserName"] );
		p.NonZero( "spritescale", Num( c["SpriteScale"] ) );

		if ( Str( c["Flash"] ) is { Length: > 0 } flash )
			p.Set( "spriteflash", $"sprites/{flash}.spr" );

		if ( Str( c["Smoke"] ) is { Length: > 0 } smoke )
			p.Set( "spritesmoke", $"sprites/{smoke}.spr" );

		if ( SoundFile( c["RotateSound"] ) is { } rotate )
			p.Set( "rotatesound", rotate );

		if ( Num( c["Damage"] ) > 0f && item.ClassName == "func_tank" )
		{
			p.Set( "bullet", 1 );
			p.Set( "bullet_damage", Num( c["Damage"] ) );
		}

		if ( Bool( c["Active"] ) )
			flags |= 1;

		if ( Bool( c["RequireSight"] ) )
			flags |= 16;

		if ( Bool( c["Controllable"] ) )
			flags |= 32;

		return p;
	}
}
