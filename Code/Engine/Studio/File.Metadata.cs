using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace GoldSrc.Studio;

partial class File
{
	private const int HeaderSize = 244;

	public static File FromMetadata( string name, string text, Sandbox.Model renderModel )
	{
		var records = new Dictionary<string, List<string[]>>();
		var events = new List<List<string[]>>();
		var motion = new List<List<float[]>>();

		foreach ( var line in text.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var fields = line.Split( '\t' );

			if ( fields[0] == "event" )
			{
				events[^1].Add( fields );
				continue;
			}

			if ( fields[0] == "motion" )
			{
				var track = new float[fields.Length - 2];

				for ( var i = 0; i < track.Length; i++ )
					track[i] = float.Parse( fields[i + 2], CultureInfo.InvariantCulture );

				motion[^1].Add( track );
				continue;
			}

			if ( fields[0] == "sequence" )
			{
				events.Add( [] );
				motion.Add( [] );
			}

			if ( !records.TryGetValue( fields[0], out var list ) )
				records[fields[0]] = list = [];

			list.Add( fields );
		}

		List<string[]> Records( string kind ) => records.TryGetValue( kind, out var list ) ? list : [];

		var header = Records( "header" )[0];
		var bones = Records( "bone" );
		var controllers = Records( "controller" );
		var hitBoxes = Records( "hitbox" );
		var groups = Records( "seqgroup" );
		var sequences = Records( "sequence" );
		var bodyParts = Records( "bodypart" );
		var attachments = Records( "attachment" );
		var transitions = Records( "transitions" ) is [var row, ..] ? row : null;
		var textures = Records( "texture" );

		var boneIndex = HeaderSize;
		var controllerIndex = boneIndex + (bones.Count * 112);
		var hitBoxIndex = controllerIndex + (controllers.Count * 24);
		var groupIndex = hitBoxIndex + (hitBoxes.Count * 32);
		var sequenceIndex = groupIndex + (groups.Count * 104);
		var bodyPartIndex = sequenceIndex + (sequences.Count * 176);
		var attachmentIndex = bodyPartIndex + (bodyParts.Count * 76);
		var transitionCount = transitions is null ? 0 : Int( transitions[1] );
		var transitionIndex = attachmentIndex + (attachments.Count * 88);
		var textureIndex = transitionIndex + (transitionCount * transitionCount);
		var eventIndex = textureIndex + (textures.Count * 80);

		using var stream = new MemoryStream();
		using var writer = new BinaryWriter( stream );

		writer.Write( Header.Id );
		writer.Write( Header.Version );
		WriteString( writer, header[1], 64 );
		writer.Write( 0 );
		WriteFloats( writer, header, 2, 15 );
		writer.Write( Int( header[17] ) );

		foreach ( var (count, index) in new[] { (bones.Count, boneIndex), (controllers.Count, controllerIndex), (hitBoxes.Count, hitBoxIndex), (sequences.Count, sequenceIndex), (groups.Count, groupIndex) } )
		{
			writer.Write( count );
			writer.Write( index );
		}

		writer.Write( textures.Count );
		writer.Write( textureIndex );

		for ( var i = 0; i < 4; i++ )
			writer.Write( 0 );

		writer.Write( bodyParts.Count );
		writer.Write( bodyPartIndex );
		writer.Write( attachments.Count );
		writer.Write( attachmentIndex );

		for ( var i = 0; i < 4; i++ )
			writer.Write( 0 );

		writer.Write( transitionCount );
		writer.Write( transitionIndex );

		foreach ( var bone in bones )
		{
			WriteString( writer, bone[1], 32 );
			WriteInts( writer, bone, 2, 8 );
			WriteFloats( writer, bone, 10, 12 );
		}

		foreach ( var controller in controllers )
		{
			WriteInts( writer, controller, 1, 2 );
			WriteFloats( writer, controller, 3, 2 );
			WriteInts( writer, controller, 5, 2 );
		}

		foreach ( var hitBox in hitBoxes )
		{
			WriteInts( writer, hitBox, 1, 2 );
			WriteFloats( writer, hitBox, 3, 6 );
		}

		foreach ( var group in groups )
		{
			WriteString( writer, group[1], 32 );
			WriteString( writer, group[2], 64 );
			WriteInts( writer, group, 3, 2 );
		}

		var nextEvent = eventIndex;

		for ( var i = 0; i < sequences.Count; i++ )
		{
			var sequence = sequences[i];

			WriteString( writer, sequence[1], 32 );
			WriteFloats( writer, sequence, 2, 1 );
			WriteInts( writer, sequence, 3, 3 );
			writer.Write( events[i].Count );
			writer.Write( nextEvent );
			WriteInts( writer, sequence, 6, 5 );
			WriteFloats( writer, sequence, 11, 3 );
			WriteInts( writer, sequence, 14, 2 );
			WriteFloats( writer, sequence, 16, 6 );
			WriteInts( writer, sequence, 22, 4 );
			WriteFloats( writer, sequence, 26, 4 );
			WriteInts( writer, sequence, 30, 6 );

			nextEvent += events[i].Count * 76;
		}

		foreach ( var bodyPart in bodyParts )
		{
			WriteString( writer, bodyPart[1], 64 );
			WriteInts( writer, bodyPart, 2, 2 );
			writer.Write( 0 );
		}

		foreach ( var attachment in attachments )
		{
			WriteString( writer, attachment[1], 32 );
			WriteInts( writer, attachment, 2, 2 );
			WriteFloats( writer, attachment, 4, 12 );
		}

		for ( var i = 0; i < transitionCount * transitionCount; i++ )
			writer.Write( (byte)Int( transitions[i + 2] ) );

		foreach ( var texture in textures )
		{
			WriteString( writer, texture[1], 64 );
			WriteInts( writer, texture, 2, 3 );
			writer.Write( 0 );
		}

		foreach ( var list in events )
		{
			foreach ( var item in list )
			{
				WriteInts( writer, item, 1, 3 );
				WriteString( writer, item[4], 64 );
			}
		}

		writer.Flush();

		return new File( name, stream.ToArray(), null, renderModel, true )
		{
			_motion = motion.Select( x => x.ToArray() ).ToArray(),
			_remaps = Records( "remap" ).ToDictionary( x => Int( x[1] ), x => new TextureRemap( x[2], x[3] ) )
		};
	}

