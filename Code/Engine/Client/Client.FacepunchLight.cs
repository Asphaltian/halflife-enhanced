using System;
using GoldSrc.Facepunch;

namespace GoldSrc;

partial class Client
{
	private const int FacepunchLuxelSize = 16;
	private const int FacepunchLightmapPageSize = 2048;
	private const float FacepunchLightmapScale = FacepunchLuxelSize * FacepunchLightmapPageSize;

	private const int MaxFacepunchLightSamples = 8192;

	private sealed record FacepunchLightTexel( byte[] Red, byte[] Green, byte[] Blue, int Pixel );

	private readonly Dictionary<(Vector3 Start, Vector3 End), FacepunchLightTexel> _facepunchLightTexels = [];
	private readonly Dictionary<Texture, byte[]> _facepunchLightmapPixels = [];
	private readonly Dictionary<(Vector3 Start, Vector3 End), bool> _facepunchSky = [];
	private Material _facepunchLightmapPage;
	private bool _facepunchLightmapScanned;
	private bool _facepunchLit;

	private void ClearFacepunchLight()
	{
		_facepunchLightTexels.Clear();
		_facepunchSky.Clear();
		_facepunchLightmapPixels.Clear();
		_facepunchLightmapPage = null;
		_facepunchLightmapScanned = false;
		_facepunchLit = false;
		_facepunchWorldModels = null;
		_facepunchWorldFaces = null;
	}

	private (int Red, int Green, int Blue) FacepunchLightVec( Vector3 start, Vector3 end )
	{
		ScanFacepunchLightmaps();

		if ( !_facepunchLit )
			return (255, 255, 255);

		var (red, green, blue) = FacepunchLightPoint( start, end );

		return (Math.Min( red, 255 ), Math.Min( green, 255 ), Math.Min( blue, 255 ));
	}

	private bool FacepunchSkyAtPoint( Vector3 start, Vector3 end )
	{
		if ( _facepunchSky.TryGetValue( (start, end), out var sky ) )
			return sky;

		if ( _facepunchSky.Count >= MaxFacepunchLightSamples )
			_facepunchSky.Clear();

		if ( WorldModel?.Mesh is { } mesh && mesh.RayBothSides( start, end, out _ ) is { Hit: true, StartedSolid: false } result )
			sky = FacepunchSurfaces.IsSky( mesh, result );

		return _facepunchSky[(start, end)] = sky;
	}

	private void ScanFacepunchLightmaps()
	{
		if ( _facepunchLightmapScanned )
			return;

		_facepunchLightmapScanned = true;

		var pages = new HashSet<Texture>();

		foreach ( var (model, _) in FacepunchWorldModels() )
		{
			foreach ( var material in model.Materials )
			{
				if ( material?.GetTexture( "LightmapR" ) is not { } page )
					continue;

				_facepunchLightmapPage ??= material;
				pages.Add( page );
			}
		}

		_facepunchLit = pages.Count > 0;

		if ( pages.Count != 1 )
			_facepunchLightmapPage = null;
	}

	private (int Red, int Green, int Blue) FacepunchLightPoint( Vector3 start, Vector3 end )
	{
		if ( !_facepunchLightTexels.TryGetValue( (start, end), out var texel ) )
		{
			if ( _facepunchLightTexels.Count >= MaxFacepunchLightSamples )
				_facepunchLightTexels.Clear();

			_facepunchLightTexels[(start, end)] = texel = FacepunchTraceLight( start, end );
		}

		if ( texel is null )
			return (0, 0, 0);

		var (redPage, greenPage, bluePage, pixel) = texel;
		var scale = _lightStyleValues[0];
		var red = (redPage[pixel] * scale) >> 8;
		var green = (greenPage[pixel] * scale) >> 8;
		var blue = (bluePage[pixel] * scale) >> 8;

		if ( red == 0 )
			red = 1;

		return (red, green, blue);
	}

	private FacepunchLightTexel FacepunchTraceLight( Vector3 start, Vector3 end )
	{
		if ( WorldModel?.Mesh is not { } mesh )
			return null;

		var from = start;

		for ( var i = 0; i < 16; i++ )
		{
			var result = mesh.RayBothSides( from, end, out var backFace );

			if ( !result.Hit || result.StartedSolid )
				return null;

			if ( !FacepunchSurfaces.IsSky( mesh, result ) && FacepunchLightSample( result.HitPosition, backFace ? -result.Normal : result.Normal, out var texel ) )
				return texel;

			from = result.HitPosition + ((end - start).Normal * 0.03125f);
		}

		return null;
	}

