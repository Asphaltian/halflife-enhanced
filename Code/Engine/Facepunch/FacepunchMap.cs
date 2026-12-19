using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Sandbox.Mounting;

namespace GoldSrc.Facepunch;

public sealed partial class FacepunchMap
{
	public readonly record struct Shape( string Name, Vector3 Offset );

	public sealed record LightProbe( Transform Transform, Vector3Int GridSize, BBox Bounds, int Priority, bool Fullbright, byte[] Samples );

	public sealed class SubModel
	{
		public Vector3 Mins { get; set; }
		public Vector3 Maxs { get; set; }
		public Vector3 Origin { get; set; }
		public Vector3 Offset { get; set; }
		public string RenderModel { get; set; }
		public List<Shape> Physics { get; } = [];
		public BBox? Box { get; set; }
		public Rotation BoxRotation { get; set; } = Rotation.Identity;
		public bool HasBounds { get; set; }
	}

	private const string BrushPrefix = "goldsrcmap/";

	private const int MaxMaps = 2;

	private static List<FacepunchMap> _maps = [];

	public string Name { get; private init; }
	public string ScenePath { get; private init; }
	public byte[] Bsp { get; private set; }
	public bool HasHulls { get; private set; }
	public List<SubModel> SubModels { get; } = [];
	public List<JsonObject> RenderObjects { get; } = [];
	public List<Shape> WaterPhysics { get; } = [];
	public List<LightProbe> LightProbes { get; } = [];

	private readonly List<SceneObject> _objects = [];
	private readonly Dictionary<string, SceneObject> _byComponent = new( StringComparer.Ordinal );
	private readonly HashSet<string> _targetNames = new( StringComparer.Ordinal );
	private readonly Dictionary<string, JsonObject> _prefabs = new( StringComparer.Ordinal );

	public static void Clear() => _maps.Clear();

	public static FacepunchMap Find( string name ) => _maps.Find( x => x.Name.Equals( name, StringComparison.OrdinalIgnoreCase ) );

	public static string FindScene( string name ) => Server.FindMountPath( name, ".scene" ) is { } path ? $"{path}.scene/world.scene" : null;

	public static async Task<FacepunchMap> LoadAsync( string name )
	{
		if ( Find( name ) is { } cached )
		{
			_maps.Remove( cached );
			_maps.Add( cached );
			return cached;
		}

		if ( FindScene( name ) is not { } path || MountUtility.FindLoader( path ) is not { } loader )
			return null;

		if ( await loader.GetOrCreate() is not SceneFile scene )
			return null;

		var map = new FacepunchMap { Name = name, ScenePath = path };

		var prefabs = new HashSet<string>( StringComparer.Ordinal );

		foreach ( var node in scene.GameObjects )
			PrefabPaths( node, prefabs );

		foreach ( var prefab in prefabs )
		{
			if ( MountUtility.FindLoader( prefab ) is { } prefabLoader && await prefabLoader.GetOrCreate() is PrefabFile { RootObject: { } root } )
				map._prefabs[prefab] = root;
		}

		foreach ( var node in scene.GameObjects )
			map.Collect( node, null );

		map.Build();

		if ( _maps.Count == MaxMaps )
			_maps.RemoveAt( 0 );

		_maps.Add( map );
		return map;
	}

	private void Build()
	{
		SubModels.Add( new SubModel() );

		var map = Path.GetFileNameWithoutExtension( Name );
		var hulls = Server.ReadOverlayFile( $"maps/{map}.hull" );

		foreach ( var item in _objects )
		{
			AssignModel( item, hulls is null );
			AddRenderObject( item );

			if ( hulls is null )
				AddLightProbe( item );
		}

		if ( hulls is not null )
		{
			const int modelsLength = sizeof( int ) + ((int)GoldSrc.Bsp.LumpType.Models * sizeof( int ) * 2) + sizeof( int );

			Bsp = Inflate( hulls );
			HasHulls = true;
			Model( (BitConverter.ToInt32( Bsp, modelsLength ) / GoldSrc.Bsp.Model.Size) - 1 );
			BuildGeometry();

			RenderObjects.Clear();
			_objects.Clear();
			_byComponent.Clear();
			_targetNames.Clear();
			_prefabs.Clear();
			return;
		}

		foreach ( var model in SubModels )
		{
			if ( !model.HasBounds )
			{
				model.Mins = model.Origin;
				model.Maxs = model.Origin;
			}
		}

		Bsp = WriteBsp( EntityText( BuildEntities() ) );
	}

