using System;

namespace GoldSrc;

public static class ModelCache
{
	private const int StudioId = 0x54534449;

	private static Dictionary<string, Model> _known = new( StringComparer.OrdinalIgnoreCase );

	public static void Clear()
	{
		foreach ( var model in _known.Values )
		{
			if ( model is StudioModel studio )
				studio.File.ReleaseSampler();

			if ( model is not BrushModel brush )
				continue;

			brush.Mesh?.Dispose();

			foreach ( var hull in brush.Hulls )
				hull.Dispose();
		}

		_known.Clear();

		Addons.ClearBrushModels();
	}

	public static void Add( Model model ) => _known[model.Name] = model;

	public static Model ForPlayer( string name ) => ForName( $"models/player/{name}/{name}.mdl" );

	public static Model ForName( string name )
	{
		if ( _known.TryGetValue( name, out var model ) )
			return model;

		model = Load( name );

		if ( model is not null )
			_known[name] = model;

		return model;
	}

	private static Model Load( string name )
	{
		var addon = Addons.Find( name, out var path );

		if ( addon is null && Server.UsingFacepunchMount && LoadMetadata( name ) is { } metadata )
			return metadata;

		if ( Server.LoadMountFile( name ) is not { } data )
			return null;

		var id = BitConverter.ToInt32( data );

		if ( id == SpriteModel.Id )
			return SpriteModel.Load( name, data, frame => addon is null ? Material.Load( $"{Server.GetMountPath( name )}/{frame}.vmat" ) : addon.LoadSpriteMaterial( path, frame ) );

		if ( id == StudioId && addon is not null && !addon.HasStudioFiles( path ) )
		{
			Con.Printf( $"{name} in {addon.Name} is missing its texture or sequence files\n" );

			addon.Hide( path );

			return Load( name );
		}

		if ( id == StudioId )
		{
			var renderModel = addon is null ? Sandbox.Model.Load( $"{Server.GetMountPath( name )}.vmdl" ) : addon.LoadStudioModel( path );

			return new StudioModel
			{
				Name = name,
				File = new Studio.File( name, data, Server.LoadMountFile, renderModel ),
				RenderModel = renderModel
			};
		}

		var models = BrushModel.Load( new Bsp.File( data ), name, Server.GetMountPath( name ) );

		foreach ( var brush in models )
			_known[brush.Name] = brush;

		return models[0];
	}

	private static Model LoadMetadata( string name )
	{
		if ( Server.ReadMetadata( name ) is not { } metadata )
			return null;

		if ( name.EndsWith( ".mdl", StringComparison.OrdinalIgnoreCase ) )
		{
			var renderModel = Sandbox.Model.Load( $"{Server.GetMountPath( name )}.vmdl" );

			var file = Studio.File.FromMetadata( name, metadata, renderModel );

			Facepunch.FacepunchMaterials.Add( renderModel, file );

			return new StudioModel
			{
				Name = name,
				File = file,
				RenderModel = renderModel
			};
		}

		if ( name.EndsWith( ".spr", StringComparison.OrdinalIgnoreCase ) )
			return SpriteModel.LoadMetadata( name, metadata, Server.GetMountPath( name ) );

		return null;
	}
}
