using System;
using System.IO;
using System.Text.Json.Nodes;
using System.Text;
using GoldSrc.Bsp;
using BspEntity = GoldSrcMount.Bsp.Entity;

namespace GoldSrc.Facepunch;

partial class FacepunchMap
{
	private const ushort KeyedFace = 0x8000;
	private const uint KeyBasis = 2166136261;
	private const uint KeyPrime = 16777619;
	private const float KeyScale = 8f;
	private const float KeyOffset = 0.37f;
	private const float KeyNudge = 0.004f;
	private const int LuxelSize = 16;
	private const int VertexSize = 12;
	private const byte NoStyle = 255;
	private const int FaceFirstEdgeOffset = 4;
	private const int FaceNumEdgesOffset = 8;

	private static readonly Vector3[] KeyNudges =
	[
		Vector3.Zero,
		.. from x in NudgeSigns from y in NudgeSigns from z in NudgeSigns where x != 0 || y != 0 || z != 0 select new Vector3( x, y, z ) * KeyNudge
	];

	private static IEnumerable<int> NudgeSigns => [-1, 1, 0];

	private readonly record struct FaceKey( int Texture, uint Key, int Count );

	private readonly record struct DrawnFace( Vector3[] Vertices, Vector2 Lightmap, int Page );

	private readonly Dictionary<int, Texture> _textures = [];
	private readonly List<Texture[]> _lightmapPages = [];

	public int MissingFaces { get; private set; }

	private void BuildGeometry()
	{
		var lumps = ReadLumps( Bsp );
		var faces = lumps[(int)LumpType.Faces];
		var drawn = new DrawnFace?[faces.Length / Face.Size];
		var pending = PendingFaces( lumps );

		var centers = ModelCenters( lumps );

		for ( var i = 1; i < SubModels.Count; i++ )
		{
			if ( SubModels[i].RenderModel is { } name )
				ReadModel( Sandbox.Model.Load( name ), [[Vector3.Zero, centers[i]]], i, pending, drawn );
		}

		var placed = PlacedModels( lumps[(int)LumpType.Entities], centers );

		foreach ( var item in RenderObjects )
		{
			foreach ( var component in item["Components"] as JsonArray ?? [] )
			{
				if ( Str( component?["Model"] ) is not { } name )
					continue;

				var fragments = component["Fragments"] as JsonArray;

				ReadModel( Sandbox.Model.Load( name ), fragments is null ? [[Vector3.Zero]] : [.. fragments.Select( x => FragmentOrigins( Vec( x?["LocalTransform"]?["Position"] ), placed ) )], 0, pending, drawn );
			}
		}

		WriteGeometry( lumps, drawn );

		_lightmapPages.Clear();

		Bsp = JoinLumps( lumps );
	}

	private static Vector3[] ModelCenters( byte[][] lumps )
	{
		var models = lumps[(int)LumpType.Models];
		var centers = new Vector3[models.Length / GoldSrc.Bsp.Model.Size];

		for ( var i = 0; i < centers.Length; i++ )
		{
			var model = i * GoldSrc.Bsp.Model.Size;
			var mins = new Vector3( Single( models, model ), Single( models, model + 4 ), Single( models, model + 8 ) );
			var maxs = new Vector3( Single( models, model + 12 ), Single( models, model + 16 ), Single( models, model + 20 ) );

			centers[i] = (mins + maxs) * 0.5f;
		}

		return centers;
	}

	private static List<(Vector3 Origin, Vector3 Center)> PlacedModels( byte[] entities, Vector3[] centers )
	{
		var placed = new List<(Vector3, Vector3)>();

		foreach ( var entity in BspEntity.ParseEntities( Encoding.Latin1.GetString( entities ).TrimEnd( '\0' ) ) )
		{
			var model = entity.ValueForKey( "model" );

			if ( model.StartsWith( '*' ) && int.TryParse( model.AsSpan( 1 ), out var index ) && index < centers.Length && entity.VectorForKey( "origin" ) is var origin && origin != Vector3.Zero )
				placed.Add( (origin, centers[index]) );
		}

		return placed;
	}

	private static Vector3[] FragmentOrigins( Vector3 position, List<(Vector3 Origin, Vector3 Center)> placed )
	{
		return [position, .. placed.Where( x => (x.Origin + x.Center).Distance( position ) < KeyNudge ).Select( x => x.Center )];
	}

