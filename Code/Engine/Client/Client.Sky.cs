using System;

namespace GoldSrc;

partial class Client
{
	private const string SkyDirectory = "gfx/env";
	private const string SkyTexturePrefix = "sky";
	private const string DefaultSky = "desert";
	private const string SceneExtension = ".scene";

	private GameObject _sky;

	private void ClearSky()
	{
		if ( !_sky.IsValid() )
			return;

		_sky.Enabled = false;
		_sky.Destroy();
		_sky = null;
	}

	private void LoadSky()
	{
		ClearSky();

		if ( !Array.Exists( WorldFile.TextureNames, x => x is not null && x.StartsWith( SkyTexturePrefix, StringComparison.Ordinal ) ) )
			return;

		var name = _moveVars.SkyName ?? "";
		var scene = LoadSkyScene( name );

		if ( scene is null )
		{
			Con.Printf( $"R_LoadSkys: Couldn't load {SkyDirectory}/{name}rt.tga\n" );

			if ( name == DefaultSky )
				return;

			_moveVars.SkyName = DefaultSky;

			scene = LoadSkyScene( DefaultSky );

			if ( scene is null )
			{
				Con.Printf( $"R_LoadSkys: Couldn't load {SkyDirectory}/{DefaultSky}rt.tga\n" );
				return;
			}
		}

		_sky = new GameObject( true, "sky" ) { NetworkMode = NetworkMode.Never, Flags = GameObjectFlags.DontDestroyOnLoad };
		_sky.AddComponent<Skybox3D>().SkyboxScene = scene;
	}

	private static SceneFile LoadSkyScene( string name )
	{
		if ( Addons.LoadSky( SkyDirectory, name ) is { } scene )
			return scene;

		if ( Server.FindMountPath( $"{SkyDirectory}/{name}", SceneExtension ) is { } path )
			return SceneFile.Load( $"{path}{SceneExtension}" );

		return Server.UsingFacepunchMount ? Facepunch.FacepunchSky.Load( name ) : null;
	}
}
