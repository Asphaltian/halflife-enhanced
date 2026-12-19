using System;
using GoldSrc.Facepunch;

namespace GoldSrc;

partial class Client
{
	private readonly List<GameObject> _facepunchWorld = [];
	private readonly float[] _facepunchLightStyles = new float[Server.MaxLightStyles];
	private Texture _facepunchLightStyleTexture;
	private readonly List<FacepunchProbe> _facepunchProbes = [];

	private sealed class FacepunchProbe
	{
		private const int SampleStride = 17;
		private const float HorizontalShade = 1f - 0.9f * (0.4953241f / 1.4953241f);

		public FacepunchMap.LightProbe Data { get; init; }
		public GameObject GameObject { get; private set; }

		private Texture _texture;
		private byte[] _pixels;
		private int[] _styles;
		private int[] _values;

		public void Update( int[] lightStyleValues )
		{
			var samples = Data.Samples;
			var grid = Data.GridSize;
			var create = _texture is null;

			if ( create )
			{
				if ( grid.x is <= 0 or > 16 || grid.y is <= 0 or > 16 || grid.z is <= 0 or > 16 || samples.Length != grid.x * grid.y * grid.z * SampleStride )
					return;

				var used = new HashSet<int>();

				for ( var sample = 0; sample < samples.Length; sample += SampleStride )
				{
					if ( samples[sample] == 0 )
						continue;

					for ( var slot = 0; slot < 4; slot++ )
					{
						int style = samples[sample + 4 + slot * 4];

						if ( style == 255 )
							break;

						used.Add( style );
					}
				}

				_styles = [.. used];
				_values = new int[_styles.Length];
				_pixels = new byte[grid.x * grid.y * grid.z * 48];
			}

			var changed = create;

			if ( !Data.Fullbright )
			{
				for ( var i = 0; i < _styles.Length; i++ )
				{
					var value = _styles[i] < lightStyleValues.Length ? lightStyleValues[_styles[i]] : 256;

					if ( _values[i] == value )
						continue;

					_values[i] = value;
					changed = true;
				}
			}

			if ( !changed )
				return;

			var probes = samples.Length / SampleStride;

			for ( var probe = 0; probe < probes; probe++ )
			{
				var sample = probe * SampleStride;

				if ( samples[sample] == 0 )
					continue;

				var color = Data.Fullbright ? new Vector3( 255f ) : SampleColor( sample, lightStyleValues );
				WriteColor( probe, color, Data.Fullbright ? 1f : HorizontalShade );
				WriteColor( 2 * probes + probe, color, 1f );
				WriteColor( 5 * probes + probe, color, Data.Fullbright ? 1f : 1f - 0.9f );
			}

			var faceBytes = probes * 8;
			var horizontal = _pixels.AsSpan( 0, faceBytes );
			horizontal.CopyTo( _pixels.AsSpan( faceBytes ) );
			horizontal.CopyTo( _pixels.AsSpan( 3 * faceBytes ) );
			horizontal.CopyTo( _pixels.AsSpan( 4 * faceBytes ) );

			if ( !create )
			{
				_texture.Update3D( _pixels, width: grid.x, height: grid.y, depth: grid.z * 6 );
				return;
			}

			_texture = Texture.CreateVolume( grid.x, grid.y, grid.z * 6, ImageFormat.RGBA16161616F ).WithDynamicUsage().WithData( _pixels ).Finish();

			GameObject = new GameObject( false, "light probe volume" )
			{
				Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad,
				NetworkMode = NetworkMode.Never,
				WorldTransform = Data.Transform
			};

			var volume = GameObject.AddComponent<LightProbeVolume>();
			volume.Bounds = Data.Bounds;
			volume.Priority = Data.Priority;
			volume.Texture = _texture;
			GameObject.Enabled = true;
		}

		public void Destroy()
		{
			if ( GameObject.IsValid() )
				GameObject.Destroy();

			_texture?.Dispose();
			_texture = null;
		}

		private Vector3 SampleColor( int sample, int[] lightStyleValues )
		{
			var samples = Data.Samples;
			int red = 0, green = 0, blue = 0;

			for ( var slot = 0; slot < 4; slot++ )
			{
				var offset = sample + 1 + slot * 4;
				int style = samples[offset + 3];

				if ( style == 255 )
					break;

				var value = style < lightStyleValues.Length ? lightStyleValues[style] : 256;
				red += samples[offset] * value;
				green += samples[offset + 1] * value;
				blue += samples[offset + 2] * value;
			}

			return new Vector3( red >> 8, green >> 8, blue >> 8 ).Clamp( 0f, 255f );
		}

		private void WriteColor( int texel, Vector3 color, float shade )
		{
			var offset = texel * 8;
			WriteHalf( offset, Linear( color.x * shade ) );
			WriteHalf( offset + 2, Linear( color.y * shade ) );
			WriteHalf( offset + 4, Linear( color.z * shade ) );
			WriteHalf( offset + 6, 1f );
		}

		private void WriteHalf( int offset, float value ) => BitConverter.TryWriteBytes( _pixels.AsSpan( offset, 2 ), (Half)value );

		private static float Linear( float value )
		{
			value = Math.Clamp( value / 255f, 0f, 1f );
			return value <= 0.04045f ? value / 12.92f : MathF.Pow( (value + 0.055f) / 1.055f, 2.4f );
		}
	}

	private void UpdateFacepunchLightStyles()
	{
		if ( _facepunchWorld.Count == 0 )
			return;

		for ( var i = 0; i < _facepunchLightStyles.Length; i++ )
			_facepunchLightStyles[i] = _lightStyleValues[i] / 256f;

		_facepunchLightStyleTexture ??= Texture.Create( Server.MaxLightStyles, 1, ImageFormat.R32F ).WithDynamicUsage().Finish();
		_facepunchLightStyleTexture.Update<float>( _facepunchLightStyles );

		Scene.RenderAttributes.Set( "GoldSrcLightStyles", _facepunchLightStyleTexture );

		foreach ( var probe in _facepunchProbes )
			probe.Update( _lightStyleValues );
	}

	public static Color FacepunchTint( RenderMode renderMode, float blend, Color color ) => renderMode switch
	{
		RenderMode.TransColor => color.WithAlpha( blend ),
		RenderMode.TransTexture or RenderMode.Glow or RenderMode.TransAdd => Color.White.WithAlpha( blend ),
		_ => Color.White
	};

	private void ClearFacepunchWorld()
	{
		foreach ( var gameObject in _facepunchWorld )
		{
			if ( gameObject.IsValid() )
				gameObject.Destroy();
		}

		_facepunchWorld.Clear();

		foreach ( var probe in _facepunchProbes )
			probe.Destroy();

		_facepunchProbes.Clear();

		ClearFacepunchLight();
	}

	private void LoadFacepunchWorld( string name )
	{
		ClearFacepunchWorld();

		if ( !Server.UsingFacepunchMount || FacepunchMap.Find( name ) is not { HasHulls: false } map )
			return;

		foreach ( var json in map.RenderObjects )
		{
			var gameObject = new GameObject( false );

			gameObject.Deserialize( System.Text.Json.Nodes.JsonNode.Parse( json.ToJsonString() ).AsObject() );
			gameObject.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.DontDestroyOnLoad;
			gameObject.NetworkMode = NetworkMode.Never;
			gameObject.Enabled = true;

			_facepunchWorld.Add( gameObject );
		}

		foreach ( var probe in map.LightProbes )
			_facepunchProbes.Add( new FacepunchProbe { Data = probe } );
	}
}