	private static Dictionary<FaceKey, List<(int Face, int Model)>> PendingFaces( byte[][] lumps )
	{
		var faces = lumps[(int)LumpType.Faces];
		var texInfos = lumps[(int)LumpType.TexInfo];
		var models = lumps[(int)LumpType.Models];
		var pending = new Dictionary<FaceKey, List<(int, int)>>();

		for ( var model = 0; model < models.Length / GoldSrc.Bsp.Model.Size; model++ )
		{
			var first = BitConverter.ToInt32( models, ((model + 1) * GoldSrc.Bsp.Model.Size) - 8 );
			var count = BitConverter.ToInt32( models, ((model + 1) * GoldSrc.Bsp.Model.Size) - 4 );

			for ( var face = first; face < first + count; face++ )
			{
				var data = faces.AsSpan( face * Face.Size, Face.Size );

				if ( (BitConverter.ToUInt16( data[2..] ) & KeyedFace) == 0 )
					continue;

				var texInfo = BitConverter.ToUInt16( data[10..] );
				var key = new FaceKey( BitConverter.ToInt32( texInfos, (texInfo * TexInfo.Size) + 32 ), BitConverter.ToUInt32( data[FaceFirstEdgeOffset..] ), BitConverter.ToUInt16( data[FaceNumEdgesOffset..] ) );

				if ( !pending.TryGetValue( key, out var list ) )
					pending[key] = list = [];

				list.Add( (face, model) );
			}
		}

		return pending;
	}

	private void ReadModel( Sandbox.Model model, Vector3[][] origins, int subModel, Dictionary<FaceKey, List<(int Face, int Model)>> pending, DrawnFace?[] drawn )
	{
		if ( model is null || model.IsError || model.GetVertices() is not { Length: > 0 } vertices )
			return;

		var start = 0;
		var draw = 0;

		foreach ( var mesh in model.MeshInfo.Meshes )
		{
			foreach ( var call in mesh.DrawCalls )
			{
				var count = mesh.DrawCalls.Length == 1 ? mesh.Vertices : call.Vertices;

				if ( TextureIndex( call.Material?.Name ) is var texture and >= 0 )
				{
					_textures.TryAdd( texture, call.Material.GetTexture( "Color" ) );

					ReadFaces( vertices.AsSpan( start, Math.Min( count, vertices.Length - start ) ), origins[Math.Min( draw, origins.Length - 1 )], texture, LightmapPage( call.Material ), subModel, pending, drawn );
				}

				start += count;
				draw++;
			}
		}
	}

	private void ReadFaces( ReadOnlySpan<Vertex> vertices, Vector3[] origins, int texture, int page, int subModel, Dictionary<FaceKey, List<(int Face, int Model)>> pending, DrawnFace?[] drawn )
	{
		var start = 0;

		while ( start < vertices.Length )
		{
			var normal = vertices[start].Normal;
			var length = 1;

			while ( start + length < vertices.Length && vertices[start + length].Normal == normal )
				length++;

			start += Math.Max( 1, ReadFace( vertices.Slice( start, length ), origins, texture, page, subModel, pending, drawn ) );
		}
	}

	private static int ReadFace( ReadOnlySpan<Vertex> vertices, Vector3[] origins, int texture, int page, int subModel, Dictionary<FaceKey, List<(int Face, int Model)>> pending, DrawnFace?[] drawn )
	{
		foreach ( var nudge in KeyNudges )
		{
			foreach ( var origin in origins )
			{
				var key = KeyBasis;

				for ( var i = 0; i < vertices.Length; i++ )
				{
					var position = vertices[i].Position + origin + nudge;

					key = AddKey( AddKey( AddKey( key, position.x ), position.y ), position.z );

					if ( i < 2 || !pending.TryGetValue( new FaceKey( texture, key, i + 1 ), out var faces ) )
						continue;

					var match = faces.FindIndex( x => x.Model == subModel );

					if ( match < 0 && subModel == 0 )
						match = 0;

					if ( match < 0 || faces.Count == 0 )
						continue;

					var polygon = new Vector3[i + 1];

					for ( var vertex = 0; vertex <= i; vertex++ )
						polygon[vertex] = vertices[vertex].Position + origin;

					drawn[faces[match].Face] = new DrawnFace( polygon, new Vector2( vertices[0].TexCoord1.x, vertices[0].TexCoord1.y ), page );
					faces.RemoveAt( match );

					return i + 1;
				}
			}
		}

		return 0;
	}

