using System;

namespace GoldSrc;

partial class Client
{
	private const float FacepunchDecalPlaneEpsilon = 0.1f;

	private static readonly Vector3[] TextureBaseAxis =
	[
		new( 0f, 0f, 1f ), new( 1f, 0f, 0f ), new( 0f, -1f, 0f ),
		new( 0f, 0f, -1f ), new( 1f, 0f, 0f ), new( 0f, -1f, 0f ),
		new( 1f, 0f, 0f ), new( 0f, 1f, 0f ), new( 0f, 0f, -1f ),
		new( -1f, 0f, 0f ), new( 0f, 1f, 0f ), new( 0f, 0f, -1f ),
		new( 0f, 1f, 0f ), new( 1f, 0f, 0f ), new( 0f, 0f, -1f ),
		new( 0f, -1f, 0f ), new( 1f, 0f, 0f ), new( 0f, 0f, -1f )
	];

	private static readonly Vector3[] DecalProbes =
	[
		Vector3.Forward, Vector3.Backward, Vector3.Left, Vector3.Right, Vector3.Up, Vector3.Down,
		new Vector3( 1f, 1f, 1f ).Normal, new Vector3( 1f, 1f, -1f ).Normal, new Vector3( 1f, -1f, 1f ).Normal, new Vector3( 1f, -1f, -1f ).Normal,
		new Vector3( -1f, 1f, 1f ).Normal, new Vector3( -1f, 1f, -1f ).Normal, new Vector3( -1f, -1f, 1f ).Normal, new Vector3( -1f, -1f, -1f ).Normal
	];

	private sealed class FacepunchDecal
	{
		public GameObject Object;
		public Sandbox.Decal Component;
		public int Texture;
		public DecalFlags Flags;
		public int EntityIndex;
		public Vector3 Origin;
		public Vector3 Normal;
		public float PlaneDist;
		public Vector3 S;
		public Vector3 T;
		public float AnchorS;
		public float AnchorT;
		public float Scale;
		public int Width;
		public float Alpha = 1f;
		public long Sequence;
	}

	private sealed record FacepunchFace( Vector3[] Points, Vector2[] Texcoords, Vector2[] Lightmaps, Vector3 Normal, float Dist, Vector3 Tangent, Vector3 S, Vector3 T, Material Material );

	private readonly record struct FacepunchWorldEntry( float Dist, FacepunchFace Face, Vector3 Offset );

	private readonly FacepunchDecal[] _facepunchDecals = new FacepunchDecal[MaxDecals];
	private readonly Dictionary<int, DecalDefinition> _facepunchDecalDefinitions = [];
	private readonly Dictionary<Sandbox.Model, FacepunchFace[]> _facepunchFaces = [];
	private readonly Dictionary<int, List<FacepunchDecal>> _facepunchEntityDecals = [];
	private List<(Sandbox.Model Model, Vector3 Offset)> _facepunchWorldModels;
	private FacepunchWorldEntry[] _facepunchWorldFaces;
	private long _facepunchDecalSequence;

	public bool FacepunchWorld => WorldFile.Faces.Length == 0;

