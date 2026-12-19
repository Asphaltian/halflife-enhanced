using System;
using Sandbox.Audio;

namespace GoldSrc;

internal sealed class WaveReader
{
	private const float OutputRate = 44100f;
	private const int OutputBlock = 512;
	private const int MaxReads = 64;

	private sealed class Capture( int length ) : AudioProcessor
	{
		private readonly float[] _data = new float[length];
		private volatile int _count;

		public int Remaining => _data.Length - _count;

		public short[] Samples => [.. _data.Select( sample => (short)MathF.Round( sample * 32768f ) )];

		protected override void ProcessSingleChannel( AudioChannel channel, Span<float> input )
		{
			if ( channel.Get() == 0 )
			{
				var count = Math.Min( input.Length, Remaining );

				input[..count].CopyTo( _data.AsSpan( _count ) );

				_count += count;
			}

			input.Clear();
		}
	}

	private sealed class Read( string path, SoundFile file )
	{
		public readonly string Path = path;
		public readonly SoundFile File = file;

		public Capture Capture;

		private Mixer _mixer;
		private SoundHandle _handle;

		public bool Stopped => !_handle.IsValid() || _handle.Finished;

		public void Start()
		{
			Capture = new Capture( (int)MathF.Round( File.Duration * File.Rate ) );

			_mixer = Mixer.Master.AddChild();
			_mixer.Name = $"{nameof( WaveReader )} {Path}";
			_mixer.Spatializing = 0f;
			_mixer.Reverb = 0f;
			_mixer.AddProcessor( Capture );

			_handle = Sound.PlayFile( File, 1f, OutputRate / File.Rate );
			_handle.TargetMixer = _mixer;
			_handle.ListenLocal = true;
			_handle.ReverbEnabled = false;
			_handle.DistanceAttenuation = false;
			_handle.OcclusionEnabled = false;
			_handle.AirAbsorption = false;
		}

		public void Stop()
		{
			_handle?.Stop();
			_mixer.Destroy();
		}
	}

	private readonly List<Read> _reads = [];
	private readonly List<string> _queue = [];

	public void Request( string path, bool urgent )
	{
		if ( _reads.Exists( read => read.Path.Equals( path, StringComparison.OrdinalIgnoreCase ) ) )
			return;

		var index = _queue.FindIndex( queued => queued.Equals( path, StringComparison.OrdinalIgnoreCase ) );

		if ( index >= 0 )
		{
			if ( !urgent )
				return;

			_queue.RemoveAt( index );
		}

		_queue.Insert( urgent ? 0 : _queue.Count, path );
	}

	public void Stop()
	{
		foreach ( var read in _reads )
			read.Stop();

		_reads.Clear();
		_queue.Clear();
	}

	public void Update( Vox vox )
	{
		for ( var i = _reads.Count - 1; i >= 0; i-- )
		{
			var read = _reads[i];

			if ( read.Capture.Remaining > 0 )
			{
				if ( !read.Stopped )
					continue;

				if ( read.Capture.Remaining >= OutputBlock )
				{
					read.Stop();
					read.Start();
					continue;
				}
			}

			read.Stop();

			_reads.RemoveAt( i );

			vox.AddWord( read.Path, read.Capture.Samples, read.File.Rate, read.File.BitsPerSample / 8 );
		}

		while ( _reads.Count < MaxReads && _queue.Count > 0 )
		{
			var path = _queue[0];

			_queue.RemoveAt( 0 );

			if ( SoundEngine.LoadWave( path ) is not { Channels: 1 } file )
			{
				vox.AddWord( path, null, 0, 0 );
				continue;
			}

			var read = new Read( path, file );

			read.Start();

			_reads.Add( read );
		}
	}
}
