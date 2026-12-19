using System;
using System.Collections.Generic;
using GoldSrc.Bsp;

namespace GoldSrc;

partial class Client
{
	[ConVar( "r_novis" )]
	public static float NoVis { get; set; }

	private readonly HashSet<int> _worldViewLeaves = [];
	private readonly HashSet<int> _surfaceVisibilityLeaves = [];
	private uint[] _surfaceVisibility;
	private GpuBuffer<uint> _surfaceVisibilityBuffer;

	private void ResetSurfaceVisibility()
	{
		_worldViewLeaves.Clear();
		_surfaceVisibilityLeaves.Clear();
		_surfaceVisibilityBuffer?.Dispose();
		_surfaceVisibilityBuffer = null;
		_surfaceVisibility = new uint[(WorldFile.Faces.Length + 31) >> 5];

		Scene.RenderAttributes.Set( "HasSurfaceVisibility", 0f );
	}

	private void AddWorldView()
	{
		_worldViewLeaves.Add( NoVis != 0f ? 0 : _viewLeaf );
	}

	private void UpdateSurfaceVisibility()
	{
		if ( _surfaceVisibility is not { Length: > 0 } || _worldViewLeaves.Count == 0 )
			return;

		if ( _worldViewLeaves.SetEquals( _surfaceVisibilityLeaves ) )
		{
			_worldViewLeaves.Clear();
			return;
		}

		_surfaceVisibilityLeaves.Clear();
		_surfaceVisibilityLeaves.UnionWith( _worldViewLeaves );
		_worldViewLeaves.Clear();

		var world = WorldFile;
		var model = world.Models[0];

		Array.Clear( _surfaceVisibility );

		for ( var face = 0; face < world.Faces.Length; face++ )
		{
			if ( face < model.FirstFace || face >= model.FirstFace + model.NumFaces )
				_surfaceVisibility[face >> 5] |= 1u << (face & 31);
		}

		foreach ( var viewLeaf in _surfaceVisibilityLeaves )
		{
			var pvs = world.LeafPvs( viewLeaf );

			for ( var i = 0; i < model.VisLeafs; i++ )
			{
				if ( (pvs[i >> 3] & (1 << (i & 7))) == 0 )
					continue;

				var leaf = world.Leafs[i + 1];

				if ( leaf.Contents == Contents.Solid )
					continue;

				for ( var j = 0; j < leaf.NumMarkSurfaces; j++ )
				{
					int face = world.MarkSurfaces[leaf.FirstMarkSurface + j];
					_surfaceVisibility[face >> 5] |= 1u << (face & 31);
				}
			}
		}

		_surfaceVisibilityBuffer ??= new GpuBuffer<uint>( _surfaceVisibility.Length, GpuBuffer.UsageFlags.Structured, "SurfaceVisibility" );
		_surfaceVisibilityBuffer.SetData( _surfaceVisibility );

		Scene.RenderAttributes.Set( "SurfaceVisibility", _surfaceVisibilityBuffer );
		Scene.RenderAttributes.Set( "HasSurfaceVisibility", 1f );
	}

	private void ClearSurfaceVisibility()
	{
		_worldViewLeaves.Clear();
		_surfaceVisibilityLeaves.Clear();
		_surfaceVisibilityBuffer?.Dispose();
		_surfaceVisibilityBuffer = null;
		_surfaceVisibility = null;
	}
}
