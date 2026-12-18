using Sandbox.Mounting;

namespace GoldSrcMount;

class WavSoundLoader( string filePath ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load() => SoundFile.FromWav( Path, Host.ReadFile( filePath ) );
}

class Mp3SoundLoader( string filePath ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load() => SoundFile.FromMp3( Path, Host.ReadFile( filePath ) );
}
