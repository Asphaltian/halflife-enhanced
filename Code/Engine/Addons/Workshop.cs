using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GoldSrc;

public static class Workshop
{
	public const string Directory = "addons";
	public const string CampaignType = "campaigns";
	public const string AssetsType = "assets";

	private const string ConfigFile = "cfg/workshop.txt";
	private const string PresetsFile = "cfg/workshop_presets.txt";
	private const string ScriptPattern = "*.csx";
	private const char DirectorySeparator = ';';
	private const float ScriptInterval = 1f;

	private static Dictionary<string, WorkshopItem> _items = new( StringComparer.OrdinalIgnoreCase );
	private static List<WorkshopItem> _library = [];
	private static List<WorkshopItem> _mounted = [];
	private static Dictionary<string, WorkshopItem> _serverItems = [];
	private static Dictionary<string, bool> _enabled = new( StringComparer.OrdinalIgnoreCase );
	private static List<string> _order = [];
	private static string _campaign;
	private static bool _launchingCampaign;
	private static bool _needsRemount;
	private static bool _refreshing;
	private static Dictionary<string, string> _scripts = [];
	private static Dictionary<string, string> _runningScripts = [];
	private static RealTimeSince _scriptTime;

	[ConVar( "workshop_addon_enable_by_default" )]
	public static float EnableByDefault { get; set; } = 1f;

	[ConVar( "workshop_prioritise_campaign_mount", Help = "Whether or not the campaign should be prioritized over existing content overrides that you have mounted." )]
	public static float PrioritiseCampaignMount { get; set; }

	[ConVar( "workshop_playing_campaign" )]
	public static float PlayingCampaign { get; set; }

	public static int Revision { get; private set; }

	public static int ScriptRevision { get; private set; }

	public static IEnumerable<WorkshopItem> Items => _items.Values;

	public static IEnumerable<WorkshopItem> Campaigns => _items.Values.Where( x => x.IsCampaign );

	public static IEnumerable<WorkshopItem> Assets => _order.Select( Find ).Where( x => x is not null );

	public static WorkshopItem CurrentCampaign => _campaign is null ? null : Find( _campaign );

	public static string MountedDirectories => string.Join( DirectorySeparator, _mounted.Select( x => $"{Directory}/{x.Key}" ) );

	public static WorkshopItem Find( string key ) => _items.GetValueOrDefault( key );

	public static void Init()
	{
		_library = [];
		_campaign = null;
		_launchingCampaign = false;

		PlayingCampaign = 0f;

		LoadConfig();
		FindItems( false );

		_ = RefreshSubscribed();
	}

	public static bool IsEnabled( string key ) => _enabled.TryGetValue( key, out var enabled ) ? enabled : EnableByDefault != 0f;

	public static void SetEnabled( string key, bool enabled )
	{
		if ( Find( key ) is not { IsCampaign: false, IsInstalled: true } )
		{
			_enabled.Remove( key );
			return;
		}

		if ( _enabled.TryGetValue( key, out var current ) && current == enabled )
			return;

		_enabled[key] = enabled;
		_needsRemount = true;

		SaveConfig();
	}

	public static void SetAllEnabled( bool enabled )
	{
		foreach ( var item in Assets.ToList() )
			SetEnabled( item.Key, enabled );
	}

	public static void MovePriority( string key, bool up )
	{
		var index = _order.IndexOf( key );
		var other = up ? index - 1 : index + 1;

		if ( index < 0 || other < 0 || other >= _order.Count )
			return;

		(_order[index], _order[other]) = (_order[other], _order[index]);

		_needsRemount = true;
		Revision++;

		SaveConfig();
	}

	private static KeyValues ReadPresets()
	{
		return (FileSystem.Data.FileExists( PresetsFile ) ? KeyValues.LoadFromText( FileSystem.Data.ReadAllText( PresetsFile ) ) : null) ?? new KeyValues( "Presets" );
	}

	private static void WritePresets( KeyValues presets ) => Server.WriteFile( PresetsFile, Encoding.UTF8.GetBytes( presets.SaveToText() ) );

	public static IEnumerable<(string Name, int Enabled)> Presets => ReadPresets().Keys.Select( x => (x.Name, x.Keys.Count( y => y.Value != "0" )) );

	public static void SavePreset( string name )
	{
		DeletePreset( name );

		var presets = ReadPresets();
		var preset = new KeyValues( name );

		foreach ( var key in _order )
			preset.SetInt( key, IsEnabled( key ) ? 1 : 0 );

		presets.AddSubKey( preset );

		WritePresets( presets );
	}

