using GoldSrc.Studio;

namespace GoldSrc;

public sealed class TempEntRenderer : Component
{
	private readonly BoneOutput _boneOutput = new();
	private readonly Vector3[] _attachments = new Vector3[4];
	private readonly SpriteNextView _spriteNextView = new();
	private readonly TranslucentMaterials _translucentMaterials = new();

	private ModelRenderer _renderer;
	private Model _model;
	private EntityState _state;
	private LatchedVars _latched = new() { PrevController = new byte[4] };

	protected override void OnPreRender()
	{
		_boneOutput.UpdateBounds( _renderer as SkinnedModelRenderer );
	}

	public void Hide()
	{
		if ( _renderer is not null )
			_renderer.Enabled = false;

		_spriteNextView.Hide();
	}

	protected override void OnDestroy() => _spriteNextView.Destroy();

	public void Draw( Client client, TempEnt temp )
	{
		var model = temp.Model;

		if ( model != _model )
		{
			if ( _renderer is not null && _renderer is SkinnedModelRenderer != model is StudioModel )
			{
				_renderer.Destroy();
				_renderer = null;
			}

			_model = model;

			_renderer ??= model is StudioModel ? AddComponent<SkinnedModelRenderer>() : AddComponent<ModelRenderer>();
			_renderer.Model = model is SpriteModel ? client.SpriteQuad : model.RenderModel;
			_renderer.MaterialOverride = null;

			WorldScale = Vector3.One;

			GameObject.Tags.Set( Client.FirstViewTag, model is SpriteModel );
		}

		var blend = temp.RenderMode == RenderMode.Normal ? 255 : (int)temp.RenderAmt;

		_renderer.Enabled = client.WorldLoaded && blend > 0 && _renderer.Model is not null;

		if ( !_renderer.Enabled || model is not SpriteModel )
			_spriteNextView.Hide();

		if ( !_renderer.Enabled )
			return;

		_renderer.Attributes.SetCombo( "D_RENDER_MODE", (int)temp.RenderMode );

		var translucent = TranslucentMaterials.IsTranslucent( temp.RenderMode );
		var drawn = true;

		if ( model is SpriteModel sprite )
		{
			var state = new SpriteState
			{
				Origin = temp.Origin,
				Angles = temp.Angles,
				Scale = temp.Scale,
				Frame = temp.Frame,
				RenderMode = temp.RenderMode,
				RenderFx = temp.RenderFx,
				RenderAmt = temp.RenderAmt,
				RenderColor = temp.RenderColor
			};

			_spriteNextView.Draw( client, sprite, state, blend * 0.003921569f );

			_renderer.Enabled = SpriteDraw.DrawModel( Scene.Camera, sprite, _renderer, state, blend * 0.003921569f );
			translucent = true;
		}
		else if ( model is StudioModel studio )
		{
			drawn = DrawStudio( client, studio.File, temp, blend );
		}

		_translucentMaterials.Apply( _renderer, model is SpriteModel ? RenderMode.Normal : temp.RenderMode );

		if ( _renderer.SceneObject is not { } sceneObject )
			return;

		if ( model is StudioModel )
			sceneObject.RenderingEnabled = drawn;

		sceneObject.Flags.IsTranslucent = translucent;
		sceneObject.Flags.IsOpaque = !translucent;
		sceneObject.Flags.WantsPrePass = !translucent;
	}

	private bool DrawStudio( Client client, File header, TempEnt temp, int blend )
	{
		var renderer = (SkinnedModelRenderer)_renderer;
		var angles = temp.Angles;

		_state.Sequence = 0;
		_state.Frame = temp.Frame;
		_state.FrameRate = temp.FrameRate;
		_state.AnimTime = 0f;
		_state.Origin = temp.Origin;
		_state.Angles = angles;

		_latched.PrevOrigin = temp.Origin;
		_latched.PrevAngles = angles;

		WorldPosition = temp.Origin;
		WorldRotation = Edict.ToRotation( new Vector3( -angles.x, angles.y, angles.z ) );

		if ( !client.StudioCheckBBox( header, ref _state, temp.Origin, WorldTransform ) )
			return false;

		var light = client.StudioDynamicLight( (Effects)temp.Effects, temp.RenderFx, 0, temp.Origin, header.Header.Flags );

		light.Apply( renderer.Attributes );

		client.StudioEntityLight( 0, temp.Origin, _attachments, renderer.Attributes );

		renderer.Attributes.Set( "Blend", blend / 255f );
		renderer.Attributes.Set( "RenderColor", new Vector3( (byte)(int)temp.RenderColor.x, (byte)(int)temp.RenderColor.y, (byte)(int)temp.RenderColor.z ) );

		client.BoneSetup.SetupBones( header, ref _state, ref _latched, client.ClientTime, Client.StudioInterpolation );

		BoneOutput.SetBody( header, renderer, temp.Body, temp.Skin );

		_boneOutput.Apply( client, header, renderer, WorldTransform, _attachments );

		return true;
	}
}
