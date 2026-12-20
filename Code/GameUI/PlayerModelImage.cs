using System;
using System.Globalization;
using GoldSrc.Facepunch;
using GoldSrc.Studio;
using GoldSrcMount;

namespace GoldSrc.GameUI;

public static class PlayerModelImage
{
	private const int Supersample = 4;
	private const float FullLight = 255f;
	private const float NearPlane = 1f;
	private const float FarPlane = 4096f;

	private sealed class Pose
	{
		public int Wide;
		public int Tall;
		public float Distance;
		public float Focal;
		public bool Mirrored;
		public int Body;
		public string Weapon;
		public float AmbientLight;
		public float ShadeLight;
		public Vector3 LightVector;
		public Vector3 LightColor;
		public float Gamma;
		public Dictionary<int, TextureRemap> Remaps = [];
		public Dictionary<int, Vector3> Gains = [];
		public Dictionary<int, Vector3> WeaponGains = [];
		public List<Transform> Bones = [];
		public List<Transform> WeaponBones = [];
	}

	private sealed class Image
	{
		public int Wide;
		public int Tall;
		public Color32[] Colors;
		public Color32[] Mask;
	}

	private static Dictionary<string, Image> _images = new( StringComparer.OrdinalIgnoreCase );

	public static void Clear() => _images.Clear();

	public static Sandbox.Texture Find( string modelName, int? topColor, int? bottomColor )
	{
		if ( !_images.TryGetValue( modelName, out var image ) )
			_images[modelName] = image = Render( $"models/player/{modelName}/{modelName}" );

		return image is null ? null : Remap( image, topColor, bottomColor );
	}

	private static Sandbox.Texture Remap( Image image, int? topColor, int? bottomColor )
	{
		var pixels = new byte[image.Colors.Length * 4];

		for ( var i = 0; i < image.Colors.Length; i++ )
		{
			var color = image.Colors[i];
			var mask = image.Mask[i];
			var top = Replace( color, topColor );
			var bottom = Replace( color, bottomColor );

			pixels[i * 4] = Blend( color.r, top.r, bottom.r, mask );
			pixels[(i * 4) + 1] = Blend( color.g, top.g, bottom.g, mask );
			pixels[(i * 4) + 2] = Blend( color.b, top.b, bottom.b, mask );
			pixels[(i * 4) + 3] = byte.MaxValue;
		}

		return Sandbox.Texture.Create( image.Wide, image.Tall ).WithData( pixels ).Finish();
	}

	private static Color32 Replace( Color32 color, int? hue )
	{
		if ( hue is { } newHue )
			PaletteHue.Replace( ref color.r, ref color.g, ref color.b, newHue );

		return color;
	}

	private static byte Blend( byte color, byte top, byte bottom, Color32 mask )
	{
		return (byte)((((byte.MaxValue - mask.r - mask.g) * color) + (mask.r * top) + (mask.g * bottom)) / byte.MaxValue);
	}

	private static Pose ReadPose( string fileName )
	{
		if ( Server.ReadMetadata( fileName ) is not { } text )
			return null;

		var pose = new Pose();

		foreach ( var line in text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var fields = line.Split( '\t' );

			switch ( fields[0] )
			{
				case "view":
					pose.Wide = Common.Atoi( fields[1] );
					pose.Tall = Common.Atoi( fields[2] );
					pose.Distance = Float( fields[3] );
					pose.Focal = Float( fields[4] );
					pose.Mirrored = fields[5] == "1";
					break;

				case "body":
					pose.Body = Common.Atoi( fields[1] );
					pose.Weapon = fields[2];
					break;

				case "light":
					pose.AmbientLight = Float( fields[1] );
					pose.ShadeLight = Float( fields[2] );
					pose.LightVector = Vector( fields, 3 );
					pose.LightColor = Vector( fields, 6 );
					pose.Gamma = Float( fields[9] );
					break;

				case "remap":
					pose.Remaps[Common.Atoi( fields[1] )] = new TextureRemap( fields[2], fields[3] );
					break;

				case "gain":
					pose.Gains[Common.Atoi( fields[1] )] = Vector( fields, 2 );
					break;

				case "weapongain":
					pose.WeaponGains[Common.Atoi( fields[1] )] = Vector( fields, 2 );
					break;

				case "bone":
					pose.Bones.Add( Bone( fields ) );
					break;

				case "weaponbone":
					pose.WeaponBones.Add( Bone( fields ) );
					break;
			}
		}

		return pose;
	}

	private static float Float( string value ) => float.Parse( value, CultureInfo.InvariantCulture );

	private static Vector3 Vector( string[] fields, int start ) => new( Float( fields[start] ), Float( fields[start + 1] ), Float( fields[start + 2] ) );

	private static Transform Bone( string[] fields )
	{
		return new Transform( Vector( fields, 1 ), new Rotation( Float( fields[4] ), Float( fields[5] ), Float( fields[6] ), Float( fields[7] ) ) );
	}

	private static Image Render( string name )
	{
		if ( ReadPose( $"{name}.bmp" ) is not { } pose || FindModel( $"{name}.mdl" ) is not { } model )
			return null;

		var weapon = FindModel( pose.Weapon );
		var colors = Render( pose, model, weapon, false );
		var mask = Render( pose, model, weapon, true );

		for ( var i = 0; i < colors.Length; i++ )
			colors[i] = new Color32( Gamma( colors[i].r, pose.Gamma ), Gamma( colors[i].g, pose.Gamma ), Gamma( colors[i].b, pose.Gamma ) );

		return new Image { Wide = pose.Wide, Tall = pose.Tall, Colors = colors, Mask = mask };
	}

