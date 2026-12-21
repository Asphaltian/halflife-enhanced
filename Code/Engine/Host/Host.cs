using System;
using System.Threading.Tasks;
using System.Text;

namespace GoldSrc;

public static partial class Host
{
	private const int MaxMapCommandLength = 54;
	private const int MaxSaveSlotDigits = 5;
	private const int MaxSaveSlot = 12;
	private const string MenuScene = "scenes/menu.scene";
	private const string GameScene = "scenes/game.scene";

	private static bool _bound;
	private static int _loading;
	private static int _loadingEpoch;
	private static string _deferredCommand;

	public static bool Loading => _loading > 0;

	public static int BeginLoading()
	{
		_loading++;

		return _loadingEpoch;
	}

	public static void EndLoading( int epoch )
	{
		if ( epoch == _loadingEpoch )
			_loading--;
	}

	public static void ResetLoading()
	{
		_loading = 0;
		_loadingEpoch++;
		_deferredCommand = null;
	}

	private static bool DeferWhileLoading( params string[] arguments )
	{
		if ( !Loading )
			return false;

		_deferredCommand = string.Join( ' ', arguments.Where( x => x is not null ).Select( x => $"\"{x}\"" ) );

		return true;
	}

	[ConVar( "developer" )]
	public static float Developer { get; set; }

	public static void Hotloaded()
	{
		_bound = false;

		Cmd.Hotloaded();
	}

	public static void Frame()
	{
		if ( !_bound && !Application.IsDedicatedServer )
		{
			_bound = true;

			if ( Client.PlayerName == Client.DefaultPlayerName )
				Client.PlayerName = Encoding.Latin1.GetString( Encoding.UTF8.GetBytes( Sandbox.Utility.Steam.PersonaName ) );
		}

		if ( _deferredCommand is { } command )
		{
			_deferredCommand = null;

			Cmd.AddText( $"{command}\n" );
		}

		Cmd.Execute();

		if ( Server.Current is { Active: true } )
			Workshop.CheckScripts();
	}

	public static void DisconnectCommand()
	{
		if ( !DeferWhileLoading( "disconnect" ) )
			Disconnect();
	}

	public static void Disconnect()
	{
		Client.Current?.Disconnect();
		Server.Current?.ShutdownServer();
		Client.Current?.ActivateGameUi();

		if ( !Game.IsOnMenu && !Application.IsDedicatedServer )
			ChangeScene( MenuScene );
	}

	private static async Task EnterGameScene()
	{
		if ( !Game.IsOnMenu )
			return;

		ChangeScene( GameScene );

		if ( Client.Current is not { } client )
			return;

		await client.UpdateScreenPresented();
		await client.UpdateScreenPresented();
	}

	private static void ChangeScene( string scene )
	{
		var options = new SceneLoadOptions { ShowLoadingScreen = false };

		if ( options.SetScene( scene ) )
			Game.ActiveScene.Load( options );
	}

	[ConCmd( "setmaster" )]
	public static void SetMaster( params string[] arguments )
	{
		if ( Server.Current is not { Active: true } )
		{
			Con.Printf( "Usage:\nSetmaster unavailable, start a server first.\n" );
			return;
		}

		if ( arguments.Length is < 1 or > 4 )
			Con.Printf( "Usage:\nSetmaster <enable | disable>\n" );
	}

	public static void MaxPlayers( params string[] arguments )
	{
		if ( Server.Current is not { } server )
			return;

		if ( arguments.Length != 1 )
		{
			Con.Printf( $"\"maxplayers\" is \"{server.MaxClients}\"\n" );
			return;
		}

		if ( server.Active )
		{
			Con.Printf( "maxplayers cannot be changed while a server is running.\n" );
			return;
		}

		var count = Math.Max( Common.Atoi( arguments[0] ), 1 );

		if ( count > Server.MaxClientsLimit )
		{
			Con.Printf( $"\"maxplayers\" set to \"{Server.MaxClientsLimit}\"\n" );

			count = Server.MaxClientsLimit;
		}

		server.MaxClients = count;

		Cvar.SetValue( "deathmatch", count == 1 ? 0f : 1f );
	}

	public static void MapCommand( string mapName = null )
	{
		if ( Server.Current is not { } server )
			return;

		if ( mapName is null )
		{
			Con.Printf( "map <levelname> : changes server to specified map\n" );
			return;
		}

		if ( mapName.Length > MaxMapCommandLength )
		{
			Con.Printf( "map change failed: command string is too long.\n" );
			return;
		}

		if ( !DeferWhileLoading( "map", mapName ) )
			_ = MapCommand( server, mapName );
	}