	private static uint AddKey( uint key, float value ) => (key ^ (uint)(int)Math.Floor( ((double)value * KeyScale) + KeyOffset )) * KeyPrime;

	private static int TextureIndex( string material )
	{
		var parts = material?.Split( '_' ) ?? [];
		var index = parts.Length > 3 && parts[^2] == "liquid" ? parts.Length - 3 : parts.Length - 4;

		return index > 0 && int.TryParse( parts[index], out var texture ) ? texture : -1;
	}

	private int LightmapPage( Material material )
	{
		if ( material.GetTexture( "LightmapR" ) is not { } red )
			return -1;

		var page = _lightmapPages.FindIndex( x => x[0] == red );

		if ( page >= 0 )
			return page;

		_lightmapPages.Add( [red, material.GetTexture( "LightmapG" ), material.GetTexture( "LightmapB" )] );

		return _lightmapPages.Count - 1;
	}

	private void WriteGeometry( byte[][] lumps, DrawnFace?[] drawn )
	{
		var faces = lumps[(int)LumpType.Faces];
		var texInfos = lumps[(int)LumpType.TexInfo];
		var firstVertex = lumps[(int)LumpType.Vertexes].Length / VertexSize;
		var vertices = new List<Vector3>();
		var edges = new List<(int From, int To)>();
		var firstEdge = lumps[(int)LumpType.Edges].Length / Edge.Size;
		var firstSurfEdge = lumps[(int)LumpType.SurfEdges].Length / sizeof( int );
		var indices = new Dictionary<Vector3, int>();
		var pages = _lightmapPages.Select( x => x.Select( LightmapPixels ).ToArray() ).ToArray();
		var lighting = lumps[(int)LumpType.Lighting];

		Array.Resize( ref lighting, Math.Max( lighting.Length, LightingLength( faces, texInfos, drawn ) ) );

		for ( var i = 0; i < drawn.Length; i++ )
		{
			var data = faces.AsSpan( i * Face.Size, Face.Size );
			var side = BitConverter.ToUInt16( data[2..] );

			if ( (side & KeyedFace) == 0 )
				continue;

			BitConverter.TryWriteBytes( data[2..], (ushort)(side & ~KeyedFace) );
			BitConverter.TryWriteBytes( data[FaceFirstEdgeOffset..], firstSurfEdge + edges.Count );

			if ( drawn[i] is not { } face )
			{
				MissingFaces++;
				BitConverter.TryWriteBytes( data[FaceNumEdgesOffset..], (ushort)0 );
				continue;
			}

			var first = -1;
			var previous = -1;

			foreach ( var position in face.Vertices )
			{
				if ( !indices.TryGetValue( position, out var index ) )
				{
					indices[position] = index = firstVertex + vertices.Count;
					vertices.Add( position );
				}

				if ( previous >= 0 )
					edges.Add( (previous, index) );
				else
					first = index;

				previous = index;
			}

			edges.Add( (previous, first) );
			CopyLighting( data, texInfos, face, pages, lighting );
		}

		lumps[(int)LumpType.Vertexes] = [.. lumps[(int)LumpType.Vertexes], .. Write( w => vertices.ForEach( x => WriteVector( w, x ) ) )];
		lumps[(int)LumpType.Lighting] = lighting;

		lumps[(int)LumpType.Edges] = [.. lumps[(int)LumpType.Edges], .. Write( w =>
		{
			foreach ( var (from, to) in edges )
			{
				w.Write( (ushort)from );
				w.Write( (ushort)to );
			}
		} )];

		lumps[(int)LumpType.SurfEdges] = [.. lumps[(int)LumpType.SurfEdges], .. Write( w =>
		{
			for ( var i = 0; i < edges.Count; i++ )
				w.Write( firstEdge + i );
		} )];
	}

	private static byte[] LightmapPixels( Texture texture )
	{
		var pixels = new byte[texture.Width * texture.Height * 4];

		texture.GetPixels( (0, 0, texture.Width, texture.Height), 0, 0, pixels.AsSpan(), ImageFormat.RGBA8888 );

		return pixels;
	}

