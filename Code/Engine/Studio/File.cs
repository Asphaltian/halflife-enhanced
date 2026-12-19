using System;
using System.IO;

namespace GoldSrc.Studio;

public sealed partial class File
{
	private const string SamplerName = "studio sampler";

	public Header Header { get; }
	public Bone[] Bones { get; }
	public BoneController[] BoneControllers { get; }
	public BoundingBox[] HitBoxes { get; }
	public SequenceDesc[] Sequences { get; }
	public Event[][] Events { get; }
	public SequenceGroup[] SequenceGroups { get; }
	public BodyParts[] BodyParts { get; }
	public Attachment[] Attachments { get; }
	public byte[] Transitions { get; }
	public Texture[] Textures { get; }
	public bool HasChrome { get; }
	public bool Synthetic { get; }

	private readonly byte[] _data;
	private readonly byte[] _textureData;
	private readonly byte[][] _sequenceGroupData;
	private readonly int[] _animationIndex;
	private readonly string[] _animationNames;
	private float[][][] _motion;
	private readonly Dictionary<int, SkinnedModelRenderer> _blendSamplers = new();
	private readonly bool[] _controlled;

	private readonly Sandbox.Model _renderModel;
	private SkinnedModelRenderer _sampler;
	private string _animation;

	public File( string name, byte[] data, Func<string, byte[]> loadFile, Sandbox.Model renderModel ) : this( name, data, loadFile, renderModel, false )
	{
	}

	private File( string name, byte[] data, Func<string, byte[]> loadFile, Sandbox.Model renderModel, bool synthetic )
	{
		_data = data;
		Synthetic = synthetic;
		_renderModel = renderModel;

		using var reader = new BinaryReader( new MemoryStream( data ) );

		Header = new Header( reader );

		Bones = Read( reader, Header.BoneIndex, Header.NumBones, r => new Bone( r ) );
		BoneControllers = Read( reader, Header.BoneControllerIndex, Header.NumBoneControllers, r => new BoneController( r ) );
		HitBoxes = Read( reader, Header.HitBoxIndex, Header.NumHitBoxes, r => new BoundingBox( r ) );
		Sequences = Read( reader, Header.SeqIndex, Header.NumSeq, r => new SequenceDesc( r ) );
		SequenceGroups = Read( reader, Header.SeqGroupIndex, Header.NumSeqGroups, r => new SequenceGroup( r ) );
		BodyParts = Read( reader, Header.BodyPartIndex, Header.NumBodyParts, r => new BodyParts( r ) );
		Attachments = Read( reader, Header.AttachmentIndex, Header.NumAttachments, r => new Attachment( r ) );
		Transitions = data.AsSpan( Header.TransitionIndex, Header.NumTransitions * Header.NumTransitions ).ToArray();

		Textures = ReadTextures( name, data, loadFile, out _textureData );
		HasChrome = Array.Exists( Textures, x => (x.Flags & TextureFlags.Chrome) == TextureFlags.Chrome );

		Events = new Event[Sequences.Length][];

		for ( var i = 0; i < Sequences.Length; i++ )
			Events[i] = Read( reader, Sequences[i].EventIndex, Sequences[i].NumEvents, r => new Event( r ) );

		_sequenceGroupData = new byte[SequenceGroups.Length][];

		if ( Synthetic )
		{
			_animationNames = AnimationNames( Sequences, renderModel );
		}
		else
		{
			for ( var i = 1; i < SequenceGroups.Length; i++ )
				_sequenceGroupData[i] = loadFile( SequenceGroups[i].Name.Replace( '\\', '/' ) );

			_animationIndex = new int[Sequences.Length];

			var animation = 0;

			for ( var i = 0; i < Sequences.Length; i++ )
			{
				_animationIndex[i] = animation;
				animation += Math.Max( Sequences[i].NumBlends, 1 );
			}
		}

		_controlled = new bool[Bones.Length];

		for ( var i = 0; i < Bones.Length; i++ )
			_controlled[i] = Array.Exists( Bones[i].BoneController, x => x != -1 );
	}

	public bool IsControlled( int bone ) => _controlled[bone];

	private static Texture[] ReadTextures( string name, byte[] data, Func<string, byte[]> loadFile, out byte[] textureData )
	{
		textureData = data;

		using var reader = new BinaryReader( new MemoryStream( data ) );
		var textureHeader = new Header( reader );

		if ( textureHeader.NumTextures == 0 && loadFile?.Invoke( $"{name[..^4]}t.mdl" ) is { } textureFile )
		{
			textureData = textureFile;

			using var headerReader = new BinaryReader( new MemoryStream( textureFile ) );
			textureHeader = new Header( headerReader );
		}

		using var textureReader = new BinaryReader( new MemoryStream( textureData ) );

		return Read( textureReader, textureHeader.TextureIndex, textureHeader.NumTextures, r => new Texture( r ) );
	}

	private static string[] AnimationNames( SequenceDesc[] sequences, Sandbox.Model renderModel )
	{
		var available = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

		for ( var i = 0; i < (renderModel?.AnimationCount ?? 0); i++ )
			available.Add( renderModel.GetAnimationName( i ) );

		var used = new HashSet<string>( StringComparer.OrdinalIgnoreCase );

		foreach ( var sequence in sequences )
		{
			if ( !string.IsNullOrWhiteSpace( sequence.Label ) )
				used.Add( sequence.Label );
		}

		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		var names = new string[sequences.Length];

		for ( var i = 0; i < sequences.Length; i++ )
		{
			var label = sequences[i].Label;

			if ( string.IsNullOrWhiteSpace( label ) )
				continue;

			var name = label;

			if ( !seen.Add( label ) )
			{
				name = $"{label}_{i}";

				while ( !used.Add( name ) )
					name += "_";
			}

			names[i] = available.Contains( name ) ? name : null;
		}

		return names;
	}