	private static byte[] Inflate( byte[] data )
	{
		using var source = new DeflateStream( new MemoryStream( data ), CompressionMode.Decompress );
		using var target = new MemoryStream();

		source.CopyTo( target );
		return target.ToArray();
	}

	private static string EntityText( List<List<KeyValuePair<string, string>>> entities )
	{
		var text = new StringBuilder();

		foreach ( var entity in entities )
		{
			text.Append( "{\n" );

			foreach ( var (key, value) in entity )
				text.Append( '"' ).Append( key ).Append( "\" \"" ).Append( value.Replace( '"', '\'' ) ).Append( "\"\n" );

			text.Append( "}\n" );
		}

		return text.ToString();
	}

	private static void PrefabPaths( JsonObject json, HashSet<string> paths )
	{
		if ( Str( json["__Prefab"] ) is { Length: > 0 } prefab )
			paths.Add( prefab );

		if ( json["Children"] is not JsonArray children )
			return;

		foreach ( var child in children )
		{
			if ( child is JsonObject childObject )
				PrefabPaths( childObject, paths );
		}
	}

	private void Collect( JsonObject json, SceneObject parent )
	{
		var item = SceneObject.Read( json, parent, _prefabs );
		_objects.Add( item );

		foreach ( var component in item.Components )
		{
			if ( Str( component["__guid"] ) is { } guid )
				_byComponent[guid] = item;
		}

		if ( item.TargetName is { Length: > 0 } name )
			_targetNames.Add( name );

		if ( json["Children"] is JsonArray children )
		{
			foreach ( var child in children )
			{
				if ( child is JsonObject childObject )
					Collect( childObject, item );
			}
		}
	}

	private void AddLightProbe( SceneObject item )
	{
		if ( item.Find( "LightStyleProbes" ) is not { } probes || Str( probes["Samples"] ) is not { } samples )
			return;

		var grid = Vec( probes["GridSize"] );
		var bounds = probes["Bounds"];

		LightProbes.Add( new LightProbe(
			new Transform( item.Position, item.WorldRotation ),
			new Vector3Int( (int)grid.x, (int)grid.y, (int)grid.z ),
			new BBox( Vec( bounds?["Mins"] ), Vec( bounds?["Maxs"] ) ),
			Int( probes["Priority"] ),
			Bool( probes["Fullbright"] ),
			Convert.FromBase64String( samples ) ) );
	}

	private void AddRenderObject( SceneObject item )
	{
		var components = new JsonArray();

		foreach ( var component in item.Components )
		{
			var type = item.TypeOf( component );

			if ( type is "AggregateRenderer" or "SkyBox2D" or "EnvmapProbe" || (type == "ModelRenderer" && item.ClassName == "worldspawn") )
				components.Add( component.DeepClone() );
		}

		if ( components.Count == 0 )
			return;

		RenderObjects.Add( new JsonObject
		{
			["__guid"] = Guid.NewGuid().ToString(),
			["Name"] = item.Name,
			["Position"] = $"{Format( item.Position.x )},{Format( item.Position.y )},{Format( item.Position.z )}",
			["Rotation"] = $"{Format( item.WorldRotation.x )},{Format( item.WorldRotation.y )},{Format( item.WorldRotation.z )},{Format( item.WorldRotation.w )}",
			["Enabled"] = true,
			["Components"] = components
		} );
	}

	private static int BrushIndex( string name, out string suffix )
	{
		suffix = null;

		if ( name is null || !name.StartsWith( BrushPrefix, StringComparison.Ordinal ) )
			return -1;

		var star = name.LastIndexOf( '*' );

		if ( star < 0 )
		{
			suffix = name[(name.IndexOf( "world.scene", StringComparison.Ordinal ) + "world.scene".Length)..];
			return 0;
		}

		var end = star + 1;

		while ( end < name.Length && char.IsAsciiDigit( name[end] ) )
			end++;

		suffix = name[end..];
		return int.TryParse( name.AsSpan( star + 1, end - star - 1 ), out var index ) ? index : -1;
	}

