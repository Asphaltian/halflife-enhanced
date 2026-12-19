using System.Collections.Generic;

namespace GoldSrcMount;

interface IBrushModelHost
{
	string Ident { get; }
	bool HasLightVolumes { get; }

	byte[] ReadFile( string path );
	MipTex FindTexture( int index, MipTex texture, IEnumerable<string> wadFiles );
	char FindTextureType( string name );
	string FindSky( string name );
}
