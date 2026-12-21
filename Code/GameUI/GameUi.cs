namespace GoldSrc.GameUI;

public sealed class GameUi
{
	private readonly Panel _root;
	private readonly BasePanel _staticPanel;

	private int _screenWide;
	private int _screenTall;

	private const int MaxConnectCommandLength = 128;
	private const int UnsettledFrames = 2;

	private GameServerItem _connectedServer;

	private LoadingDialog _loadingDialog;

	public Vgui Vgui { get; } = new();

	public Taskbar Taskbar { get; }

	public bool LevelLoaded { get; private set; }

	public bool Multiplayer { get; private set; }

	public IReadOnlyList<HudDraw> Draws => Vgui.Surface.Draws;

	public CursorCode Cursor => Vgui.Surface.Cursor;

	public GameUi( int screenWide, int screenTall )
	{
		_screenWide = screenWide;
		_screenTall = screenTall;

		Vgui.SetScreenSize( screenWide, screenTall );

		_root = new Panel( Vgui, null, null );
		_root.SetBounds( 0, 0, screenWide, screenTall );
		_root.SetPaintBackgroundEnabled( false );

		Vgui.Surface.EmbeddedPanel = _root;

		_staticPanel = new BasePanel( this );
		_staticPanel.SetBounds( 0, 0, 400, 300 );
		_staticPanel.SetPaintBorderEnabled( false );
		_staticPanel.SetPaintBackgroundEnabled( true );
		_staticPanel.SetPaintEnabled( false );
		_staticPanel.SetVisible( true );
		_staticPanel.MouseInputEnabled = false;
		_staticPanel.SetKeyBoardInputEnabled( false );
		_staticPanel.SetParent( _root );

		Taskbar = new Taskbar( this, _staticPanel );
		Taskbar.SetVisible( false );

		_staticPanel.SetBackgroundRenderState( BackgroundState.Menu );
	}

	public void Start( GameUi previous, bool activated, bool levelLoaded, bool multiplayer )
	{
		Taskbar.SetVisible( true );

		if ( previous is null )
			Taskbar.OnCommand( "OpenOptionsDialog" );
		else
			Taskbar.RestoreState( previous.Taskbar );

		for ( var i = 0; i < UnsettledFrames; i++ )
			RunFrame( _screenWide, _screenTall, levelLoaded, multiplayer );

		if ( previous is null )
			Taskbar.CloseOptionsDialog();

		if ( activated )
			ActivateGameUI();
		else
			HideGameUI();

		if ( previous is not null )
			RestoreFrom( previous );
	}

	public void ShowFatalError( string text )
	{
		_staticPanel.SetVisible( false );

		new FatalErrorBox( Vgui, text, _root ).DoModal( _root );
	}

	private sealed class FatalErrorBox( Vgui vgui, string text, Panel parent ) : MessageBox( vgui, "Fatal Error", text, parent )
	{
		public override void Close()
		{
			base.Close();

			Game.Close();
		}
	}

	public void ActivateGameUI()
	{
		_staticPanel.SetVisible( true );

		Taskbar.SetVisible( true );
		Taskbar.OnGameUIActivated();
	}

	public void HideGameUI()
	{
		_staticPanel.SetVisible( false );

		Taskbar.OnGameUIHidden();
	}

	public void ConnectToServer( string game, GameServerItem server )
	{
		if ( !game.Equals( "valve", System.StringComparison.OrdinalIgnoreCase ) )
			Client.ClientCmd( "mp3 stop" );

		var command = Cvar.GetString( "ui_cmd_on_connect" );

		if ( command.Length > MaxConnectCommandLength )
			command = command[..MaxConnectCommandLength];

		if ( command.Length > 2 )
		{
			Client.ClientCmd( command );
			Client.ClientCmd( "ui_cmd_on_connect 0" );
		}

		Client.Current?.HideGameUi();

		_connectedServer = server;

		if ( server is not null )
			ServerBrowserDialog.Instance?.OnConnectToGame( server );
	}

	public void DisconnectFromServer()
	{
		Client.Current?.ActivateGameUi();

		_connectedServer = null;

		ServerBrowserDialog.Instance?.OnDisconnectFromGame();
	}

	public GameServerItem ConnectedServer => _connectedServer;

	public int ScreenWide => _screenWide;

	public int ScreenTall => _screenTall;

