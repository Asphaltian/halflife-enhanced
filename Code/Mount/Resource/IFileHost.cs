namespace GoldSrcMount;

interface IFileHost
{
	byte[] ReadFile( string path );
	bool FileExists( string path );
}
