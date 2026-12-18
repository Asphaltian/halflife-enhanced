namespace GoldSrc;

public sealed class TranslucentMaterials
{
	private static Dictionary<Material, Material> _copies = [];

	private Sandbox.Model _model;
	private string _group;
	private bool _translucent;
	private int _count;

	public static void Clear() => _copies.Clear();

	public static bool IsTranslucent( RenderMode renderMode )
	{
		return renderMode is RenderMode.TransColor or RenderMode.TransTexture or RenderMode.Glow or RenderMode.TransAdd;
	}

	public static Material Get( Material material )
	{
		if ( material is null )
			return null;

		if ( _copies.TryGetValue( material, out var copy ) )
			return copy;

		copy = material.CreateCopy();
		copy.SetFeature( "F_TRANSLUCENT", 1 );

		return _copies[material] = copy;
	}

	public void Apply( ModelRenderer renderer, bool translucent )
	{
		var model = renderer.Model;
		var group = renderer.HasMaterialGroups ? renderer.MaterialGroup : null;

		if ( model == _model && group == _group && translucent == _translucent )
			return;

		_model = model;
		_group = group;
		_translucent = translucent;

		var materials = renderer.Materials;

		for ( var i = 0; i < _count; i++ )
			materials.SetOverride( i, null );

		_count = 0;

		if ( !translucent || model is null )
			return;

		var source = group is not null && model.GetMaterialGroupIndex( group ) >= 0 ? model.GetMaterials( group ) : model.Materials;

		foreach ( var material in source )
			materials.SetOverride( _count++, Get( material ) );
	}
}