	private static (Vector2 Texel, Vector2 Mins, int Width, int Height) FaceExtents( ReadOnlySpan<byte> face, byte[] texInfos, Vector3[] vertices )
	{
		var texInfo = BitConverter.ToUInt16( face[10..] ) * TexInfo.Size;
		var s = new Vector3( Single( texInfos, texInfo ), Single( texInfos, texInfo + 4 ), Single( texInfos, texInfo + 8 ) );
		var t = new Vector3( Single( texInfos, texInfo + 16 ), Single( texInfos, texInfo + 20 ), Single( texInfos, texInfo + 24 ) );
		var offset = new Vector2( Single( texInfos, texInfo + 12 ), Single( texInfos, texInfo + 28 ) );
		var mins = new Vector2( float.MaxValue );
		var maxs = new Vector2( float.MinValue );
		var first = Vector2.Zero;

		for ( var i = 0; i < vertices.Length; i++ )
		{
			var texel = new Vector2( Vector3.Dot( vertices[i], s ) + offset.x, Vector3.Dot( vertices[i], t ) + offset.y );

			if ( i == 0 )
				first = texel;

			mins = Vector2.Min( mins, texel );
			maxs = Vector2.Max( maxs, texel );
		}

		mins = new Vector2( MathF.Floor( mins.x / LuxelSize ), MathF.Floor( mins.y / LuxelSize ) );
		maxs = new Vector2( MathF.Ceiling( maxs.x / LuxelSize ), MathF.Ceiling( maxs.y / LuxelSize ) );

		return (first, mins * LuxelSize, (int)(maxs.x - mins.x) + 1, (int)(maxs.y - mins.y) + 1);
	}

	private static float Single( byte[] data, int offset ) => BitConverter.ToSingle( data, offset );

	private static int FaceStyles( ReadOnlySpan<byte> face )
	{
		var count = 0;

		while ( count < Face.MaxLightmaps && face[12 + count] != NoStyle )
			count++;

		return count;
	}

	private static int LightingLength( byte[] faces, byte[] texInfos, DrawnFace?[] drawn )
	{
		var length = 0;

		for ( var i = 0; i < drawn.Length; i++ )
		{
			var data = faces.AsSpan( i * Face.Size, Face.Size );
			var offset = BitConverter.ToInt32( data[16..] );

			if ( offset < 0 || drawn[i] is not { } face )
				continue;

			var (_, _, width, height) = FaceExtents( data, texInfos, face.Vertices );

			length = Math.Max( length, offset + (FaceStyles( data ) * width * height * 3) );
		}

		return length;
	}

	private static void CopyLighting( ReadOnlySpan<byte> data, byte[] texInfos, in DrawnFace face, byte[][][] pages, byte[] lighting )
	{
		var offset = BitConverter.ToInt32( data[16..] );

		if ( offset < 0 || pages.Length == 0 )
			return;

		var page = pages[Math.Max( face.Page, 0 )];
		var size = (int)Math.Sqrt( page[0].Length / 4 );
		var (texel, mins, width, height) = FaceExtents( data, texInfos, face.Vertices );
		var luxel = ((texel - mins) + (LuxelSize / 2)) / LuxelSize;
		var left = (int)MathF.Round( (face.Lightmap.x * size) - luxel.x );
		var top = (int)MathF.Round( (face.Lightmap.y * size) - luxel.y );

		if ( left < 0 || top < 0 || left + width > size || top + height > size )
			return;

		var styles = FaceStyles( data );

		for ( var style = 0; style < styles; style++ )
		{
			for ( var t = 0; t < height; t++ )
			{
				for ( var s = 0; s < width; s++ )
				{
					var source = ((((top + t) * size) + left + s) * 4) + style;

					for ( var channel = 0; channel < 3; channel++ )
						lighting[offset++] = page[channel][source];
				}
			}
		}
	}

	private static byte[][] ReadLumps( byte[] bsp )
	{
		var lumps = new byte[(int)LumpType.Count][];

		for ( var i = 0; i < lumps.Length; i++ )
			lumps[i] = bsp.AsSpan( BitConverter.ToInt32( bsp, sizeof( int ) + (i * 8) ), BitConverter.ToInt32( bsp, (sizeof( int ) * 2) + (i * 8) ) ).ToArray();

		return lumps;
	}

	private static byte[] JoinLumps( byte[][] lumps )
	{
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );

		writer.Write( GoldSrc.Bsp.File.Version );

		var offset = sizeof( int ) + (lumps.Length * sizeof( int ) * 2);

		foreach ( var lump in lumps )
		{
			writer.Write( offset );
			writer.Write( lump.Length );
			offset += (lump.Length + 3) & ~3;
		}

		foreach ( var lump in lumps )
		{
			writer.Write( lump );
			writer.Write( new byte[((lump.Length + 3) & ~3) - lump.Length] );
		}

		return stream.ToArray();
	}
}