	private void FacepunchDecalShoot( int textureIndex, int entityIndex, BrushModel brush, ClientEntity entity, Vector3 position, DecalFlags flags )
	{
		var local = position;

		if ( entityIndex != 0 && entity is not null )
		{
			local = position - entity.Origin;

			if ( entity.Angles.x != 0f || entity.Angles.y != 0f || entity.Angles.z != 0f )
			{
				MathLib.AngleVectors( entity.Angles, out var forward, out var right, out var up );

				local = new Vector3( Vector3.Dot( local, forward ), -Vector3.Dot( local, right ), Vector3.Dot( local, up ) );
			}
		}

		if ( !FacepunchDecalSurface( brush.Mesh, local, out var normal, out var planeDist ) )
			return;

		var offPlane = Vector3.Dot( local, normal ) - planeDist;
		var center = local - (normal * offPlane);

		Vector3 tangent, s, t;

		if ( FacepunchDecalFace( brush, entityIndex, center, normal, planeDist, out var face ) )
		{
			tangent = face.Tangent;
			s = face.S;
			t = face.T;
		}
		else
		{
			var best = 0;
			var bestDot = 0f;

			for ( var i = 0; i < 6; i++ )
			{
				var dot = Vector3.Dot( normal, TextureBaseAxis[i * 3] );

				if ( dot > bestDot )
				{
					bestDot = dot;
					best = i;
				}
			}

			tangent = TextureBaseAxis[(best * 3) + 1];
			s = tangent - (normal * Vector3.Dot( tangent, normal ));
			t = TextureBaseAxis[(best * 3) + 2] - (normal * Vector3.Dot( TextureBaseAxis[(best * 3) + 2], normal ));
		}

		var cosine = Vector3.Dot( tangent, normal );
		var length = s.Length / MathF.Sqrt( MathF.Max( 1f - (cosine * cosine), 0.000001f ) );

		if ( length == 0f || t.LengthSquared == 0f )
			return;

		var fullS = tangent * length;
		var (_, width, height) = DecalTexture( textureIndex );
		var w = (int)(width * length);
		var h = (int)(height * length);
		var texelS = Vector3.Dot( local, fullS );
		var texelT = Vector3.Dot( local, t );
		var anchorS = texelS - (w * 0.5f) + (width >> 1);
		var anchorT = texelT - (h * 0.5f) + (height >> 1);

		var count = 0;
		var lastDistance = 0xffff;
		FacepunchDecal intersect = null;

		foreach ( var existing in _facepunchDecals )
		{
			if ( existing is null || !existing.Object.IsValid() || existing.EntityIndex != entityIndex || (existing.Flags & (DecalFlags.Permanent | DecalFlags.UseAxis)) != 0 || existing.Width > (float)(width * 1.5) )
				continue;

			if ( Vector3.Dot( existing.Normal, normal ) < 1f - FacepunchDecalPlaneEpsilon || MathF.Abs( existing.PlaneDist - planeDist ) > FacepunchDecalPlaneEpsilon )
				continue;

			if ( (existing.S - s).LengthSquared > 0.0001f || (existing.T - t).LengthSquared > 0.0001f )
				continue;

			var dx = Math.Abs( (int)(anchorS - existing.AnchorS) );
			var dy = Math.Abs( (int)(anchorT - existing.AnchorT) );
			var distance = dx < dy ? (int)((dx * 0.5) + dy) : (int)(dx + (dy * 0.5));

			if ( distance * existing.Scale >= 8f )
				continue;

			count++;

			if ( intersect is null || distance <= lastDistance )
			{
				lastDistance = distance;
				intersect = existing;
			}
		}

		var decal = count > 3 ? intersect : null;
		var limit = DecalLimit >= MaxDecals || (flags & DecalFlags.UseAxis) == DecalFlags.UseAxis ? MaxDecals : (int)DecalLimit;

		if ( limit == 0 )
			return;

		if ( decal is null )
		{
			var tries = 0;

			do
			{
				_decalAllocIndex++;

				if ( _decalAllocIndex >= limit )
					_decalAllocIndex = 0;

				tries++;
				decal = _facepunchDecals[_decalAllocIndex] ??= new FacepunchDecal();
			}
			while ( (decal.Flags & (DecalFlags.Permanent | DecalFlags.UseAxis)) != 0 && tries < limit );
		}

		FacepunchDecalUnlink( decal );

		if ( FacepunchDecalDefinition( textureIndex, width, height ) is not { } definition )
			return;

		if ( !_facepunchEntityDecals.TryGetValue( entityIndex, out var entityDecals ) )
			_facepunchEntityDecals[entityIndex] = entityDecals = [];

		entityDecals.Add( decal );

		decal.Texture = textureIndex;
		decal.Flags = flags;
		decal.EntityIndex = entityIndex;
		decal.Normal = normal;
		decal.PlaneDist = planeDist;
		decal.S = s;
		decal.T = t;
		decal.AnchorS = anchorS;
		decal.AnchorT = anchorT;
		decal.Scale = 1f / length;
		decal.Width = width;
		decal.Sequence = ++_facepunchDecalSequence;

		var squared = length * length;

		decal.Origin = (fullS * ((texelS - (w * 0.5f) + (width * length * 0.5f)) / squared)) + (t * ((texelT - (h * 0.5f) + (height * length * 0.5f)) / squared)) + (normal * planeDist);

		var shiftS = (offPlane * Vector3.Dot( normal, fullS )) + (((width * length) - w) * 0.5f);
		var shiftT = ((height * length) - h) * 0.5f;
		var ss = Vector3.Dot( s, s );
		var st = Vector3.Dot( s, t );
		var tt = Vector3.Dot( t, t );
		var determinant = (ss * tt) - (st * st);

		if ( determinant > 0f )
			center += (s * (((shiftS * tt) - (shiftT * st)) / determinant)) + (t * (((shiftT * ss) - (shiftS * st)) / determinant));

		var sDir = s.Normal;
		var decalUp = -(t - (sDir * Vector3.Dot( t, sDir ))).Normal;
		var mirror = Vector3.Dot( Vector3.Cross( -normal, decalUp ), sDir ) < 0f;
		var size = new Vector2( length / s.Length, length / t.Length );

		if ( mirror != ((flags & DecalFlags.HFlip) == DecalFlags.HFlip) )
			size.x = -size.x;

		if ( (flags & DecalFlags.VFlip) == DecalFlags.VFlip )
			size.y = -size.y;

		decal.Alpha = 1f;
		decal.Object = new GameObject( false, "decal" )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad,
			NetworkMode = NetworkMode.Never
		};