	private static async Task MapCommand( Server server, string mapName )
	{
		var loading = BeginLoading();

		try
		{
			var client = Client.Current;

			client?.Disconnect();

			if ( server.GameDll is null )
				server.InitializeGameDll();

			if ( mapName.Length > 4 && mapName.EndsWith( ".bsp", StringComparison.OrdinalIgnoreCase ) )
				mapName = mapName[..^4];

			if ( client is not null )
			{
				client.LoadingStarted( "level", mapName );

				await client.UpdateScreenPresented();
				await client.UpdateScreenPresented();
			}

			await Server.MountContent();

			Workshop.HostMap();

			if ( !Server.IsMapValid( mapName ) )
			{
				Con.Printf( $"map change failed: '{mapName}' not found on server.\n" );
				return;
			}

			await EnterGameScene();

			await Client.StartProgressBar( "Server", 24 );
			await Client.SetProgressBarStatusText( "#GameUI_StartingServer" );
			await Client.ContinueProgressBar( 1 );

			await Map( server, mapName, false, shutdown: true );

			await Client.ContinueProgressBar( 11 );
		}
		finally
		{
			EndLoading( loading );
		}
	}

	[ConCmd( "save" )]
	public static void SaveGame( string saveName = null )
	{
		var server = Server.Current;
		if ( server is null || !server.IsValidSave() )
			return;

		if ( saveName is null )
		{
			Con.Printf( "save <savename> : save a game\n" );
			return;
		}

		if ( saveName.StartsWith( '/' ) || saveName.Contains( ".." ) || saveName.Contains( ':' ) || saveName.Contains( '\\' ) )
		{
			Con.Printf( $"Couldn't open {saveName} (contains illegal characters).\n" );
			return;
		}

		if ( SaveFileBase( saveName ) is not { } fileBase )
		{
			Con.Printf( $"Couldn't open {saveName} (wrong file extension, must be .sav)\n" );
			return;
		}

		server.SaveGame( fileBase, server.SaveGameComment() );

		ClientDll.Loaded?.Engine.HudMessage( "GAMESAVED" );
	}

	private static string SaveFileBase( string saveName )
	{
		var extension = saveName.LastIndexOf( '.' );

		if ( extension < 0 )
			return saveName;

		return saveName[(extension + 1)..].Equals( "sav", StringComparison.OrdinalIgnoreCase ) ? saveName[..extension] : null;
	}

	[ConCmd( "autosave" )]
	public static void AutoSave()
	{
		if ( Server.Current is { } server && server.IsValidSave() )
			server.SaveGame( "autosave", server.SaveGameComment() );
	}

	[ConCmd( "load" )]
	public static void LoadGame( string saveName = null )
	{
		var server = Server.Current;
		if ( server is null )
			return;

		if ( saveName is null )
		{
			Con.Printf( "load <savename> : load a game\n" );
			return;
		}

		if ( DeferWhileLoading( "load", saveName ) )
			return;

		if ( !Load( server, saveName ) )
			Con.Printf( "Error loading saved game\n" );
	}

	[ConCmd( "reload" )]
	public static void Reload()
	{
		var server = Server.Current;
		if ( server is null || !server.Active || Client.Current is { DemoPlayback: true } || DeferWhileLoading( "reload" ) )
			return;

		var mapName = server.Name;

		server.ClearGameState();

		if ( server.LatestSaveGame() is not { } saveName || !Load( server, saveName ) )
			_ = Map( server, mapName, false, false, shutdown: true, disconnect: true );
	}

	private static bool Load( Server server, string saveName )
	{
		if ( string.IsNullOrEmpty( saveName ) )
			return false;

		if ( saveName.Contains( ".." ) )
		{
			Con.Printf( "Relative pathnames are not allowed.\n" );
			return false;
		}

		if ( saveName[0] == '_' )
		{
			var digits = 0;

			while ( digits < MaxSaveSlotDigits && digits + 1 < saveName.Length && char.IsAsciiDigit( saveName[digits + 1] ) )
				digits++;

			var slot = Common.Atoi( saveName.Substring( 1, digits ) );

			if ( slot < 1 || slot > MaxSaveSlot )
				return false;

			saveName = $"Half-Life-{slot}";
		}

		if ( server.GameDll is null )
			server.InitializeGameDll();

		if ( SaveFileBase( saveName ) is not { } fileBase || server.LoadGame( fileBase ) is not { } header )
			return false;

		server.InactivateClients();

		Client.Current?.BeginLoadingPlaque();

		Cvar.SetValue( "deathmatch", 0f );
		Cvar.SetValue( "coop", 0f );

		server.MaxClients = 1;

		Cvar.SetValue( "maxplayers", 1f );

		_ = Map( server, header.MapName, true, shutdown: true, disconnect: true );

		return true;
	}

