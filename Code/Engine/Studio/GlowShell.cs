using System;

namespace GoldSrc.Studio;

public sealed class GlowShell
{
	private const string ChromeSprite = "sprites/shellchrome.spr";
	private const double ScalePerAmount = 0.05;
	private const double ChromeDistance = 4000.0;
	private const double ChromeHeightRate = 0.33;

	[ConVar( "r_glowshellfreq" )]
	public static float Frequency { get; set; } = 2.2f;

	private static Dictionary<Material, Material> _materials = [];

	private readonly BoneOutput _boneOutput = new( true );
	private readonly Vector3[] _attachments = new Vector3[4];

	private SkinnedModelRenderer _renderer;
	private Sandbox.Model _model;
	private int _materialCount;

	public static void Clear() => _materials.Clear();

	private static Material FindMaterial( Material source )
	{
		if ( source is null )
			return null;

		if ( _materials.TryGetValue( source, out var material ) )
			return material;

		material = Facepunch.FacepunchMaterials.Find( source ).CreateCopy();

		material.Set( "Color", SpriteModel.FrameTexture( ChromeSprite, 0 ) );
		material.SetFeature( "F_TRANSLUCENT", 1 );
		material.SetFeature( "F_CHROME", 0 );
		material.SetFeature( "F_ADDITIVE", 0 );
		material.SetFeature( "F_MASKED", 0 );

		return _materials[source] = material;
	}

	public void Hide()
	{
		if ( _renderer is not null )
			_renderer.Enabled = false;
	}

	public void UpdateBounds() => _boneOutput.UpdateBounds( _renderer );

	public void Draw( Client client, File header, GameObject parent, Sandbox.Model model, in EntityState state, bool merge )
	{
		if ( _renderer is null )
		{
			var gameObject = new GameObject( true, "glow shell" ) { NetworkMode = NetworkMode.Never };

			gameObject.Flags |= GameObjectFlags.DontDestroyOnLoad;
			gameObject.SetParent( parent, false );

			_renderer = gameObject.AddComponent<SkinnedModelRenderer>();
			_renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
		}

		if ( model != _model )
		{
			_model = model;
			_renderer.Model = model;

			for ( var i = 0; i < _materialCount; i++ )
				_renderer.Materials.SetOverride( i, null );

			_materialCount = 0;

			foreach ( var material in model.Materials )
				_renderer.Materials.SetOverride( _materialCount++, FindMaterial( material ) );
		}

		_renderer.Enabled = true;

		BoneOutput.SetBody( header, _renderer, state.Body, state.Skin );

		var angle = Frequency * client.ClientTime;
		var attributes = _renderer.Attributes;

		attributes.SetCombo( "D_RENDER_MODE", (int)RenderMode.TransAdd );
		attributes.Set( "HasGlowShell", 1f );
		attributes.Set( "GlowShellScale", (float)(state.RenderAmt * ScalePerAmount) );
		attributes.Set( "GlowShellOrigin", new Vector3( (float)(Math.Cos( angle ) * ChromeDistance), (float)(Math.Sin( angle ) * ChromeDistance), (float)(Math.Cos( angle * ChromeHeightRate ) * ChromeDistance) ) );
		attributes.Set( "GlowShellColor", new Vector3( state.RenderColorR, state.RenderColorG, state.RenderColorB ) / 255f );

		_boneOutput.Apply( client, header, _renderer, parent.WorldTransform, _attachments, merge: merge );

		if ( _renderer.SceneObject is not { } sceneObject )
			return;

		sceneObject.Flags.IsTranslucent = true;
		sceneObject.Flags.IsOpaque = false;
		sceneObject.Flags.WantsPrePass = false;
	}
}
