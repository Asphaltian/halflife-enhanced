using Sandbox.Mounting;

namespace GoldSrcMount;

class BinaryLoader( string filePath ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load() => Host.ReadFile( filePath );
}

class TextLoader( string filePath ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load() => Host.FileSystem.ReadAllText( filePath );
}

class WadLumpLoader( Wad wad, string lumpName ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load() => wad.GetLumpData( lumpName );
}