	[ConCmd( "restart" )]
	public static void Restart()
	{
		if ( Server.Current is not { Active: true } server || Client.Current is { DemoPlayback: true } || DeferWhileLoading( "restart" ) )
			return;

		Client.Current?.HostRestart();

		server.InactivateClients();
		server.ServerDeactivate();

		_ = Map( server, server.Name, false );
	}

	[ConCmd( "changelevel2" )]
	public static void ChangeLevel2( string levelName = null, string startSpot = null )
	{
		if ( levelName is null )
		{
			Con.Printf( "changelevel2 <levelname> : continue game on a new level in the unit\n" );
			return;
		}

		if ( !DeferWhileLoading( "changelevel2", levelName, startSpot ) )
			_ = Server.Current?.ChangeLevel2( levelName, startSpot );
	}

	[ConCmd( "changelevel" )]
	public static void ChangeLevel( string levelName = null, string startSpot = null )
	{
		if ( levelName is null )
		{
			Con.Printf( "changelevel <levelname> : continue game on a new level\n" );
			return;
		}

		if ( Server.Current is not { Active: true } server || Client.Current is { DemoPlayback: true } )
		{
			Con.Printf( "Only the server may changelevel\n" );
			return;
		}

		if ( !Server.IsMapValid( levelName ) )
		{
			Con.Printf( $"changelevel failed: '{levelName}' not found on server.\n" );
			return;
		}

		if ( DeferWhileLoading( "changelevel", levelName, startSpot ) )
			return;

		Client.Current?.BeginLoadingPlaque();

		server.InactivateClients();
		server.ServerDeactivate();

		_ = Map( server, levelName, false, false, startSpot );
	}

	private static async Task Map( Server server, string mapName, bool loadGame, bool clearGameState = true, string startSpot = null, bool shutdown = false, bool disconnect = false )
	{
		var loading = BeginLoading();

		try
		{
			var client = Client.Current;

			if ( client is not null )
				await client.LoadingPlaquePresented();

			if ( disconnect )
				client?.Disconnect();

			if ( shutdown )
				server.ShutdownServer();

			await EnterGameScene();

			client?.ClearMemory();

			if ( !loadGame && clearGameState )
				server.ClearGameState();

			if ( !await server.SpawnServer( mapName, startSpot ) )
			{
				client?.EndLoadingPlaque();
				return;
			}

			await Client.ContinueProgressBar( 7 );

			if ( loadGame )
			{
				if ( !server.LoadGamestate( mapName, true ) )
					server.LoadEntities();

				server.SetLoadGame();

				await server.ActivateServer( false );
			}
			else
			{
				server.LoadEntities();

				await server.ActivateServer( true );
			}

			server.LinkUserMessages();

			if ( shutdown && client is { Dedicated: false } )
				client.Connect();
		}
		finally
		{
			EndLoading( loading );
		}
	}