	private bool FacepunchLightSample( Vector3 point, Vector3 normal, out FacepunchLightTexel texel )
	{
		texel = null;

		if ( !FacepunchWorldFace( point, normal, Vector3.Dot( normal, point ), out var face, out var offset ) || FacepunchFaceDistance( face, point - offset ) > 1f )
			return false;

		var material = face.Material?.GetTexture( "LightmapR" ) is not null ? face.Material : _facepunchLightmapPage;

		if ( material is null || FacepunchLuxel( face, point - offset ) is not var (x, y) )
			return true;

		var redPage = FacepunchLightmapPixels( material.GetTexture( "LightmapR" ) );
		var greenPage = FacepunchLightmapPixels( material.GetTexture( "LightmapG" ) );
		var bluePage = FacepunchLightmapPixels( material.GetTexture( "LightmapB" ) );

		if ( redPage is null || greenPage is null || bluePage is null )
			return true;

		texel = new FacepunchLightTexel( redPage, greenPage, bluePage, ((y * FacepunchLightmapPageSize) + x) * 4 );
		return true;
	}

	private static (int X, int Y)? FacepunchLuxel( FacepunchFace face, Vector3 point )
	{
		var delta = point - face.Points[0];
		var luxelMin = new Vector2( float.MaxValue, float.MaxValue );

		foreach ( var lightmap in face.Lightmaps )
		{
			var luxel = (lightmap * FacepunchLightmapPageSize) - new Vector2( 0.5f, 0.5f );

			luxelMin = new Vector2( MathF.Min( luxelMin.x, luxel.x ), MathF.Min( luxelMin.y, luxel.y ) );
		}

		var originX = (int)MathF.Floor( luxelMin.x + 0.001f );
		var originY = (int)MathF.Floor( luxelMin.y + 0.001f );

		int ds, dt, extentS, extentT;

		if ( face.Material?.GetTexture( "Color" ) is { Width: > 0, Height: > 0 } texture )
		{
			var minU = float.MaxValue;
			var maxU = float.MinValue;
			var minV = float.MaxValue;
			var maxV = float.MinValue;

			foreach ( var texcoord in face.Texcoords )
			{
				var u = texcoord.x * texture.Width;
				var v = texcoord.y * texture.Height;

				minU = MathF.Min( minU, u );
				maxU = MathF.Max( maxU, u );
				minV = MathF.Min( minV, v );
				maxV = MathF.Max( maxV, v );
			}

			var minS = (int)MathF.Floor( minU / FacepunchLuxelSize ) * FacepunchLuxelSize;
			var minT = (int)MathF.Floor( minV / FacepunchLuxelSize ) * FacepunchLuxelSize;

			var first = (face.Lightmaps[0] * FacepunchLightmapPageSize) - new Vector2( 0.5f, 0.5f );

			originX = (int)MathF.Round( first.x - (((face.Texcoords[0].x * texture.Width) - minS) / FacepunchLuxelSize) );
			originY = (int)MathF.Round( first.y - (((face.Texcoords[0].y * texture.Height) - minT) / FacepunchLuxelSize) );
			extentS = ((int)MathF.Ceiling( maxU / FacepunchLuxelSize ) * FacepunchLuxelSize) - minS;
			extentT = ((int)MathF.Ceiling( maxV / FacepunchLuxelSize ) * FacepunchLuxelSize) - minT;
			ds = (int)((face.Texcoords[0].x * texture.Width) + Vector3.Dot( face.S, delta )) - minS;
			dt = (int)((face.Texcoords[0].y * texture.Height) + Vector3.Dot( face.T, delta )) - minT;
		}
		else
		{
			var first = (face.Lightmaps[0] * FacepunchLightmapPageSize) - new Vector2( 0.5f, 0.5f );
			var luxelMax = new Vector2( float.MinValue, float.MinValue );

			foreach ( var lightmap in face.Lightmaps )
			{
				var luxel = (lightmap * FacepunchLightmapPageSize) - new Vector2( 0.5f, 0.5f );

				luxelMax = new Vector2( MathF.Max( luxelMax.x, luxel.x ), MathF.Max( luxelMax.y, luxel.y ) );
			}

			extentS = (int)MathF.Ceiling( luxelMax.x - originX - 0.001f ) * FacepunchLuxelSize;
			extentT = (int)MathF.Ceiling( luxelMax.y - originY - 0.001f ) * FacepunchLuxelSize;
			ds = (int)(((first.x - originX) * FacepunchLuxelSize) + Vector3.Dot( face.S, delta ));
			dt = (int)(((first.y - originY) * FacepunchLuxelSize) + Vector3.Dot( face.T, delta ));
		}

		if ( ds < 0 || dt < 0 || ds > extentS || dt > extentT )
			return null;

		var x = originX + (ds >> 4);
		var y = originY + (dt >> 4);

		if ( x < 0 || y < 0 || x >= FacepunchLightmapPageSize || y >= FacepunchLightmapPageSize )
			return null;

		return (x, y);
	}

	private byte[] FacepunchLightmapPixels( Texture texture )
	{
		if ( texture is null || !texture.IsValid || texture.Width != FacepunchLightmapPageSize || texture.Height != FacepunchLightmapPageSize )
			return null;

		if ( _facepunchLightmapPixels.TryGetValue( texture, out var pixels ) )
			return pixels;

		pixels = new byte[texture.Width * texture.Height * 4];
		texture.GetPixels( (0, 0, texture.Width, texture.Height), 0, 0, pixels.AsSpan(), ImageFormat.RGBA8888 );

		return _facepunchLightmapPixels[texture] = pixels;
	}
}
