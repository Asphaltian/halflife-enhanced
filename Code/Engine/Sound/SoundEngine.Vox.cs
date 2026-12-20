using System;

namespace GoldSrc;

partial class SoundEngine
{
	private const int MaxVoxSentences = 16;
	private const int SentenceBits = 8;
	private const string SentenceFile = "sound/sentences.txt";

	private readonly bool[] _sentenceUsed = new bool[MaxVoxSentences];
	private readonly Vox _vox = new( Server.LoadMountFile );
	private readonly WaveReader _waves = new();
	private readonly List<DeferredSentence> _deferred = [];

	private readonly record struct DeferredSentence( bool Static, int EntNum, int EntChannel, Sfx Sfx, Vector3 Origin, float Volume, float Attenuation, int Flags, int Pitch );

	private void ReadSentenceFile()
	{
		if ( Server.LoadMountText( SentenceFile ) is not { } file )
		{
			_vox.Sentences.Clear();

			Con.DPrintf( $"VOX_ReadSentenceFile: Couldn't load {SentenceFile}\n" );
			return;
		}

		_vox.ReadSentenceFile( file );

		if ( !Server.UsingFacepunchMount )
			return;

		foreach ( var (_, text) in _vox.Sentences )
		{
			if ( _vox.PlainWordPath( text ) is not null )
				continue;

			foreach ( var path in _vox.WordPaths( text ) )
			{
				if ( !Addons.FileExists( SoundPath( path ) ) )
					_waves.Request( path, false );
			}
		}
	}

	private bool IsSentenceReady( string name )
	{
		if ( !Server.UsingFacepunchMount || FindName( name ).File is { IsValid: true } )
			return true;

		var text = _vox.Sentences.Find( x => x.Name.Equals( name[1..], StringComparison.OrdinalIgnoreCase ) ).Text;

		if ( text is null || _vox.PlainWordPath( text ) is not null )
			return true;

		var ready = true;

		foreach ( var path in _vox.WordPaths( text ) )
		{
			if ( _vox.HasWord( path ) || Addons.FileExists( SoundPath( path ) ) )
				continue;

			_waves.Request( path, true );
			ready = false;
		}

		return ready;
	}

	private bool DeferSentence( DeferredSentence sentence )
	{
		if ( (sentence.Flags & SoundStop) != 0 || (!sentence.Static && sentence.EntChannel != 0) )
			DropDeferredSentences( sentence.EntNum, sentence.EntChannel );

		if ( (sentence.Flags & SoundStop) != 0 || sentence.Sfx.Name[0] != '!' )
			return false;

		if ( IsSentenceReady( sentence.Sfx.Name ) )
			return false;

		if ( _deferred.Count >= MaxVoxSentences )
			Con.DPrintf( "Sentence or Pitch shift ignored. > 16 playing!\n" );
		else
			_deferred.Add( sentence );

		return true;
	}

	private void DropDeferredSentences( int entNum, int entChannel )
	{
		if ( _deferred.Count != 0 )
			_deferred.RemoveAll( sentence => sentence.EntNum == entNum && sentence.EntChannel == entChannel );
	}

	private void StartDeferredSentences()
	{
		_waves.Update( _vox );

		for ( var i = 0; i < _deferred.Count; i++ )
		{
			var sentence = _deferred[i];

			if ( !IsSentenceReady( sentence.Sfx.Name ) )
				continue;

			_deferred.RemoveAt( i-- );

			if ( sentence.Static )
				StartStaticSound( sentence.EntNum, sentence.EntChannel, sentence.Sfx, sentence.Origin, sentence.Volume, sentence.Attenuation, sentence.Flags, sentence.Pitch );
			else
				StartDynamicSound( sentence.EntNum, sentence.EntChannel, sentence.Sfx, sentence.Origin, sentence.Volume, sentence.Attenuation, sentence.Flags, sentence.Pitch );
		}
	}

	public string SentenceName( int index )
	{
		return index >= 0 && index < _vox.Sentences.Count ? _vox.Sentences[index].Name : null;
	}

	private SoundFile RenderSentence( string name, string text )
	{
		if ( _vox.PlainWordPath( text ) is { } path )
		{
			var word = FindName( path );

			return LoadSound( word ) ? word.File : null;
		}

		if ( _vox.Render( text, out var rate ) is not { } samples )
			return null;

		var data = new byte[samples.Length * sizeof( short )];

		for ( var i = 0; i < samples.Length; i++ )
		{
			data[i * 2] = (byte)samples[i];
			data[(i * 2) + 1] = (byte)(samples[i] >> 8);
		}

		return SoundFile.FromPcm( $"{Server.GameDirectory}/{SentenceFile}/{name}", data, new SoundFile.PcmOptions { Channels = 1, Rate = (uint)rate, Bits = 16 } );
	}

	private int VoxFindFreeSentence()
	{
		for ( var i = 0; i < MaxVoxSentences; i++ )
		{
			if ( !_sentenceUsed[i] )
				return i;
		}

		Con.DPrintf( "Sentence or Pitch shift ignored. > 16 playing!\n" );

		return -1;
	}

	private void VoxMakeSingleWordSentence( SfxChannel channel, int pitch )
	{
		var sentence = VoxFindFreeSentence();

		if ( sentence < 0 )
		{
			channel.Pitch = 100;
			channel.ISentence = -1;
			return;
		}

		_sentenceUsed[sentence] = true;

		channel.Pitch = pitch;
		channel.ISentence = sentence;
	}

	private bool VoxLoadSound( SfxChannel channel, string name )
	{
		string found = null;
		string text = null;

		foreach ( var (sentenceName, sentenceText) in _vox.Sentences )
		{
			if ( !sentenceName.Equals( name, StringComparison.OrdinalIgnoreCase ) )
				continue;

			found = sentenceName;
			text = sentenceText;
			break;
		}

		if ( found is null )
		{
			Con.DPrintf( $"VOX_LoadSound: no sentence named {name}\n" );
			return false;
		}

		var sfx = FindName( $"!{found}" );

		if ( sfx.File is not { IsValid: true } )
		{
			var file = RenderSentence( found, text );

			file?.Preload();

			if ( file is not { IsValid: true, IsLoaded: true } )
				return false;

			sfx.File = file;
			sfx.Loop = false;
			sfx.Duration = file.Duration;
			sfx.Bits = SentenceBits;
			sfx.Rate = file.Rate;
		}

		var sentence = VoxFindFreeSentence();

		if ( sentence < 0 )
			return false;

		_sentenceUsed[sentence] = true;

		channel.ISentence = sentence;
		channel.Sfx = sfx;
		channel.PitchShift = true;

		PlayChannel( channel, sfx.File, sfx.Duration );

		return true;
	}
}