		if ( entityIndex != 0 && entity.IsValid() )
			decal.Object.SetParent( entity.GameObject, false );

		decal.Object.LocalPosition = center;
		decal.Object.LocalRotation = Rotation.LookAt( -normal, decalUp );

		decal.Component = decal.Object.AddComponent<Sandbox.Decal>();
		decal.Component.Decals = [definition];
		decal.Component.Rotation = 0f;
		decal.Component.Size = size;
		decal.Component.Depth = DecalDistance * 2f;

		if ( entityIndex != 0 && _decalStates.TryGetValue( entityIndex, out var state ) )
			FacepunchDecalState( decal, state.Visible, state.RenderMode, state.Blend );
		else
			decal.Object.Enabled = true;
	}

	private static bool FacepunchDecalSurface( MeshCollision mesh, Vector3 position, out Vector3 normal, out float planeDist )
	{
		normal = default;
		planeDist = 0f;

		if ( mesh is null )
			return false;

		var closest = float.MaxValue;

		foreach ( var direction in DecalProbes )
		{
			var result = mesh.Sweep( position - (direction * DecalDistance), position + (direction * DecalDistance), Vector3.Zero, Vector3.Zero );

			if ( !result.Hit || result.StartedSolid )
				continue;

			var plane = Vector3.Dot( result.Normal, result.HitPosition );
			var distance = MathF.Abs( Vector3.Dot( result.Normal, position ) - plane );

			if ( distance >= DecalDistance || distance >= closest )
				continue;

			closest = distance;
			normal = result.Normal;
			planeDist = plane;
		}

		return closest < float.MaxValue;
	}

	private bool FacepunchDecalFace( BrushModel brush, int entityIndex, Vector3 point, Vector3 normal, float planeDist, out FacepunchFace face )
	{
		face = null;
		var closest = float.MaxValue;
		var offset = Vector3.Zero;

		if ( entityIndex != 0 )
		{
			if ( brush.RenderModel is { } model )
				FacepunchFindFace( model, brush.RenderOffset, point, normal, planeDist, ref face, ref offset, ref closest );

			return closest < float.MaxValue;
		}

		return FacepunchWorldFace( point, normal, planeDist, out face, out _ );
	}

	private bool FacepunchWorldFace( Vector3 point, Vector3 normal, float planeDist, out FacepunchFace face, out Vector3 offset )
	{
		face = null;
		offset = Vector3.Zero;

		var faces = FacepunchWorldFaces();
		var closest = float.MaxValue;
		var low = 0;
		var high = faces.Length;

		while ( low < high )
		{
			var middle = (low + high) / 2;

			if ( faces[middle].Dist < planeDist - FacepunchDecalPlaneEpsilon )
				low = middle + 1;
			else
				high = middle;
		}

		for ( ; low < faces.Length && faces[low].Dist <= planeDist + FacepunchDecalPlaneEpsilon && closest > 0f; low++ )
		{
			ref readonly var entry = ref faces[low];

			if ( Vector3.Dot( entry.Face.Normal, normal ) < 0.999f )
				continue;

			var distance = FacepunchFaceDistance( entry.Face, point - entry.Offset );

			if ( distance >= closest )
				continue;

			closest = distance;
			face = entry.Face;
			offset = entry.Offset;
		}

		return closest < float.MaxValue;
	}

	private FacepunchWorldEntry[] FacepunchWorldFaces()
	{
		if ( _facepunchWorldFaces is not null )
			return _facepunchWorldFaces;

		var entries = new List<FacepunchWorldEntry>();

		foreach ( var (model, offset) in FacepunchWorldModels() )
		{
			foreach ( var face in FacepunchFaces( model ) )
				entries.Add( new FacepunchWorldEntry( face.Dist + Vector3.Dot( face.Normal, offset ), face, offset ) );
		}

		return _facepunchWorldFaces = [.. entries.OrderBy( x => x.Dist )];
	}

	private List<(Sandbox.Model Model, Vector3 Offset)> FacepunchWorldModels()
	{
		if ( _facepunchWorldModels is not null )
			return _facepunchWorldModels;

		_facepunchWorldModels = [];

		foreach ( var gameObject in _facepunchWorld )
		{
			if ( !gameObject.IsValid() )
				continue;

			foreach ( var renderer in gameObject.GetComponentsInChildren<ModelRenderer>( true, true ) )
			{
				if ( renderer.Model is { } model )
					_facepunchWorldModels.Add( (model, renderer.WorldPosition) );
			}

			foreach ( var renderer in gameObject.GetComponentsInChildren<AggregateRenderer>( true, true ) )
			{
				if ( renderer.Model is { } model )
					_facepunchWorldModels.Add( (model, renderer.WorldPosition) );
			}
		}

		return _facepunchWorldModels;
	}

	private void FacepunchFindFace( Sandbox.Model model, Vector3 offset, Vector3 point, Vector3 normal, float planeDist, ref FacepunchFace best, ref Vector3 bestOffset, ref float closest )
	{
		var local = point - offset;
		var dist = planeDist - Vector3.Dot( normal, offset );

		foreach ( var face in FacepunchFaces( model ) )
		{
			if ( Vector3.Dot( face.Normal, normal ) < 0.999f || MathF.Abs( face.Dist - dist ) > FacepunchDecalPlaneEpsilon )
				continue;

			var distance = FacepunchFaceDistance( face, local );

			if ( distance >= closest )
				continue;

			closest = distance;
			best = face;
			bestOffset = offset;
		}
	}

	private FacepunchFace[] FacepunchFaces( Sandbox.Model model )
	{
		if ( _facepunchFaces.TryGetValue( model, out var faces ) )
			return faces;

		var list = new List<FacepunchFace>();
		var material = model.Materials.Length == 1 ? model.Materials[0] : null;

		if ( !model.IsError && model.GetVertices() is { Length: > 0 } vertices )
		{
			var start = 0;

			while ( start < vertices.Length )
			{
				var first = vertices[start];
				var normal = first.Normal.Normal;
				var tangent = new Vector3( first.Tangent.x, first.Tangent.y, first.Tangent.z ).Normal;
				var s = Vector3.Zero;
				var t = Vector3.Zero;
				var mapped = false;
				var end = start + 1;

				for ( ; end < vertices.Length; end++ )
				{
					var vertex = vertices[end];
					var delta = vertex.Position - first.Position;

					if ( Vector3.Dot( vertex.Normal.Normal, normal ) < 0.9999f || Vector3.Dot( new Vector3( vertex.Tangent.x, vertex.Tangent.y, vertex.Tangent.z ).Normal, tangent ) < 0.9999f || MathF.Abs( Vector3.Dot( normal, delta ) ) > 0.01f )
						break;

					if ( mapped )
					{
						if ( MathF.Abs( first.TexCoord1.x + (Vector3.Dot( s, delta ) / FacepunchLightmapScale) - vertex.TexCoord1.x ) > 0.00001f || MathF.Abs( first.TexCoord1.y + (Vector3.Dot( t, delta ) / FacepunchLightmapScale) - vertex.TexCoord1.y ) > 0.00001f )
							break;
					}
					else if ( end - start >= 2 )
					{
						mapped = FacepunchGradients( first, vertices[start + 1], vertex, out s, out t );
					}
				}

				if ( mapped )
				{
					var points = new Vector3[end - start];
					var texcoords = new Vector2[points.Length];
					var lightmaps = new Vector2[points.Length];

					for ( var i = 0; i < points.Length; i++ )
					{
						var vertex = vertices[start + i];

						points[i] = vertex.Position;
						texcoords[i] = new Vector2( vertex.TexCoord0.x, vertex.TexCoord0.y );
						lightmaps[i] = new Vector2( vertex.TexCoord1.x, vertex.TexCoord1.y );
					}

					list.Add( new FacepunchFace( points, texcoords, lightmaps, normal, Vector3.Dot( normal, first.Position ), tangent, s, t, material ) );
				}

				start = end;
			}
		}

		return _facepunchFaces[model] = [.. list];
	}

	private static bool FacepunchGradients( in Vertex a, in Vertex b, in Vertex c, out Vector3 s, out Vector3 t )
	{
		var edge1 = b.Position - a.Position;
		var edge2 = c.Position - a.Position;
		var d11 = Vector3.Dot( edge1, edge1 );
		var d12 = Vector3.Dot( edge1, edge2 );
		var d22 = Vector3.Dot( edge2, edge2 );
		var determinant = (d11 * d22) - (d12 * d12);

		s = default;
		t = default;

		if ( determinant <= 0.01f )
			return false;

		s = FacepunchGradient( edge1, edge2, d11, d12, d22, determinant, b.TexCoord1.x - a.TexCoord1.x, c.TexCoord1.x - a.TexCoord1.x ) * FacepunchLightmapScale;
		t = FacepunchGradient( edge1, edge2, d11, d12, d22, determinant, b.TexCoord1.y - a.TexCoord1.y, c.TexCoord1.y - a.TexCoord1.y ) * FacepunchLightmapScale;

		return s.LengthSquared >= 0.000001f && t.LengthSquared >= 0.000001f;
	}

	private static Vector3 FacepunchGradient( Vector3 edge1, Vector3 edge2, float d11, float d12, float d22, float determinant, float delta1, float delta2 )
	{
		return ((edge1 * ((delta1 * d22) - (delta2 * d12))) + (edge2 * ((delta2 * d11) - (delta1 * d12)))) / determinant;
	}

	private static float FacepunchFaceDistance( FacepunchFace face, Vector3 point )
	{
		var points = face.Points;
		var inside = true;
		var sign = 0f;

		for ( var i = 0; i < points.Length; i++ )
		{
			var a = points[i];
			var b = points[(i + 1) % points.Length];
			var side = Vector3.Dot( Vector3.Cross( b - a, point - a ), face.Normal );

			if ( MathF.Abs( side ) < 0.0001f )
				continue;

			if ( sign == 0f )
				sign = MathF.Sign( side );
			else if ( MathF.Sign( side ) != sign )
				inside = false;
		}

		if ( inside )
			return 0f;

		var distance = float.MaxValue;

		for ( var i = 0; i < points.Length; i++ )
			distance = MathF.Min( distance, FacepunchSegmentDistance( point, points[i], points[(i + 1) % points.Length] ) );

		return distance;
	}

	private static float FacepunchSegmentDistance( Vector3 point, Vector3 a, Vector3 b )
	{
		var segment = b - a;
		var fraction = Math.Clamp( Vector3.Dot( point - a, segment ) / Vector3.Dot( segment, segment ), 0f, 1f );

		return (a + (segment * fraction) - point).Length;
	}

	private DecalDefinition FacepunchDecalDefinition( int textureIndex, int width, int height )
	{
		if ( _facepunchDecalDefinitions.TryGetValue( textureIndex, out var definition ) )
			return definition;

		var texture = textureIndex < 0 ? CustomDecalTexture( ~textureIndex ) : DecalWad.LoadTexture( textureIndex );

		if ( texture is null || !texture.IsValid || texture.IsError )
			return null;

		return _facepunchDecalDefinitions[textureIndex] = new DecalDefinition { ColorTexture = texture, Width = width, Height = height };
	}

	private void FacepunchDecalUnlink( FacepunchDecal decal )
	{
		if ( _facepunchEntityDecals.TryGetValue( decal.EntityIndex, out var entityDecals ) )
			entityDecals.Remove( decal );

		if ( decal.Object.IsValid() )
			decal.Object.Destroy();

		decal.Object = null;
		decal.Component = null;
	}

	private void FacepunchDecalRemoveAll( int texture )
	{
		foreach ( var decal in _facepunchDecals )
		{
			if ( decal is null || decal.Texture != texture )
				continue;

			FacepunchDecalUnlink( decal );

			decal.Texture = 0;
			decal.Flags = default;
			decal.EntityIndex = 0;
		}

		_facepunchDecalDefinitions.Remove( texture );
	}

	private void ClearFacepunchDecals()
	{
		foreach ( var decal in _facepunchDecals )
		{
			if ( decal is not null )
				FacepunchDecalUnlink( decal );
		}

		Array.Clear( _facepunchDecals );
		_facepunchDecalDefinitions.Clear();
		_facepunchFaces.Clear();
		_facepunchEntityDecals.Clear();
		_facepunchWorldModels = null;
		_facepunchWorldFaces = null;
		_facepunchDecalSequence = 0;
	}

	private void FacepunchDecalStates( int entityIndex, bool visible, RenderMode renderMode, float blend )
	{
		if ( !_facepunchEntityDecals.TryGetValue( entityIndex, out var decals ) )
			return;

		foreach ( var decal in decals )
		{
			if ( decal.Object.IsValid() )
				FacepunchDecalState( decal, visible, renderMode, blend );
		}
	}

	private static void FacepunchDecalState( FacepunchDecal decal, bool visible, RenderMode renderMode, float blend )
	{
		var enabled = visible && renderMode != RenderMode.TransColor;

		if ( decal.Object.Enabled != enabled )
			decal.Object.Enabled = enabled;

		var alpha = renderMode == RenderMode.Normal ? 1f : blend;

		if ( decal.Alpha == alpha )
			return;

		decal.Alpha = alpha;
		decal.Component.ColorTint = Color.White.WithAlpha( alpha );
	}

	private List<DecalEntry> FacepunchDecalListCreate()
	{
		var list = new List<DecalEntry>();

		foreach ( var decal in _facepunchDecals )
		{
			if ( decal is null || !decal.Object.IsValid() || (decal.Flags & (DecalFlags.Custom | DecalFlags.UseAxis)) != 0 )
				continue;

			var depth = 0;

			foreach ( var other in _facepunchEntityDecals[decal.EntityIndex] )
			{
				if ( other.Sequence < decal.Sequence && MathF.Abs( other.PlaneDist - decal.PlaneDist ) <= FacepunchDecalPlaneEpsilon && Vector3.Dot( other.Normal, decal.Normal ) >= 1f - FacepunchDecalPlaneEpsilon && other.Object.IsValid() )
					depth++;
			}

			var position = decal.Origin;
			var entityIndex = 0;

			if ( decal.EntityIndex != 0 && GetEntity( decal.EntityIndex ) is { ModelIndex: not 0 } entity && GetBrushModel( entity.ModelIndex ) is { } model )
			{
				if ( entity.Angles.x != 0f || entity.Angles.y != 0f || entity.Angles.z != 0f )
				{
					MathLib.AngleVectorsTranspose( entity.Angles, out var forward, out var right, out var up );

					position = new Vector3( Vector3.Dot( position, forward ), Vector3.Dot( position, right ), Vector3.Dot( position, up ) );
				}

				if ( model.SubModel != 0 )
					position += model.Hulls[0].ClipMins + entity.Origin;

				entityIndex = decal.EntityIndex;
			}

			var name = DecalTexture( decal.Texture ).Name;

			if ( !list.Exists( x => x.EntityIndex == entityIndex && MathLib.Length( position - x.Position ) < 2f && x.Name == name ) )
				list.Add( new DecalEntry( name, (short)entityIndex, (byte)depth, (byte)decal.Flags, position ) );
		}

		return [.. list.OrderByDescending( x => x.Depth )];
	}
}