	public static void LoadPreset( string name )
	{
		if ( ReadPresets().FindKey( name ) is not { } preset )
			return;

		var keys = preset.Keys.Select( x => x.Name ).Where( x => _order.Contains( x, StringComparer.OrdinalIgnoreCase ) ).ToList();

		_order = [.. keys, .. _order.Except( keys, StringComparer.OrdinalIgnoreCase )];

		foreach ( var key in _order )
			_enabled[key] = preset.GetInt( key ) != 0;

		_needsRemount = true;
		Revision++;

		SaveConfig();
	}

	public static void DeletePreset( string name )
	{
		var presets = ReadPresets();

		if ( presets.FindKey( name ) is not { } preset )
			return;

		presets.RemoveSubKey( preset );

		WritePresets( presets );
	}

	public static bool LaunchCampaign( string key, bool loadMap )
	{
		if ( _campaign == key && _launchingCampaign )
			return true;

		if ( Find( key ) is not { IsCampaign: true, IsInstalled: true } item )
			return false;

		if ( item.StartMap.Any( x => !char.IsAsciiLetterOrDigit( x ) && x != '_' ) )
		{
			Con.Printf( $"Couldn't start campaign as it had a naughty map name: {item.StartMap}\n" );
			return false;
		}

		_campaign = key;
		_launchingCampaign = true;
		_needsRemount = true;

		PlayingCampaign = 1f;

		if ( loadMap )
		{
			Cmd.AddText( "disconnect\n" );
			Cmd.AddText( "maxplayers 1\n" );
			Cmd.AddText( "deathmatch 0\n" );
			Cmd.AddText( $"map {item.StartMap}\n" );
		}

		return true;
	}

	public static void HostMap()
	{
		if ( !_launchingCampaign )
			ClearCampaign();

		_launchingCampaign = false;

		RemountAll();
	}

	public static bool LoadCampaign( string key )
	{
		if ( key is null )
		{
			ClearCampaign();
		}
		else if ( !LaunchCampaign( key, false ) )
		{
			Con.Printf( $"[WorkshopSaveLoad] Failed to launch campaign: {key}\n" );
			return false;
		}

		_launchingCampaign = false;

		RemountAll();

		return true;
	}

	private static void ClearCampaign()
	{
		if ( _campaign is null )
			return;

		_campaign = null;
		_needsRemount = true;

		PlayingCampaign = 0f;
	}

	public static void RemountAll()
	{
		if ( Networking.IsClient )
			return;

		if ( _needsRemount )
		{
			_needsRemount = false;

			var items = Assets.Where( x => x.IsInstalled && IsEnabled( x.Key ) ).ToList();

			if ( CurrentCampaign is { IsInstalled: true } campaign )
				items.Insert( PrioritiseCampaignMount != 0f ? 0 : items.Count, campaign );

			Mount( items );
		}

		LoadScripts();
	}

	private static void Mount( List<WorkshopItem> items )
	{
		foreach ( var item in items )
			Con.DPrintf( $"Mounting workshop item {item.Title} ({item.Key})\n" );

		_mounted = items;

		Addons.Mount( items.Select( x => x.Addon ) );
	}

	public static async Task MountServerDirectories( string directories, CancellationToken token )
	{
		var prefix = $"{Directory}/";
		var keys = directories.Split( DirectorySeparator ).Where( x => x.StartsWith( prefix, StringComparison.Ordinal ) ).Select( x => x[prefix.Length..] ).ToList();
		var ids = keys.Select( x => ulong.TryParse( x, out var id ) ? id : 0 ).Where( x => x != 0 ).ToList();
		var details = new Dictionary<string, Storage.QueryItem>();

		if ( ids.Count > 0 )
		{
			_ = Client.SetProgressBarStatusText( "#GameUI_VerifyingAndDownloading" );

			foreach ( var item in (await new Storage.Query { FileIds = ids }.RunAll( token )).Items.Where( IsWorkshopItem ) )
				details[item.Id.ToString()] = item;
		}

		var items = new List<WorkshopItem>();

		foreach ( var key in keys )
		{
			var item = details.TryGetValue( key, out var file ) ? await FindServerItem( file, token ) : Find( key );

			if ( item is { IsInstalled: true } )
				items.Add( item );
			else
				Con.Printf( $"Couldn't mount {prefix}{key}, which the server is using\n" );
		}

		token.ThrowIfCancellationRequested();

		if ( items.Select( x => x.Addon ).SequenceEqual( Addons.Mounted ) )
			return;

		_needsRemount = true;

		Mount( items );
	}

