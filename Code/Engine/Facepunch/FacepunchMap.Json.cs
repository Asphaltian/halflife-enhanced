using System;
using System.Globalization;
using System.Text.Json.Nodes;

namespace GoldSrc.Facepunch;

partial class FacepunchMap
{
	private sealed class SceneObject
	{
		public JsonObject Json { get; private init; }
		public SceneObject Parent { get; private init; }
		public string Name { get; private set; }
		public string ClassName { get; private set; }
		public string TargetName { get; set; }
		public string Prefab { get; private init; }
		public Vector3 Position { get; private set; }
		public Vector3 LocalPosition { get; private set; }
		public Rotation Rotation { get; private set; } = Rotation.Identity;
		public Rotation WorldRotation { get; private set; } = Rotation.Identity;
		public Rotation? ChildRotation { get; private set; }
		public List<JsonObject> Components { get; } = [];
		public Dictionary<string, JsonNode> Overrides { get; } = new( StringComparer.Ordinal );
		public List<string> Tags { get; } = [];
		public int ModelIndex { get; set; }
		public Vector3 ModelOrigin { get; set; }

		public static SceneObject Read( JsonObject json, SceneObject parent, Dictionary<string, JsonObject> prefabs )
		{
			var prefab = Str( json["__Prefab"] );
			var item = new SceneObject
			{
				Json = json,
				Parent = parent,
				Prefab = prefab,
				PrefabRoot = prefab is null ? null : prefabs.GetValueOrDefault( prefab )
			};

			var source = item.PrefabRoot ?? json;
			item.Name = Str( json["Name"] ) ?? Str( item.PrefabRoot?["Name"] );

			if ( (json["Position"] ?? source["Position"]) is { } position )
				item.Position = Vec( position );

			if ( (json["Rotation"] ?? source["Rotation"]) is { } rotation )
				item.Rotation = Rot( rotation );

			if ( Str( json["Tags"] ?? source["Tags"] ) is { Length: > 0 } tags )
				item.Tags.AddRange( tags.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) );

			if ( json["Components"] is JsonArray components )
			{
				foreach ( var component in components )
				{
					if ( component is JsonObject value )
						item.Components.Add( value );
				}
			}

			if ( json["__PrefabInstancePatch"] is JsonObject patch )
				item.ReadPatch( patch );

			item.WorldRotation = item.Rotation;
			item.LocalPosition = item.Position;

			if ( parent is not null )
			{
				item.Position = parent.Position + (parent.WorldRotation * item.Position);
				item.WorldRotation = parent.WorldRotation * item.Rotation;
			}

			var name = item.Name ?? string.Empty;
			var open = name.IndexOf( " (", StringComparison.Ordinal );

			item.ClassName = open < 0 ? name : name[..open];

			foreach ( var component in item.Components )
			{
				if ( Str( component["TargetName"] ) is { Length: > 0 } targetName )
				{
					item.TargetName = targetName;
					break;
				}
			}

			if ( item.ClassName.Length == 0 && item.Find( "Monster" ) is { } monster && Str( monster["SourceClass"] ) is { Length: > 0 } sourceClass )
				item.ClassName = sourceClass;

			return item;
		}

		private void ReadPatch( JsonObject patch )
		{
			var root = Str( PrefabRoot?["__guid"] );

			if ( patch["AddedObjects"] is JsonArray added )
			{
				foreach ( var entry in added )
				{
					if ( entry?["Data"] is JsonObject data && Str( entry["ContainerProperty"] ) == "Components" )
						Components.Add( data );
				}
			}

			if ( patch["PropertyOverrides"] is not JsonArray overrides )
				return;

			foreach ( var entry in overrides )
			{
				if ( root is null && Str( entry?["Property"] ) == "Name" && Str( entry["Target"]?["Type"] ) == "GameObject" )
					root = Str( entry["Target"]["IdValue"] );
			}

			foreach ( var entry in overrides )
			{
				var property = Str( entry?["Property"] );
				var target = entry?["Target"];

				if ( property is null || target is null )
					continue;

				if ( Str( target["Type"] ) == "GameObject" )
				{
					if ( Str( target["IdValue"] ) != root )
					{
						if ( property == "Rotation" )
							ChildRotation ??= Rot( entry["Value"] );

						continue;
					}

					switch ( property )
					{
						case "Name":
							Name = Str( entry["Value"] );
							break;
						case "Position":
							Position = Vec( entry["Value"] );
							break;
						case "Rotation":
							Rotation = Rot( entry["Value"] );
							break;
						case "Tags" when Str( entry["Value"] ) is { } tags:
							Tags.Clear();
							Tags.AddRange( tags.Split( ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) );
							break;
					}

					continue;
				}

				Overrides[property] = entry["Value"];
			}
		}

		public string TypeOf( JsonObject component )
		{
			var type = Str( component["__type"] ) ?? string.Empty;
			var dot = type.LastIndexOf( '.' );

			return dot < 0 ? type : type[(dot + 1)..];
		}

		public JsonObject Find( string type )
		{
			foreach ( var component in Components )
			{
				if ( TypeOf( component ) == type )
					return component;
			}

			return null;
		}

