using Sandbox.Mounting;

namespace GoldSrcMount;

class MaterialLoader( string texturePath, bool transparent ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load()
	{
		var material = Material.Create( Path, "goldsrc_texture" );

		material.SetFeature( "F_MASKED", transparent ? 1 : 0 );
		material.Set( "Color", Texture.Load( texturePath ) );

		return material;
	}
}