	public void MotionTrack( in SequenceDesc sequence, int blend, int frame, float s, Vector3[] positions )
	{
		if ( _motion[SequenceIndex( sequence )] is not { Length: > 0 } tracks )
			return;

		var track = tracks[blend < tracks.Length ? blend : 0];
		var axes = 0;

		for ( var j = 0; j < 3; j++ )
		{
			if ( ((int)sequence.MotionType & (1 << j)) != 0 )
				axes++;
		}

		frame = Math.Clamp( frame, 0, Math.Max( sequence.NumFrames - 1, 0 ) );

		var offset = frame * axes * 2;

		if ( offset + (axes * 2) > track.Length )
			return;

		for ( var j = 0; j < 3; j++ )
		{
			if ( ((int)sequence.MotionType & (1 << j)) == 0 )
				continue;

			var a = track[offset++];
			var b = track[offset++];

			positions[sequence.MotionBone][j] = a + ((b - a) * s);
		}
	}

	private static int Int( string value ) => int.Parse( value, CultureInfo.InvariantCulture );

	private static void WriteInts( BinaryWriter writer, string[] fields, int start, int count )
	{
		for ( var i = 0; i < count; i++ )
			writer.Write( Int( fields[start + i] ) );
	}

	private static void WriteFloats( BinaryWriter writer, string[] fields, int start, int count )
	{
		for ( var i = 0; i < count; i++ )
			writer.Write( float.Parse( fields[start + i], CultureInfo.InvariantCulture ) );
	}

	private static void WriteString( BinaryWriter writer, string value, int length )
	{
		var bytes = new byte[length];
		Encoding.Latin1.GetBytes( value, 0, Math.Min( value.Length, length ), bytes, 0 );
		writer.Write( bytes );
	}
}
