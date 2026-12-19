using System;
using GoldSrc.Bsp;

namespace GoldSrc;

public readonly record struct CollisionShape( string Name, Vector3 Offset );

public sealed class MeshCollision
{
	private const float PointProbe = 0.001f;
	private const string SkyTag = "sky";

	private static readonly Vector3[] Probes =
	[
		new Vector3( 0.267f, 0.534f, 0.802f ).Normal,
		new Vector3( -0.534f, 0.267f, -0.802f ).Normal,
		new Vector3( 0.802f, -0.534f, 0.267f ).Normal
	];

	public IReadOnlyList<CollisionShape> Shapes { get; init; } = [];
	public IReadOnlyList<CollisionShape> Water { get; init; } = [];
	public BBox? Box { get; init; }
	public Rotation BoxRotation { get; init; } = Rotation.Identity;
	public bool Enclosed { get; init; }

	private PhysicsWorld _front;
	private PhysicsWorld _back;
	private PhysicsWorld _water;
	private readonly Dictionary<PhysicsShape, Surface[]> _surfaces = [];
	private BBox _bounds;
	private bool _built;

	public void Dispose()
	{
		_front?.Delete();
		_back?.Delete();
		_water?.Delete();
		_front = null;
		_back = null;
		_water = null;
		_surfaces.Clear();
		_built = false;
	}

	public Contents PointContents( Vector3 point )
	{
		Build();

		if ( InsideHull( _front, point ) )
			return Contents.Solid;

		var side = MeshSide( point, out var sky );

		if ( side ?? Enclosed )
			return sky ? Contents.Sky : Contents.Solid;

		return InsideHull( _water, point ) ? Contents.Water : Contents.Empty;
	}

	public bool IsSolid( Vector3 point )
	{
		Build();

		return InsideHull( _front, point ) || (MeshSide( point, out _ ) ?? Enclosed);
	}

	public bool IsBoxSolid( Vector3 point, Vector3 mins, Vector3 maxs )
	{
		if ( IsSolid( point ) )
			return true;

		return _front is { } world && world.Trace.Box( new BBox( mins, maxs ), point, point + new Vector3( 0f, 0f, PointProbe ) ).Run().StartedSolid;
	}

	public PhysicsTraceResult Sweep( Vector3 start, Vector3 end, Vector3 mins, Vector3 maxs )
	{
		Build();

		if ( _front is not { } world )
			return default;

		return mins == Vector3.Zero && maxs == Vector3.Zero
			? world.Trace.Ray( start, end ).Run()
			: world.Trace.Box( new BBox( mins, maxs ), start, end ).Run();
	}

	public PhysicsTraceResult RayBothSides( Vector3 start, Vector3 end, out bool backFace )
	{
		Build();
		backFace = false;

		if ( _front is not { } world )
			return default;

		var front = world.Trace.Ray( start, end ).Run();

		if ( _back is null )
			return front;

		var back = _back.Trace.Ray( start, end ).Run();

		if ( !back.Hit || (front.Hit && front.Distance <= back.Distance) )
			return front;

		backFace = true;
		return back;
	}

	public Surface SurfaceAt( in PhysicsTraceResult result )
	{
		if ( result.Shape is not null && _surfaces.TryGetValue( result.Shape, out var surfaces ) )
			return surfaces is not null && result.Triangle >= 0 && result.Triangle < surfaces.Length ? surfaces[result.Triangle] : null;

		return result.Surface;
	}

	private static bool InsideHull( PhysicsWorld world, Vector3 point )
	{
		return world is not null && world.Trace.Ray( point, point + new Vector3( 0f, 0f, PointProbe ) ).WithoutTags( "mesh" ).Run().StartedSolid;
	}