	private SubModel Model( int index )
	{
		while ( SubModels.Count <= index )
			SubModels.Add( new SubModel() );

		return SubModels[index];
	}

	private void AssignModel( SceneObject item, bool volumes )
	{
		foreach ( var component in item.Components )
		{
			var type = item.TypeOf( component );

			if ( type is "ModelRenderer" && BrushIndex( Str( component["Model"] ), out _ ) is var renderIndex and > 0 )
			{
				var model = Model( renderIndex );
				model.RenderModel = Str( component["Model"] );
				item.ModelIndex = renderIndex;
			}

			if ( type is "PhysicsCollider" && Str( component["Physics"] ) is { } physics && BrushIndex( physics, out var suffix ) is var physicsIndex and >= 0 )
			{
				if ( suffix.StartsWith( "_water", StringComparison.Ordinal ) )
				{
					if ( physicsIndex == 0 )
						WaterPhysics.Add( new Shape( physics, item.Parent is null ? item.Position : item.LocalPosition ) );
					else
						Model( physicsIndex ).Physics.Add( new Shape( physics, item.Parent is null ? Vector3.Zero : item.LocalPosition ) );

					continue;
				}

				if ( physicsIndex == 0 )
				{
					if ( item.ClassName == "worldspawn" )
						Model( 0 ).Physics.Add( new Shape( physics, item.Position ) );

					continue;
				}

				Model( physicsIndex ).Physics.Add( new Shape( physics, Vector3.Zero ) );
				item.ModelIndex = physicsIndex;
			}
		}

		if ( volumes && item.ModelIndex <= 0 && VolumeBox( item ) is { } box )
		{
			item.ModelIndex = SubModels.Count;

			var model = Model( item.ModelIndex );
			model.Box = box;
			model.BoxRotation = item.ClassName == "func_ladder" ? item.WorldRotation : Rotation.Identity;
		}

		if ( item.ModelIndex <= 0 )
			return;

		var sub = Model( item.ModelIndex );
		var rotating = IsRotating( item.ClassName );
		var position = item.ClassName == "func_pushable" ? item.Position - Vector3.Up : item.Position;

		sub.Offset = rotating ? Vector3.Zero : position;
		item.ModelOrigin = rotating ? position : Vector3.Zero;
		sub.Origin = Vector3.Zero;

		if ( !volumes )
			return;

		var bounds = LocalBounds( sub );

		if ( bounds is { } local )
		{
			sub.Mins = local.Mins + sub.Offset;
			sub.Maxs = local.Maxs + sub.Offset;
			sub.HasBounds = true;
		}
	}

	private static bool IsRotating( string className ) => className is "func_tank" or "func_tankrocket" or "func_tankmortar" or "func_tanklaser" or "func_door_rotating"
		or "func_rot_button" or "func_rotating" or "func_pendulum" or "func_platrot" or "momentary_rot_button" or "func_trackchange" or "func_trackautochange"
		or "func_vehicle" or "func_tracktrain" or "func_train";

	private static BBox? VolumeBox( SceneObject item )
	{
		switch ( item.ClassName )
		{
			case "func_ladder" or "func_tankcontrols" or "func_vehiclecontrols":
				BBox? bounds = null;

				foreach ( var component in item.Components )
				{
					if ( item.TypeOf( component ) != "BoxCollider" )
						continue;

					var box = BBox.FromPositionAndSize( Vec( component["Center"] ), Vec( component["Scale"] ) );
					bounds = bounds is { } current ? current.AddBBox( box ) : box;
				}

				return bounds;

			case "env_bubbles" when item.Find( "BubbleVolume" ) is { } bubbles:
				return BBox.FromPositionAndSize( Vector3.Zero, Vec( bubbles["Size"] ) );

			case "func_mortar_field" when item.Find( "MortarField" ) is { } field:
				return BBox.FromPositionAndSize( Vector3.Zero, Vec( field["Size"] ) );

			case "trigger_transition" when (item.Find( "TransitionVolume" )?["Bounds"]) is JsonObject transition:
				return new BBox( Vec( transition["Mins"] ), Vec( transition["Maxs"] ) );

			case "trigger_changelevel" or "trigger_endsection":
				return new BBox( -Vector3.One, Vector3.One );
		}

		return null;
	}