	[ConCmd( "god", ConVarFlags.Cheat )]
	public static void God()
	{
		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "god", [] );
			return;
		}

		var server = Server.Current;

		if ( server.Deathmatch )
			return;

		var player = server.HostPlayer;

		player.EntityFlags ^= EntityFlags.GodMode;

		server.ClientPrintf( (player.EntityFlags & EntityFlags.GodMode) == EntityFlags.GodMode ? "godmode ON\n" : "godmode OFF\n" );
	}

	[ConCmd( "notarget" )]
	public static void NoTarget()
	{
		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "notarget", [] );
			return;
		}

		var server = Server.Current;

		if ( server.Deathmatch )
			return;

		var player = server.HostPlayer;

		player.EntityFlags ^= EntityFlags.NoTarget;

		server.ClientPrintf( (player.EntityFlags & EntityFlags.NoTarget) == EntityFlags.NoTarget ? "notarget ON\n" : "notarget OFF\n" );
	}

	[ConCmd( "fly" )]
	public static void Fly()
	{
		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "fly", [] );
			return;
		}

		var server = Server.Current;

		if ( server.Deathmatch )
			return;

		var player = server.HostPlayer;

		if ( player.MoveType != MoveType.Fly )
		{
			player.MoveType = MoveType.Fly;
			server.ClientPrintf( "flymode ON\n" );
			return;
		}

		player.MoveType = MoveType.Walk;
		server.ClientPrintf( "flymode OFF\n" );
	}

	[ConCmd( "kill" )]
	public static void Kill()
	{
		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "kill", [] );
			return;
		}

		var server = Server.Current;
		var player = server.HostPlayer;

		if ( player.Health <= 0f )
		{
			server.ClientPrintf( "Can't suicide -- already dead!\n" );
			return;
		}

		if ( server.HostClient is { Active: true, Connected: true, Spawned: true } )
		{
			server.Globals.Time = (float)server.Time;
			server.GameDll.ClientKill( player );
			return;
		}

		server.ClientPrintf( "Can't kill yourself -- you're not connected!\n" );
	}

	[ConCmd( "echo" )]
	public static void Echo( params string[] arguments )
	{
		Con.Printf( string.Concat( arguments.Select( argument => $"{argument} " ) ) );
		Con.Printf( "\n" );
	}

	[ConCmd( "setinfo" )]
	public static void SetInfo( params string[] arguments )
	{
		if ( arguments.Length == 0 )
		{
			Info.Print( Client.UserInfoString() );
			return;
		}

		if ( arguments.Length != 2 )
		{
			Con.Printf( "usage: setinfo [ <key> <value> ]\n" );
			return;
		}

		if ( !Cmd.FromClient )
		{
			Client.SetUserInfoKey( arguments[0], arguments[1] );
			Cmd.ForwardToServer( "setinfo", arguments );
			return;
		}

		Server.Current.SetUserInfo( arguments[0], arguments[1] );
	}

	private static string ReadInfoToken( string info, ref int position )
	{
		var start = position;

		while ( position < info.Length && info[position] != '\\' )
			position++;

		return info[start..position];
	}

	[ConCmd( "fullinfo" )]
	public static void FullInfo( params string[] arguments )
	{
		if ( arguments.Length != 1 )
		{
			Con.Printf( "fullinfo <complete info string>\n" );
			return;
		}

		var info = arguments[0];
		var position = info.StartsWith( '\\' ) ? 1 : 0;

		while ( position < info.Length )
		{
			var key = ReadInfoToken( info, ref position );

			if ( position >= info.Length )
			{
				Con.Printf( "MISSING VALUE\n" );
				return;
			}

			position++;

			var value = ReadInfoToken( info, ref position );

			if ( position < info.Length )
				position++;

			if ( !Cmd.FromClient )
			{
				Client.SetUserInfoKey( key, value );
				Cmd.ForwardToServer( "fullinfo", arguments );
				return;
			}

			Server.Current.SetUserInfo( key, value );
		}
	}

	[ConCmd( "shutdownserver" )]
	public static void ShutdownServerCommand()
	{
		if ( Client.Current is { Dedicated: false } client )
			client.Disconnect();

		if ( Server.Current is { Active: true } server )
			server.ShutdownServer();
	}

	[ConCmd( "pause" )]
	public static void Pause()
	{
		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "pause", [] );
			return;
		}

		Server.Current.TogglePause();
	}

	[ConCmd( "setpause" )]
	public static void SetPause()
	{
		if ( Client.Current is not { HasLevelName: true } )
			return;

		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "setpause", [] );
			return;
		}

		Server.Current.SetPause( true );
	}

	[ConCmd( "unpause" )]
	public static void Unpause()
	{
		if ( Client.Current is not { HasLevelName: true } )
			return;

		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "unpause", [] );
			return;
		}

		Server.Current.SetPause( false );
	}

	[ConCmd( "noclip", ConVarFlags.Cheat )]
	public static void NoClip()
	{
		if ( !Cmd.FromClient )
		{
			Cmd.ForwardToServer( "noclip", [] );
			return;
		}

		var server = Server.Current;

		if ( server.Deathmatch )
			return;

		var player = server.HostPlayer;

		if ( player.MoveType != MoveType.NoClip )
		{
			player.MoveType = MoveType.NoClip;
			server.ClientPrintf( "noclip ON\n" );
			return;
		}

		player.MoveType = MoveType.Walk;
		player.OldOrigin = player.Origin;
		server.ClientPrintf( "noclip OFF\n" );

		if ( server.TestEntityPosition( player ) is null )
			return;

		MathLib.AngleVectors( player.ViewAngle, out var forward, out var right, out var up );

		if ( !FindPassableSpace( server, player, forward, 1f )
			&& !FindPassableSpace( server, player, right, 1f )
			&& !FindPassableSpace( server, player, right, -1f )
			&& !FindPassableSpace( server, player, up, 1f )
			&& !FindPassableSpace( server, player, up, -1f )
			&& !FindPassableSpace( server, player, forward, -1f ) )
		{
			Con.DPrintf( "Can't find the world\n" );
		}

		player.Origin = player.OldOrigin;
	}

	private static bool FindPassableSpace( Server server, Edict edict, Vector3 direction, float step )
	{
		for ( var i = 0; i < 100; i++ )
		{
			edict.Origin += step * direction;

			if ( server.TestEntityPosition( edict ) is null )
			{
				edict.OldOrigin = edict.Origin;
				return true;
			}
		}

		return false;
	}
}