	public int SequenceIndex( in SequenceDesc sequence )
	{
		for ( var i = 0; i < Sequences.Length; i++ )
		{
			if ( Sequences[i].AnimIndex == sequence.AnimIndex && Sequences[i].SeqGroup == sequence.SeqGroup )
				return i;
		}

		return 0;
	}

	public void ReleaseSampler()
	{
		if ( _sampler.IsValid() )
			_sampler.GameObject.Destroy();

		_sampler = null;

		foreach ( var sampler in _blendSamplers.Values )
		{
			if ( sampler.IsValid() )
				sampler.GameObject.Destroy();
		}

		_blendSamplers.Clear();
	}

	public void Sample( in SequenceDesc sequence, int blend, float frame, Vector3[] positions, Rotation[] rotations )
	{
		if ( !_sampler.IsValid() )
		{
			var gameObject = new GameObject( true, SamplerName )
			{
				Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad,
				NetworkMode = NetworkMode.Never
			};

			_sampler = gameObject.AddComponent<SkinnedModelRenderer>();
			_sampler.Model = _renderModel;
			_sampler.UseAnimGraph = false;
			_sampler.PlaybackRate = 0f;
			_sampler.Sequence.Looping = false;
			_sampler.Sequence.Blending = false;
			_animation = null;
		}

		var scene = _sampler.SceneModel;

		scene.RenderingEnabled = false;

		var index = SequenceIndex( sequence );

		if ( Synthetic && blend > 0 && BlendSampler( index ) is { } blendSampler )
		{
			blendSampler.Animation.Parameters.Set( $"time_{_animationNames[index]}", sequence.NumFrames > 1 ? frame / (sequence.NumFrames - 1) : 0f );
			blendSampler.Animation.Parameters.Set( "aim_pitch", 1f );
			blendSampler.SceneModel.Update( 0f );

			for ( var i = 0; i < Bones.Length; i++ )
			{
				var local = blendSampler.SceneModel.GetParentSpaceBone( i );

				positions[i] = local.Position;
				rotations[i] = local.Rotation;
			}

			return;
		}

		var animation = Synthetic ? _animationNames[index] : _renderModel.GetAnimationName( _animationIndex[index] + blend );

		if ( animation is null )
		{
			for ( var i = 0; i < Bones.Length; i++ )
			{
				var value = Bones[i].Value;

				positions[i] = new Vector3( value[0], value[1], value[2] );
				rotations[i] = BoneSetup.AngleQuaternion( new Vector3( value[3], value[4], value[5] ) );
			}

			return;
		}

		if ( animation != _animation )
		{
			_animation = animation;
			_sampler.Sequence.Name = animation;
		}

		_sampler.Sequence.Time = sequence.Fps > 0f && frame > 0f ? frame / sequence.Fps : 0f;

		scene.Update( 0f );

		for ( var i = 0; i < Bones.Length; i++ )
		{
			var local = scene.GetParentSpaceBone( i );

			positions[i] = local.Position;
			rotations[i] = local.Rotation;
		}
	}

	private SkinnedModelRenderer BlendSampler( int index )
	{
		if ( _blendSamplers.TryGetValue( index, out var sampler ) && (sampler is null || sampler.IsValid()) )
			return sampler;

		_blendSamplers[index] = null;

		ref readonly var sequence = ref Sequences[index];

		if ( sequence.NumBlends != 2 || sequence.BlendType[0] != MotionFlags.XR || _animationNames[index] is not { } name )
			return null;

		var graphIndex = 0;

		for ( var i = 0; i < index; i++ )
		{
			if ( _animationNames[i] is not null )
				graphIndex++;
		}

		if ( Sandbox.Animation.Graph.Load( $"{_renderModel.ResourcePath}/npc-{graphIndex}--.ag" ) is not { } graph )
			return null;

		var gameObject = new GameObject( true, SamplerName )
		{
			Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad,
			NetworkMode = NetworkMode.Never
		};

		sampler = gameObject.AddComponent<SkinnedModelRenderer>();
		sampler.Model = _renderModel;
		sampler.UseAnimGraph = true;
		sampler.Animation.Graph = graph;
		sampler.Animation.Parameters.Set( "state", name );
		sampler.SceneModel.RenderingEnabled = false;

		return _blendSamplers[index] = sampler;
	}

	public ReadOnlySpan<byte> GetAnim( in SequenceDesc sequence )
	{
		if ( sequence.SeqGroup == 0 )
			return _data.AsSpan( sequence.AnimIndex );

		return _sequenceGroupData[sequence.SeqGroup].AsSpan( sequence.AnimIndex );
	}

	private static T[] Read<T>( BinaryReader reader, int offset, int count, Func<BinaryReader, T> read )
	{
		reader.BaseStream.Seek( offset, SeekOrigin.Begin );

		var items = new T[count];
		for ( var i = 0; i < items.Length; i++ )
			items[i] = read( reader );

		return items;
	}
}
