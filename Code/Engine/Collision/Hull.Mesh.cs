using System;
using GoldSrc.Bsp;

namespace GoldSrc;

partial class Hull
{
	public MeshCollision Mesh { get; init; }

	private bool IsPointHull => ClipMins == Vector3.Zero && ClipMaxs == Vector3.Zero;

	private bool MeshSolid( Vector3 point ) => IsPointHull ? Mesh.IsSolid( Front( point ) ) : Mesh.IsBoxSolid( Front( point ), ClipMins, ClipMaxs );

	private int MeshPointContents( Vector3 point )
	{
		if ( IsPointHull )
			return (int)Mesh.PointContents( Front( point ) );

		return (int)(MeshSolid( point ) ? Contents.Solid : Contents.Empty);
	}

	private void MeshCheck( Vector3 start, Vector3 end, ref Trace trace )
	{
		MeshCheck( start, end, ref trace.StartSolid, ref trace.AllSolid, ref trace.InOpen, ref trace.Fraction, ref trace.EndPos, ref trace.PlaneNormal, ref trace.PlaneDist );
	}

	private void MeshCheck( Vector3 start, Vector3 end, ref PmTrace trace )
	{
		MeshCheck( start, end, ref trace.StartSolid, ref trace.AllSolid, ref trace.InOpen, ref trace.Fraction, ref trace.EndPos, ref trace.PlaneNormal, ref trace.PlaneDist );
	}

	private void MeshCheck( Vector3 start, Vector3 end, ref bool startSolid, ref bool allSolid, ref bool inOpen, ref float fraction, ref Vector3 endPos, ref Vector3 planeNormal, ref float planeDist )
	{
		var delta = end - start;
		var length = delta.Length;

		if ( MeshSolid( start ) )
		{
			startSolid = true;

			if ( length == 0f )
				return;
		}
		else
		{
			allSolid = false;
			inOpen = true;

			if ( length == 0f )
				return;
		}

		var direction = delta / length;
		var travelled = 0f;

		if ( startSolid )
		{
			while ( true )
			{
				travelled = MathF.Min( travelled + SolidStep, length );

				if ( !MeshSolid( start + (direction * travelled) ) )
					break;

				if ( travelled >= length )
					return;
			}

			allSolid = false;
			inOpen = true;
		}

		var from = start + (direction * travelled);
		var result = Mesh.Sweep( Front( from ), Front( end ), ClipMins, ClipMaxs );

		if ( result.StartedSolid )
		{
			startSolid = true;
			return;
		}

		if ( !result.Hit )
			return;

		var normal = result.Normal;

		for ( var i = 0; i < 3; i++ )
		{
			if ( MathF.Abs( normal[i] ) <= AxialNormal )
				continue;

			var axial = Vector3.Zero;

			axial[i] = normal[i] > 0f ? 1f : -1f;
			normal = axial;
			break;
		}

		var support = new Vector3( normal.x > 0f ? ClipMins.x : ClipMaxs.x, normal.y > 0f ? ClipMins.y : ClipMaxs.y, normal.z > 0f ? ClipMins.z : ClipMaxs.z );
		var plane = Vector3.Dot( normal, result.HitPosition ) - Vector3.Dot( normal, support );
		var approach = -Vector3.Dot( direction, normal );
		var distance = approach > 0f
			? travelled + ((Vector3.Dot( normal, from ) - plane) / approach) - (DistEpsilon / approach)
			: travelled + (result.Fraction * (length - travelled));
		var hit = Math.Clamp( distance / length, 0f, 1f );

		fraction = hit;
		endPos = start + (delta * hit);
		planeNormal = normal;
		planeDist = plane;
	}
}
