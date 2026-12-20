using System;
using GoldSrc.Bsp;

namespace GoldSrc;

public sealed class BrushModel : Model
{
	public override ModelType Type => ModelType.Brush;
	public File File { get; init; }
	public Hull[] Hulls { get; init; }
	public MeshCollision Mesh { get; init; }
	public int SubModel { get; init; }
	public Vector3 RenderOffset { get; init; }

	public float Radius
	{
		get
		{
			var corner = new Vector3(
				MathF.Max( MathF.Abs( Mins.x ), MathF.Abs( Maxs.x ) ),
				MathF.Max( MathF.Abs( Mins.y ), MathF.Abs( Maxs.y ) ),
				MathF.Max( MathF.Abs( Mins.z ), MathF.Abs( Maxs.z ) ) );

			return MathLib.Length( corner );
		}
	}

	public static BrushModel[] Load( File file, string name, string mountPath )
	{
		var addon = Addons.Find( name, out var path );
		var map = addon is null && Server.UsingFacepunchMount ? Facepunch.FacepunchMap.Find( name ) : null;

		if ( map is { HasHulls: false } )
			return Load( file, name, map );

		var hull0 = Hull.MakeHull0( file );
		var models = new BrushModel[file.Models.Length];

		for ( var i = 0; i < models.Length; i++ )
		{
			var subModel = file.Models[i];

			models[i] = new BrushModel
			{
				Name = i == 0 ? name : $"*{i}",
				File = file,
				SubModel = i,
				Mins = subModel.Mins - 1f,
				Maxs = subModel.Maxs + 1f,
				Hulls = CreateHulls( file, subModel, hull0 ),
				RenderModel = addon?.LoadBrushModel( path, i ) ?? map?.CreateRenderModel( i ) ?? Sandbox.Model.Load( i == 0 ? $"{mountPath}.vmdl" : $"{mountPath}/{i}.vmdl" )
			};
		}

		return models;
	}

	private static BrushModel[] Load( File file, string name, Facepunch.FacepunchMap map )
	{
		var models = new BrushModel[file.Models.Length];

		for ( var i = 0; i < models.Length; i++ )
		{
			var subModel = file.Models[i];
			var source = map.SubModels[i];
			var mesh = new MeshCollision
			{
				Shapes = source.Physics.Select( x => new CollisionShape( x.Name, x.Offset + source.Offset ) ).ToList(),
				Water = i == 0 ? map.WaterPhysics.Select( x => new CollisionShape( x.Name, x.Offset ) ).ToList() : [],
				Box = source.Box is { } box ? new BBox( box.Mins + source.Offset, box.Maxs + source.Offset ) : null,
				BoxRotation = source.BoxRotation,
				Enclosed = i == 0
			};

			models[i] = new BrushModel
			{
				Name = i == 0 ? name : $"*{i}",
				File = file,
				SubModel = i,
				Mins = subModel.Mins - 1f,
				Maxs = subModel.Maxs + 1f,
				Mesh = mesh,
				Hulls =
				[
					new Hull { Planes = file.Planes, Mesh = mesh },
					new Hull { Planes = file.Planes, Mesh = mesh, ClipMins = new Vector3( -16f, -16f, -36f ), ClipMaxs = new Vector3( 16f, 16f, 36f ) },
					new Hull { Planes = file.Planes, Mesh = mesh, ClipMins = new Vector3( -32f, -32f, -32f ), ClipMaxs = new Vector3( 32f, 32f, 32f ) },
					new Hull { Planes = file.Planes, Mesh = mesh, ClipMins = new Vector3( -16f, -16f, -18f ), ClipMaxs = new Vector3( 16f, 16f, 18f ) }
				],
				RenderModel = source.RenderModel is { } render ? Sandbox.Model.Load( render ) : null,
				RenderOffset = source.Offset
			};
		}

		return models;
	}

	private static Hull[] CreateHulls( File file, in Bsp.Model subModel, Bsp.ClipNode[] hull0 )
	{
		return
		[
			new Hull
			{
				ClipNodes = hull0,
				Planes = file.Planes,
				FirstClipNode = subModel.HeadNode[0],
				LastClipNode = hull0.Length - 1
			},
			CreateClipHull( file, subModel, 1, new Vector3( -16f, -16f, -36f ), new Vector3( 16f, 16f, 36f ) ),
			CreateClipHull( file, subModel, 2, new Vector3( -32f, -32f, -32f ), new Vector3( 32f, 32f, 32f ) ),
			CreateClipHull( file, subModel, 3, new Vector3( -16f, -16f, -18f ), new Vector3( 16f, 16f, 18f ) )
		];
	}

	private static Hull CreateClipHull( File file, in Bsp.Model subModel, int hull, Vector3 mins, Vector3 maxs )
	{
		return new Hull
		{
			ClipNodes = file.ClipNodes,
			Planes = file.Planes,
			FirstClipNode = subModel.HeadNode[hull],
			LastClipNode = file.ClipNodes.Length - 1,
			ClipMins = mins,
			ClipMaxs = maxs,
			PhysicsBounds = new BBox( subModel.Mins, subModel.Maxs )
		};
	}
}