		public JsonObject FindEntity()
		{
			JsonObject unregistered = null;

			foreach ( var component in Components )
			{
				if ( component["EntityIndex"] is not { } index )
					continue;

				if ( Num( index, -1f ) >= 0f )
					return component;

				unregistered ??= component;
			}

			return unregistered;
		}

		public JsonObject PrefabRoot { get; private init; }

		public JsonNode Override( string property, bool inherit = true )
		{
			if ( Overrides.GetValueOrDefault( property ) is { } value )
				return value;

			if ( !inherit || PrefabRoot?["Components"] is not JsonArray components )
				return null;

			foreach ( var component in components )
			{
				if ( component?[property] is { } fallback )
					return fallback;
			}

			return null;
		}
	}

	private static string Str( JsonNode node )
	{
		if ( node is not JsonValue value )
			return null;

		if ( value.TryGetValue<string>( out var text ) )
			return text;

		return value.ToJsonString().Trim( '"' );
	}

	private static float Num( JsonNode node, float fallback = 0f )
	{
		if ( node is not JsonValue value )
			return fallback;

		if ( value.TryGetValue<float>( out var single ) )
			return single;

		if ( value.TryGetValue<double>( out var number ) )
			return (float)number;

		if ( value.TryGetValue<int>( out var integer ) )
			return integer;

		if ( value.TryGetValue<long>( out var big ) )
			return big;

		if ( value.TryGetValue<bool>( out var flag ) )
			return flag ? 1f : 0f;

		return float.TryParse( Str( node ), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed ) ? parsed : fallback;
	}

	private static int Int( JsonNode node, int fallback = 0 ) => node is null ? fallback : (int)Num( node, fallback );

	private static bool Bool( JsonNode node )
	{
		if ( node is JsonValue value && value.TryGetValue<bool>( out var flag ) )
			return flag;

		return Str( node ) is "true" or "True" || Num( node ) != 0f;
	}

	private static Vector3 Vec( JsonNode node )
	{
		if ( node is JsonValue value )
		{
			if ( value.TryGetValue<Vector3>( out var vector ) )
				return vector;

			if ( value.TryGetValue<string>( out var text ) )
				return Vector3.Parse( text );
		}

		return node is null ? Vector3.Zero : Json.FromNode<Vector3>( node );
	}

	private static Rotation Rot( JsonNode node )
	{
		if ( node is JsonValue value )
		{
			if ( value.TryGetValue<Rotation>( out var rotation ) )
				return rotation;

			if ( value.TryGetValue<string>( out var text ) )
			{
				var parts = text.Split( ',' );

				if ( parts.Length == 4 )
					return new Rotation( Float( parts[0] ), Float( parts[1] ), Float( parts[2] ), Float( parts[3] ) );
			}
		}

		return node is null ? Rotation.Identity : Json.FromNode<Rotation>( node );
	}

	private static Color Col( JsonNode node )
	{
		if ( node is JsonValue value )
		{
			if ( value.TryGetValue<Color>( out var color ) )
				return color;

			if ( value.TryGetValue<string>( out var text ) )
			{
				var parts = text.Split( ',' );

				if ( parts.Length >= 3 )
					return new Color( Float( parts[0] ), Float( parts[1] ), Float( parts[2] ), parts.Length > 3 ? Float( parts[3] ) : 1f );
			}
		}

		return node is null ? Color.White : Json.FromNode<Color>( node );
	}

	private static float Float( string text ) => float.Parse( text, NumberStyles.Float, CultureInfo.InvariantCulture );

	private static IEnumerable<string> ComponentRefs( JsonNode node )
	{
		switch ( node )
		{
			case JsonArray array:
				foreach ( var item in array )
				{
					foreach ( var id in ComponentRefs( item ) )
						yield return id;
				}
				break;
			case JsonObject json:
				if ( Str( json["component_id"] ) is { } component )
					yield return component;

				foreach ( var (key, item) in json )
				{
					if ( key == "component_id" )
						continue;

					foreach ( var id in ComponentRefs( item ) )
						yield return id;
				}
				break;
		}
	}

	private static IEnumerable<string> Strings( JsonNode node )
	{
		switch ( node )
		{
			case JsonValue value when value.TryGetValue<string>( out var text ):
				yield return text;
				break;
			case JsonArray array:
				foreach ( var item in array )
				{
					foreach ( var text in Strings( item ) )
						yield return text;
				}
				break;
			case JsonObject json:
				foreach ( var (_, item) in json )
				{
					foreach ( var text in Strings( item ) )
						yield return text;
				}
				break;
		}
	}

	private static string MountFile( JsonNode node, string extension )
	{
		foreach ( var text in Strings( node ) )
		{
			var end = text.IndexOf( extension, StringComparison.OrdinalIgnoreCase );

			if ( end < 0 || !text.StartsWith( "mount://", StringComparison.Ordinal ) )
				continue;

			var path = text[..(end + extension.Length)];
			var first = path.IndexOf( '/', "mount://".Length );
			var second = first < 0 ? -1 : path.IndexOf( '/', first + 1 );

			return second < 0 ? null : path[(second + 1)..];
		}

		return null;
	}
}
