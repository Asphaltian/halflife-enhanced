using System;
using System.Text.Json.Nodes;
using GoldSrcMount;

namespace GoldSrc.Facepunch;

public static class FacepunchSky
{
	private const string CubeDirectory = "goldsrcsky";
	private const string ModelDirectory = "goldsrcskybox";

	private static readonly string[] CubeSides = ["rt", "lf", "bk", "ft", "up", "dn"];

	private static string _name;
	private static Sandbox.Model _model;
	private static SceneFile _scene;
	private static List<Material> _materials;

	public static void Clear()
	{
		_name = null;
		_model = null;
		_scene = null;
		_materials = null;
	}

	public static SceneFile Load( string name )
	{
		if ( name == _name && _scene is not null )
			return _scene;

		if ( Material.Load( $"{CubeDirectory}/{name}.vmat" ) is not { } material || material.GetTexture( "g_tSkyTexture" ) is not { IsError: false, Width: > 1 } cube )
			return null;

		_materials = [];
		_model = SkyModel.Create( $"{ModelDirectory}/{name}.vmdl", side => ReadSide( cube, side ), _materials );
		_name = name;

		return _scene = new SceneFile
		{
			Id = Guid.NewGuid(),
			GameObjects =
			[
				new JsonObject
				{
					["__guid"] = Guid.NewGuid(),
					["Name"] = "sky",
					["Enabled"] = true,
					["Components"] = new JsonArray( new JsonObject
					{
						["__type"] = "Sandbox.ModelRenderer",
						["__guid"] = Guid.NewGuid(),
						["Model"] = _model.Name
					} )
				}
			]
		};
	}

	private static (byte[] Pixels, int Width, int Height) ReadSide( Texture cube, string side )
	{
		var size = cube.Width;
		var last = size - 1;
		var face = new byte[size * size * 4];
		var pixels = new byte[face.Length];

		cube.GetPixels( (0, 0, size, size), Array.IndexOf( CubeSides, side ), 0, face.AsSpan(), ImageFormat.RGBA8888 );

		for ( var y = 0; y < size; y++ )
		{
			for ( var x = 0; x < size; x++ )
			{
				var (sourceX, sourceY) = side switch
				{
					"lf" => (last - y, last - x),
					"bk" => (x, last - y),
					"ft" => (last - x, y),
					_ => (y, x)
				};

				face.AsSpan( ((y * size) + x) * 4, 4 ).CopyTo( pixels.AsSpan( ((sourceY * size) + sourceX) * 4, 4 ) );
			}
		}

		return (pixels, size, size);
	}
}