	private void RestoreFrom( GameUi previous )
	{
		_connectedServer = previous._connectedServer;

		Taskbar.RestoreGameMenu( previous.Taskbar );

		foreach ( var command in previous.Taskbar.OpenDialogCommands() )
			Taskbar.OnCommand( command );

		_staticPanel.SetBackgroundRenderState( previous._staticPanel.BackgroundRenderState );

		if ( previous.CurrentLoadingDialog is not { } dialog )
			return;

		_loadingDialog = new LoadingDialog( Vgui, _staticPanel );
		_loadingDialog.RestoreFrom( dialog );
	}

	public void LoadingStarted( string resourceType, string resourceName )
	{
		_staticPanel.SetBackgroundRenderState( resourceType.Equals( "transition", System.StringComparison.OrdinalIgnoreCase ) ? BackgroundState.Transition : BackgroundState.Loading );
	}

	public void LoadingFinished( string resourceType, string resourceName )
	{
		_staticPanel.SetBackgroundRenderState( BackgroundState.Menu );

		Client.Current?.HideGameUi();
	}

	private LoadingDialog CurrentLoadingDialog => _loadingDialog is { Deleted: false } ? _loadingDialog : null;

	public void StartProgressBar( string progressType, int progressSteps )
	{
		if ( CurrentLoadingDialog is null )
			_loadingDialog = new LoadingDialog( Vgui, _staticPanel );

		_staticPanel.SetBackgroundRenderState( BackgroundState.Loading );

		_loadingDialog.SetProgressRange( 0, progressSteps );
		_loadingDialog.SetProgressPoint( 0 );
		_loadingDialog.Open();
	}

	public bool ContinueProgressBar( int progressPoint )
	{
		if ( CurrentLoadingDialog is not { } dialog )
			return false;

		dialog.SetProgressPoint( progressPoint );

		return true;
	}

	public void StopProgressBar( bool error, string failureReason, string extendedReason )
	{
		if ( CurrentLoadingDialog is null && error )
			_loadingDialog = new LoadingDialog( Vgui, _staticPanel );

		if ( CurrentLoadingDialog is not { } dialog )
			return;

		if ( !error )
		{
			dialog.Close();

			_loadingDialog = null;
		}
		else
		{
			dialog.DisplayGenericError( failureReason, extendedReason );
		}

		_staticPanel.SetBackgroundRenderState( BackgroundState.Menu );
	}

	public void SetSecondaryProgressBar( float progress ) => CurrentLoadingDialog?.SetSecondaryProgress( progress );

	public void SetSecondaryProgressBarText( string statusText ) => CurrentLoadingDialog?.SetSecondaryProgressText( statusText );

	public bool SetProgressBarStatusText( string statusText )
	{
		if ( CurrentLoadingDialog is not { } dialog )
			return false;

		dialog.SetStatusText( statusText );

		return true;
	}

	public void RunFrame( int screenWide, int screenTall, bool levelLoaded, bool multiplayer )
	{
		LevelLoaded = levelLoaded;
		Multiplayer = multiplayer;

		var surface = Vgui.Surface;

		surface.ClearDraws();

		_staticPanel.SetSize( screenWide, screenTall );

		Taskbar.RunFrame();

		if ( surface.RestrictedPanel is not null )
			surface.PaintTraverse( _staticPanel );

		Vgui.RunFrame();
	}

	public void Frame( int screenWide, int screenTall, Vector2 screenOrigin, bool levelLoaded, bool multiplayer, Vector2 cursor )
	{
		Vgui.Input.ScreenOrigin = screenOrigin;
		Vgui.Input.InternalCursorMoved( (int)(cursor.x - screenOrigin.x), (int)(cursor.y - screenOrigin.y) );

		RunFrame( screenWide, screenTall, levelLoaded, multiplayer );

		Vgui.Surface.PaintTraverse( _root );
	}

	public void MousePressed( MouseCode code ) => Vgui.Input.InternalMousePressed( code );

	public void MouseDoublePressed( MouseCode code ) => Vgui.Input.InternalMouseDoublePressed( code );

	public void MouseReleased( MouseCode code ) => Vgui.Input.InternalMouseReleased( code );

	public void MouseWheeled( int delta ) => Vgui.Input.InternalMouseWheeled( delta );

	public void KeyCodePressed( KeyCode code ) => Vgui.Input.InternalKeyCodePressed( code );

	public void KeyCodeTyped( KeyCode code ) => Vgui.Input.InternalKeyCodeTyped( code );

	public void KeyTyped( char character ) => Vgui.Input.InternalKeyTyped( character );

	public void KeyCodeReleased( KeyCode code ) => Vgui.Input.InternalKeyCodeReleased( code );
}
