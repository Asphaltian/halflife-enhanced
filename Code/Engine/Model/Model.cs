namespace GoldSrc;

public enum ModelType
{
	Brush,
	Sprite,
	Alias,
	Studio
}

public abstract class Model
{
	public abstract ModelType Type { get; }
	public string Name { get; init; }
	public Vector3 Mins { get; init; }
	public Vector3 Maxs { get; init; }
	private readonly Sandbox.Model _renderModel;
	private readonly List<Material> _materials = [];

	public Sandbox.Model RenderModel
	{
		get => _renderModel;
		init
		{
			_renderModel = value;
			KeepMaterials( value, _materials );
		}
	}

	private static void KeepMaterials( Sandbox.Model model, List<Material> materials )
	{
		if ( model is null || model.IsError )
			return;

		materials.AddRange( model.Materials );

		for ( var group = 0; group < model.MaterialGroupCount; group++ )
			materials.AddRange( model.GetMaterials( group ) );
	}
}

public sealed class StudioModel : Model
{
	public override ModelType Type => ModelType.Studio;
	public Studio.File File { get; init; }
}
