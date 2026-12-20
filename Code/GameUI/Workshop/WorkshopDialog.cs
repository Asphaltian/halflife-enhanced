using System;

namespace GoldSrc.GameUI;

public sealed class WorkshopDialog : PropertyDialog
{
	private const int DefaultSize = 640;
	private const int MinimumWide = 340;
	private const int MinimumTall = 320;

	private readonly WorkshopCampaignsPage _campaigns;
	private readonly WorkshopSubscribedPage _subscribed;
	private readonly WorkshopBrowsePage _browse;
	private readonly WorkshopMyUploadsPage _uploads;
	private readonly List<(Button Button, int X, PropertyPage[] Pages)> _pageButtons = [];

	private LoadGameDialog _loadGameDialog;
	private WorkshopPresetsDialog _presetsDialog;

	private static string WorkshopUrl => $"https://steamcommunity.com/workshop/browse/?appid=590830&requiredtags[]={Uri.EscapeDataString( Game.Ident )}";

	public WorkshopDialog( Vgui vgui, Panel parent ) : base( vgui, parent, "WorkshopDialog" )
	{
		SetHdProportional( true );
		SetDeleteSelfOnClose( true );
		SetBounds( 0, 0, Scaled( DefaultSize ), Scaled( DefaultSize ) );
		SetMinimumSize( Scaled( MinimumWide ), Scaled( MinimumTall ) );
		SetSizeable( true );
		SetTitle( "#GameUI_Workshop_Title" );

		Workshop.FindLocal();

		_campaigns = new WorkshopCampaignsPage( this );
		_subscribed = new WorkshopSubscribedPage( this );
		_browse = new WorkshopBrowsePage( this );
		_uploads = new WorkshopMyUploadsPage( this );

		AddPage( _campaigns, "#GameUI_Workshop_Campaigns" );
		AddPage( _subscribed, "#GameUI_Workshop_Subscribed" );
		AddPage( _browse, "#GameUI_Workshop_Browse" );
		AddPage( _uploads, "#GameUI_Workshop_MyUploads" );

		AddPageButton( "BrowseButton", "#GameUI_Workshop_Browse", "Browse", 8, 72, _campaigns, _subscribed );
		AddPageButton( "LoadButton", "#GameUI_Workshop_LoadGame", "LoadWorkshopSave", 88, 96, _campaigns );
		AddPageButton( "EnableAllButton", "#GameUI_Workshop_EnableAll", "EnableAll", 88, 96, _subscribed );
		AddPageButton( "DisableAllButton", "#GameUI_Workshop_DisableAll", "DisableAll", 192, 96, _subscribed );
		AddPageButton( "PresetsButton", "#GameUI_Workshop_Presets", "Presets", 296, 96, _subscribed );
		AddPageButton( "OpenWorkshopButton", "#GameUI_Workshop_ViewOnWorkshop", "OpenWorkshop", 8, 168, _browse );
		AddPageButton( "NewItemButton", "#GameUI_Workshop_NewAddon", "NewItem", 8, 88, _uploads );

		SetOKButtonVisible( false );
		SetOKButtonText( "#GameUI_Workshop_CloseTab" );
		SetCancelButtonText( "#GameUI_Close" );
	}

	private void AddPageButton( string name, string text, string command, int x, int wide, params PropertyPage[] pages )
	{
		var button = new Button( Vgui, this, name, text );

		button.SetCommand( command );
		button.SetSize( Scaled( wide ), Scaled( 24 ) );

		_pageButtons.Add( (button, x, pages) );
	}

	public static void OpenMenu( Menu menu )
	{
		var (x, y) = menu.Vgui.Input.CursorPos;
		var surface = menu.Vgui.Surface;

		menu.SetVisible( true );
		menu.RequestFocus();
		menu.InvalidateLayout( true );

		if ( surface.ScreenTall - menu.Tall <= y )
			y -= menu.Tall;

		if ( surface.ScreenWide - menu.Wide <= x )
			x -= menu.Wide;

		menu.SetPos( x, y );
	}

	public void EditItem( Storage.QueryItem details )
	{
		for ( var i = 0; i < PropertySheet.NumPages; i++ )
		{
			if ( PropertySheet.GetPage( i ) is WorkshopUploaderPage page && page.Id == details.Id )
			{
				PropertySheet.SetActivePage( page );
				return;
			}
		}

		AddUploader( new WorkshopUploaderPage( this, details ), details.Title );
	}

	private void AddUploader( WorkshopUploaderPage page, string title )
	{
		AddPage( page, title );

		PropertySheet.SetActivePage( page );
	}

	public override void Close()
	{
		_loadGameDialog?.Close();
		_presetsDialog?.Close();

		base.Close();
	}

	public override void OnMessage( Message message, Panel from )
	{
		if ( message.Name == "PageChanged" )
		{
			InvalidateLayout();
			return;
		}

		base.OnMessage( message, from );
	}

	public override void OnCommand( string command )
	{
		switch ( command )
		{
			case "OK" when PropertySheet.ActivePage is WorkshopUploaderPage page:
				PropertySheet.DeletePage( page );
				PropertySheet.SetActivePage( _uploads );
				break;

			case "Browse":
				PropertySheet.SetActivePage( _browse );
				break;

			case "OpenWorkshop":
				Game.Overlay.OpenUrl( WorkshopUrl );
				break;

			case "LoadWorkshopSave":
				if ( _loadGameDialog is not { Deleted: false } )
				{
					_loadGameDialog = new LoadGameDialog( Vgui, this, true );

					BasePanel.PositionDialog( _loadGameDialog );
				}

				_loadGameDialog.Activate();
				break;

			case "EnableAll":
				_subscribed.SetAllEnabled( true );
				break;

			case "DisableAll":
				_subscribed.SetAllEnabled( false );
				break;

			case "Presets":
				if ( _presetsDialog is not { Deleted: false } )
				{
					_presetsDialog = new WorkshopPresetsDialog( Vgui, this );

					BasePanel.PositionDialog( _presetsDialog );
				}

				_presetsDialog.Activate();
				break;

			case "NewItem":
				AddUploader( new WorkshopUploaderPage( this, null ), "#GameUI_Workshop_NewAddon" );
				break;

			default:
				base.OnCommand( command );
				break;
		}
	}

	public override void PerformLayout()
	{
		var uploader = PropertySheet.ActivePage is WorkshopUploaderPage;

		if ( uploader )
			SetSize( Scaled( DefaultSize ), Scaled( DefaultSize ) );

		if ( IsSizeable == uploader )
			SetSizeable( !uploader );

		SetOKButtonVisible( uploader );

		base.PerformLayout();

		var (clientX, clientY, _, clientTall) = GetClientArea();

		foreach ( var (button, x, pages) in _pageButtons )
		{
			button.SetVisible( pages.Contains( PropertySheet.ActivePage ) );
			button.SetPos( clientX + Scaled( x ), clientY + clientTall - Scaled( 28 ) );
		}
	}
}