	private bool? MeshSide( Vector3 point, out bool sky )
	{
		sky = false;

		if ( _back is null )
			return null;

		var reach = Reach( point );
		var hits = 0;
		var behind = 0;
		var skies = 0;

		foreach ( var direction in Probes )
		{
			var end = point + (direction * reach);
			var front = _front.Trace.Ray( point, end ).Run();
			var back = _back.Trace.Ray( point, end ).Run();

			if ( !front.Hit && !back.Hit )
				continue;

			hits++;

			if ( !back.Hit || (front.Hit && front.Distance <= back.Distance) )
				continue;

			behind++;

			if ( SurfaceAt( back ) is { } surface && surface.Tags?.Contains( SkyTag, StringComparison.OrdinalIgnoreCase ) == true )
				skies++;
		}

		if ( hits == 0 )
			return null;

		var solid = behind * 2 > hits;
		sky = solid && skies * 2 > behind;
		return solid;
	}

	private float Reach( Vector3 point )
	{
		var far = Vector3.Zero;

		for ( var i = 0; i < 3; i++ )
			far[i] = MathF.Max( MathF.Abs( point[i] - _bounds.Mins[i] ), MathF.Abs( _bounds.Maxs[i] - point[i] ) );

		return far.Length + 1f;
	}

	private void Build()
	{
		if ( _built )
			return;

		_built = true;

		var bounds = (BBox?)null;
		void Grow( BBox box ) => bounds = bounds is { } current ? current.AddBBox( box ) : box;

		PhysicsBody front = null;
		PhysicsBody back = null;

		foreach ( var (name, offset) in Shapes )
		{
			if ( PhysicsGroupDescription.Load( name ) is not { } description )
				continue;

			foreach ( var part in description.Parts )
			{
				var transform = part.Transform.WithPosition( part.Transform.Position + offset );

				foreach ( var hull in part.Hulls )
				{
					front ??= Body( ref _front );
					front.AddShape( hull, transform, false );
					Grow( hull.Bounds.Transform( transform ) );
				}

				foreach ( var mesh in part.Meshes )
				{
					var vertices = mesh.GetVertices();

					for ( var i = 0; i < vertices.Length; i++ )
						vertices[i] = transform.PointToWorld( vertices[i] );

					var indices = mesh.GetIndices();
					var reversed = new int[indices.Length];

					for ( var i = 0; i + 2 < indices.Length; i += 3 )
					{
						reversed[i] = indices[i];
						reversed[i + 1] = indices[i + 2];
						reversed[i + 2] = indices[i + 1];
					}

					var surfaces = mesh.GetTriangleSurfaces();

					front ??= Body( ref _front );
					back ??= Body( ref _back );

					var frontShape = front.AddMeshShape( vertices.AsSpan(), indices.AsSpan() );
					frontShape.Tags.Add( "mesh" );
					_surfaces[frontShape] = surfaces;

					var backShape = back.AddMeshShape( vertices.AsSpan(), reversed.AsSpan() );
					backShape.Tags.Add( "mesh" );
					_surfaces[backShape] = surfaces;

					Grow( BBox.FromPoints( vertices ) );
				}
			}
		}

		if ( Box is { } box )
		{
			front ??= Body( ref _front );
			front.AddBoxShape( box, BoxRotation, false );
			Grow( box.Transform( new Transform( Vector3.Zero, BoxRotation ) ) );
		}

		PhysicsBody water = null;

		foreach ( var (name, offset) in Water )
		{
			if ( PhysicsGroupDescription.Load( name ) is not { } description )
				continue;

			foreach ( var part in description.Parts )
			{
				var transform = part.Transform.WithPosition( part.Transform.Position + offset );

				foreach ( var hull in part.Hulls )
				{
					water ??= Body( ref _water );
					water.AddShape( hull, transform, false );
				}
			}
		}

		_bounds = bounds ?? default;
	}

	private static PhysicsBody Body( ref PhysicsWorld world )
	{
		world ??= new PhysicsWorld();
		return new PhysicsBody( world ) { BodyType = PhysicsBodyType.Static };
	}
}