	private static async Task<WorkshopItem> FindServerItem( Storage.QueryItem details, CancellationToken token )
	{
		var key = details.Id.ToString();

		foreach ( var known in new[] { Find( key ), _serverItems.GetValueOrDefault( key ) } )
		{
			if ( known is { IsInstalled: true, Details: { } file } && file.Updated == details.Updated )
				return known;
		}

		if ( !Storage.IsInstalled( details.Id ) )
		{
			if ( Client.AllowDownload == 0f )
			{
				Con.DPrintf( "Download refused, cl_allow_download is 0\n" );
				return null;
			}

			_ = Client.SetProgressBarStatusText( $"Downloading file '{details.Title}'" );
		}

		if ( await details.Install( token ) is not { } entry )
			return null;

		return _serverItems[key] = new WorkshopItem( details, entry.Files );
	}

	public static void CheckScripts()
	{
		if ( _scriptTime < ScriptInterval || Networking.IsClient )
			return;

		_scriptTime = 0f;

		var local = _mounted.Where( x => x.Details is null && x.Addon.Scripts.Any() ).ToList();

		if ( local.Count == 0 )
			return;

		foreach ( var item in local )
			item.Addon.FindScripts();

		var scripts = new Dictionary<string, string>();

		foreach ( var item in local )
			AddScripts( item, scripts );

		var known = _scripts.Where( x => local.Any( item => x.Key.StartsWith( ScriptPath( item, "" ), StringComparison.Ordinal ) ) );

		if ( known.Count() == scripts.Count && known.All( x => scripts.GetValueOrDefault( x.Key ) == x.Value ) )
			return;

		Con.Printf( "[CWorkshop] Reloading scripts\n" );

		LoadScripts();
	}

	private static void AddScripts( WorkshopItem item, Dictionary<string, string> scripts )
	{
		foreach ( var file in item.Addon.Scripts )
			scripts[ScriptPath( item, file )] = item.Addon.ReadText( file );
	}

	private static void LoadScripts()
	{
		var scripts = new Dictionary<string, string>( StringComparer.Ordinal );
		var hidden = _items.Values.Where( x => x.IsInstalled && !_mounted.Exists( item => item.Key == x.Key ) ).Select( x => ScriptPath( x, "" ) ).ToList();

		foreach ( var file in FileSystem.Mounted.FindFile( "/", ScriptPattern, true ) )
		{
			var path = Addon.Normalize( file ).ToLowerInvariant();

			if ( !hidden.Exists( x => path.StartsWith( x, StringComparison.Ordinal ) ) )
				scripts[path] = FileSystem.Mounted.ReadAllText( file );
		}

		foreach ( var item in _mounted )
			AddScripts( item, scripts );

		_scripts = new Dictionary<string, string>( scripts );
		ScriptRevision++;

		while ( true )
		{
			ScriptSystem.FileLoadResult result;

			try
			{
				result = Game.Scripting.LoadFiles( scripts );
			}
			catch ( InvalidOperationException )
			{
				Con.Printf( "Add-on scripts won't load until you restart, s&box keeps the last server's scripts\n" );
				return;
			}

			if ( result.Success )
			{
				_runningScripts = scripts;
				return;
			}

			foreach ( var error in result.Diagnostics )
				Con.Printf( $"{error}\n" );

			var broken = result.Diagnostics.Select( x => x.FilePath ).Where( scripts.ContainsKey ).Distinct().ToList();

			if ( result.Published || broken.Count == 0 )
				return;

			foreach ( var file in broken )
			{
				if ( _runningScripts.TryGetValue( file, out var running ) && running != scripts[file] )
					scripts[file] = running;
				else
					scripts.Remove( file );
			}
		}
	}

	private static string ScriptPath( WorkshopItem item, string file ) => $"{Directory}/{item.Key}/{file}".ToLowerInvariant();

	private static void FindItems( bool complete )
	{
		var items = new Dictionary<string, WorkshopItem>( StringComparer.OrdinalIgnoreCase );

		foreach ( var item in _library )
			items[item.Key] = item;

		foreach ( var fileSystem in new[] { FileSystem.Mounted, FileSystem.Data } )
		{
			if ( !fileSystem.DirectoryExists( Directory ) )
				continue;

			foreach ( var name in fileSystem.FindDirectory( Directory ) )
				items[name] = new WorkshopItem( name, fileSystem.CreateSubSystem( $"{Directory}/{name}" ) );
		}

		_items = items;

		if ( complete )
			_order.RemoveAll( x => Find( x ) is not { IsCampaign: false } );

		foreach ( var item in _items.Values.Where( x => !x.IsCampaign && !_order.Contains( x.Key, StringComparer.OrdinalIgnoreCase ) ) )
			_order.Insert( 0, item.Key );

		_needsRemount = true;
		Revision++;
	}