	private static BBox Shift( BBox box, Vector3 offset ) => new( box.Mins + offset, box.Maxs + offset );

	private static BBox? LocalBounds( SubModel model )
	{
		BBox? bounds = null;

		void Add( BBox box ) => bounds = bounds is { } current ? current.AddBBox( box ) : box;

		foreach ( var (name, offset) in model.Physics )
		{
			if ( PhysicsGroupDescription.Load( name ) is not { } physics )
				continue;

			foreach ( var part in physics.Parts )
			{
				foreach ( var mesh in part.Meshes )
					Add( Shift( mesh.Bounds.Transform( part.Transform ), offset ) );

				foreach ( var hull in part.Hulls )
					Add( Shift( hull.Bounds.Transform( part.Transform ), offset ) );
			}
		}

		if ( bounds is null && model.RenderModel is { } render && Sandbox.Model.Load( render ) is { IsError: false } renderModel )
			Add( renderModel.Bounds );

		if ( bounds is null && model.Box is { } box )
			Add( box.Transform( new Transform( Vector3.Zero, model.BoxRotation ) ) );

		return bounds;
	}

	private byte[] WriteBsp( string entities )
	{
		var lumps = new byte[(int)GoldSrc.Bsp.LumpType.Count][];

		for ( var i = 0; i < lumps.Length; i++ )
			lumps[i] = [];

		lumps[(int)GoldSrc.Bsp.LumpType.Entities] = [.. Encoding.Latin1.GetBytes( entities ), 0];
		lumps[(int)GoldSrc.Bsp.LumpType.Textures] = new byte[sizeof( int )];

		lumps[(int)GoldSrc.Bsp.LumpType.Planes] = Write( w =>
		{
			w.Write( 0f );
			w.Write( 0f );
			w.Write( 1f );
			w.Write( -1048576f );
			w.Write( (int)GoldSrc.Bsp.PlaneType.Z );
		} );

		lumps[(int)GoldSrc.Bsp.LumpType.Nodes] = Write( w =>
		{
			w.Write( 0 );
			w.Write( (short)-2 );
			w.Write( (short)-1 );

			for ( var i = 0; i < 6; i++ )
				w.Write( (short)0 );

			w.Write( (ushort)0 );
			w.Write( (ushort)0 );
		} );

		lumps[(int)GoldSrc.Bsp.LumpType.Leafs] = Write( w =>
		{
			foreach ( var contents in new[] { GoldSrc.Bsp.Contents.Solid, GoldSrc.Bsp.Contents.Empty } )
			{
				w.Write( (int)contents );
				w.Write( -1 );

				for ( var i = 0; i < 6; i++ )
					w.Write( (short)0 );

				w.Write( (ushort)0 );
				w.Write( (ushort)0 );
				w.Write( new byte[GoldSrc.Bsp.Leaf.NumAmbients] );
			}
		} );

		lumps[(int)GoldSrc.Bsp.LumpType.Models] = Write( w =>
		{
			foreach ( var model in SubModels )
			{
				WriteVector( w, model.Mins );
				WriteVector( w, model.Maxs );
				WriteVector( w, model.Origin );

				w.Write( 0 );
				w.Write( -1 );
				w.Write( -1 );
				w.Write( -1 );
				w.Write( model == SubModels[0] ? 1 : 0 );
				w.Write( 0 );
				w.Write( 0 );
			}
		} );

		return JoinLumps( lumps );
	}

	private static byte[] Write( Action<BinaryWriter> write )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );

		write( writer );
		return stream.ToArray();
	}

	private static void WriteVector( BinaryWriter writer, Vector3 value )
	{
		writer.Write( value.x );
		writer.Write( value.y );
		writer.Write( value.z );
	}
}