	private static byte Gamma( byte value, float gamma ) => (byte)(MathF.Pow( value / 255f, gamma ) * 255f);

	private static StudioModel FindModel( string fileName )
	{
		return fileName.Length != 0 && ModelCache.ForName( fileName ) is StudioModel { RenderModel.IsError: false } model ? model : null;
	}

	private static Color32[] Render( Pose pose, StudioModel model, StudioModel weapon, bool mask )
	{
		var scene = new Scene();

		using var bitmap = new Bitmap( pose.Wide * Supersample, pose.Tall * Supersample );

		try
		{
			using ( scene.Push() )
			{
				AddModel( pose, model, pose.Body, pose.Bones, pose.Gains, pose.Remaps, mask );

				if ( weapon is not null )
					AddModel( pose, weapon, 0, pose.WeaponBones, pose.WeaponGains, [], mask );

				var camera = new GameObject( true, "camera" ).AddComponent<CameraComponent>();

				camera.BackgroundColor = Color.Black;
				camera.FieldOfView = MathX.RadianToDegree( 2f * MathF.Atan( pose.Wide * 0.5f / pose.Focal ) );
				camera.ZNear = NearPlane;
				camera.ZFar = FarPlane;
				camera.WorldPosition = new Vector3( pose.Distance, 0f, 0f );
				camera.WorldRotation = Rotation.FromYaw( 180f );
				camera.RenderToBitmap( bitmap, false );
			}
		}
		finally
		{
			scene.Destroy();
		}

		return Downsample( bitmap.GetPixels32(), pose );
	}

	private static Color32[] Downsample( Color32[] source, Pose pose )
	{
		var pixels = new Color32[pose.Wide * pose.Tall];

		for ( var y = 0; y < pose.Tall; y++ )
		{
			for ( var x = 0; x < pose.Wide; x++ )
			{
				var r = 0;
				var g = 0;
				var b = 0;

				for ( var i = 0; i < Supersample * Supersample; i++ )
				{
					var sample = source[(((y * Supersample) + (i / Supersample)) * pose.Wide * Supersample) + (x * Supersample) + (i % Supersample)];

					r += sample.r;
					g += sample.g;
					b += sample.b;
				}

				const int Samples = Supersample * Supersample;

				pixels[(y * pose.Wide) + (pose.Mirrored ? pose.Wide - 1 - x : x)] = new Color32( (byte)(r / Samples), (byte)(g / Samples), (byte)(b / Samples) );
			}
		}

		return pixels;
	}

	private static void AddModel( Pose pose, StudioModel model, int body, List<Transform> bones, Dictionary<int, Vector3> gains, Dictionary<int, TextureRemap> remaps, bool mask )
	{
		var renderer = new GameObject( true, "model" ).AddComponent<SkinnedModelRenderer>();

		renderer.Model = model.RenderModel;

		BoneOutput.SetBody( model.File, renderer, body, 0 );

		renderer.Attributes.Set( "AmbientLight", mask ? FullLight : pose.AmbientLight );
		renderer.Attributes.Set( "ShadeLight", mask ? 0f : pose.ShadeLight );
		renderer.Attributes.Set( "LightVector", pose.LightVector );
		renderer.Attributes.Set( "LightColor", mask ? Vector3.One : pose.LightColor );

		var materials = model.RenderModel.Materials;

		for ( var i = 0; i < materials.Length; i++ )
			renderer.Materials.SetOverride( i, CreateMaterial( model.File, materials[i], gains, remaps, mask ) );

		if ( renderer.SceneModel is not { } sceneModel )
			return;

		sceneModel.Transform = Transform.Zero;

		for ( var i = 0; i < bones.Count; i++ )
			sceneModel.SetBoneOverride( i, bones[i] );

		sceneModel.Update( 0f );
		sceneModel.Bounds = BBox.FromPositionAndSize( Vector3.Zero, FarPlane );
	}

	private static Material CreateMaterial( Studio.File file, Material source, Dictionary<int, Vector3> gains, Dictionary<int, TextureRemap> remaps, bool mask )
	{
		var color = source.GetTexture( "Color" );
		var material = FacepunchMaterials.Find( source ).CreateCopy();

		if ( FacepunchTextures.ReadPixels( color, material.GetFeature( "F_MASKED" ) != 0 ? TextureType.Alpha : TextureType.Opaque ) is not { } pixels )
			return material;

		var index = Array.FindIndex( file.Textures, x => source.Name.EndsWith( $"/{x.Name}.vmat", StringComparison.OrdinalIgnoreCase ) );

		if ( mask )
			(remaps.GetValueOrDefault( index ) ?? TextureRemap.None).ToMask( pixels );
		else if ( gains.TryGetValue( index, out var gain ) )
			ApplyGain( pixels, gain );

		material.Set( "Color", TextureUpload.CreateTexture( pixels, color.Width, color.Height ) );

		return material;
	}

	private static void ApplyGain( byte[] pixels, Vector3 gain )
	{
		for ( var i = 0; i < pixels.Length; i += 4 )
		{
			for ( var channel = 0; channel < 3; channel++ )
				pixels[i + channel] = (byte)Math.Min( pixels[i + channel] * gain[channel], byte.MaxValue );
		}
	}
}
