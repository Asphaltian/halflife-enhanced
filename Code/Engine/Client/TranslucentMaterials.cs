using System;
using System.IO;

namespace GoldSrc;

public sealed class TranslucentMaterials
{
	private const string FacepunchBrushShader = "goldsrc_generic";
	private const int Translucent = 1;
	private const int Additive = 2;
	private const int NoFog = 4;

	private static Dictionary<(Material Material, int Features), Material> _copies = [];

	private Sandbox.Model _model;
	private RenderMode _renderMode;
	private (int Top, int Bottom) _colors;
	private int _count;

	public static void Clear() => _copies.Clear();

	public static bool IsTranslucent( RenderMode renderMode )
	{
		return renderMode is RenderMode.TransColor or RenderMode.TransTexture or RenderMode.Glow or RenderMode.TransAdd;
	}

	private static bool IsFacepunchBrush( Material material ) => Path.GetFileNameWithoutExtension( material.ShaderName ).Equals( FacepunchBrushShader, StringComparison.OrdinalIgnoreCase );

	private static int Features( Material material )
	{
		return (material.GetFeature( "F_TRANSLUCENT" ) != 0 ? Translucent : 0) | (IsFacepunchBrush( material ) && material.GetFeature( "F_ADDITIVE_BLEND" ) != 0 ? Additive : 0);
	}

	private static int Features( Material material, RenderMode renderMode )
	{
		if ( !IsFacepunchBrush( material ) )
			return IsTranslucent( renderMode ) ? Translucent : Features( material );

		return renderMode switch
		{
			RenderMode.Normal => 0,
			RenderMode.TransAdd => Translucent | Additive | NoFog,
			RenderMode.TransColor or RenderMode.TransTexture or RenderMode.Glow => Translucent | NoFog,
			_ => NoFog
		};
	}

	private static Material Get( Material source, RenderMode renderMode, Studio.File file, (int Top, int Bottom) colors )
	{
		if ( source is null )
			return null;

		var material = Facepunch.FacepunchMaterials.Find( source );

		if ( file is not null )
			material = PlayerSkins.Find( file, source, material, colors.Top, colors.Bottom );

		var features = Features( material, renderMode );

		if ( features == Features( material ) )
			return material == source ? null : material;

		if ( _copies.TryGetValue( (material, features), out var copy ) )
			return copy;

		copy = material.CreateCopy();
		copy.SetFeature( "F_TRANSLUCENT", (features & Translucent) != 0 ? 1 : 0 );

		if ( IsFacepunchBrush( material ) )
		{
			copy.SetFeature( "F_ADDITIVE_BLEND", (features & Additive) != 0 ? 1 : 0 );
			copy.Set( "g_bFogEnabled", (features & NoFog) == 0 );
		}

		return _copies[(material, features)] = copy;
	}

	public void Apply( ModelRenderer renderer, RenderMode renderMode, Studio.File file = null, (int Top, int Bottom) colors = default )
	{
		var model = renderer.Model;

		if ( model == _model && renderMode == _renderMode && colors == _colors )
			return;

		_model = model;
		_renderMode = renderMode;
		_colors = colors;

		var materials = renderer.Materials;

		for ( var i = 0; i < _count; i++ )
			materials.SetOverride( i, null );

		_count = 0;

		if ( model is null )
			return;

		foreach ( var material in model.Materials )
			materials.SetOverride( _count++, Get( material, renderMode, file, colors ) );
	}
}