	private static async Task RefreshSubscribed()
	{
		if ( _refreshing )
			return;

		_refreshing = true;

		try
		{
			Con.DPrintf( "[CWorkshop] Querying for subscribed files...\n" );

			var subscribed = await new Storage.Query { SubscribedOnly = true }.RunAll();
			var installed = await new Storage.Query { InstalledOnly = true }.RunAll();

			var details = subscribed.Items.Concat( installed.Items ).Where( IsWorkshopItem ).DistinctBy( x => x.Id ).Where( IsInLibrary ).ToList();

			Con.DPrintf( $"Subscribed item count: {details.Count( x => Storage.IsSubscribed( x.Id ) )}\n" );

			_library = details.Select( x => Find( x.Id.ToString() ) is { Details: { } known } item && known.Updated == x.Updated ? item : new WorkshopItem( x, null ) ).ToList();

			FindItems( !subscribed.Failed && !installed.Failed );

			foreach ( var item in _library.Where( x => !x.IsInstalled ).ToList() )
			{
				Con.DPrintf( $"Subscribed to item: {item.Title} ({item.Id})\n" );

				await Install( item.Details );
			}

			SaveConfig();
		}
		finally
		{
			_refreshing = false;
		}
	}

	private static bool IsInLibrary( Storage.QueryItem item )
	{
		return Storage.IsSubscribed( item.Id ) || item.Tags.Contains( CampaignType ) || _enabled.ContainsKey( item.Id.ToString() );
	}

	private static async Task<WorkshopItem> Install( Storage.QueryItem details )
	{
		if ( await details.Install() is not { } entry )
			return null;

		var item = new WorkshopItem( details, entry.Files );

		_library = [.. _library.Where( x => x.Key != item.Key ), item];

		FindItems( false );

		return item;
	}

	public static async Task<WorkshopItem> Download( Storage.QueryItem details )
	{
		if ( await Install( details ) is not { } item )
			return null;

		SetEnabled( item.Key, true );

		return item;
	}

	public static bool IsWorkshopItem( Storage.QueryItem item )
	{
		return !item.Banned && item.PackageIdent == Game.Ident && (item.Tags.Contains( CampaignType ) || item.Tags.Contains( AssetsType ));
	}

	private static void LoadConfig()
	{
		_order = [];
		_enabled.Clear();

		if ( !FileSystem.Data.FileExists( ConfigFile ) )
			return;

		foreach ( var key in KeyValues.LoadFromText( FileSystem.Data.ReadAllText( ConfigFile ) )?.Keys ?? [] )
		{
			_order.Add( key.Name );
			_enabled[key.Name] = key.Value != "0";
		}
	}

	private static void SaveConfig()
	{
		var keys = new KeyValues( "AddonInfo" );

		foreach ( var key in _order )
			keys.SetInt( key, IsEnabled( key ) ? 1 : 0 );

		Server.WriteFile( ConfigFile, Encoding.UTF8.GetBytes( keys.SaveToText() ) );
	}

	[ConCmd( "workshop_refresh_subscribed", Help = "Force a refresh of all our subscribed items" )]
	private static void RefreshCommand() => _ = RefreshSubscribed();

	[ConCmd( "workshop_remount_all", Help = "Remount all workshop content" )]
	private static void RemountCommand()
	{
		FindLocal();
		RemountAll();
	}

	public static void FindLocal() => FindItems( false );

	[ConCmd( "workshop_unmount_all", Help = "Unmount all workshop content" )]
	private static void UnmountCommand() => Mount( [] );

	[ConCmd( "workshop_dump" )]
	private static void DumpCommand()
	{
		Con.Printf( $"[CWorkshop] m_bLaunchingWorkshopCampaign: {(_launchingCampaign ? "true" : "false")}\n" );
		Con.Printf( $"[CWorkshop] m_bNeedsRemount: {(_needsRemount ? "true" : "false")}\n" );
		Con.Printf( $"[CWorkshop] m_ulCurrentWorkshopCampaign: {_campaign ?? "0"}\n" );
		Con.Printf( "[CWorkshop] Mounted Addons:\n" );

		foreach ( var addon in Addons.Mounted )
			Con.Printf( $"\t{addon.Name}\n" );
	}
}
