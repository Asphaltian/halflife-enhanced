using System;
using System.Threading.Tasks;

namespace GoldSrc.GameUI;

public enum WorkshopItemLayout
{
	Grid,
	List,
	Browse,
	Edit
}

public sealed class WorkshopItemPanel : EditablePanel
{
	public const int GridSize = 140;

	private const int ListWide = 624;
	private const int ListTall = 80;

	private static readonly Color32 White = new( 255, 255, 255, 255 );
	private static readonly Color32 DownloadingColor = new( 100, 100, 100, 255 );

	private readonly WorkshopDialog _dialog;
	private readonly WorkshopItemLayout _layout;
	private readonly WorkshopImagePanel _image;
	private readonly WorkshopImagePanel _titleBacking;
	private readonly Label _title;
	private readonly Label _loading;
	private readonly Label _desc;
	private readonly Button _playButton;
	private readonly Button _editButton;
	private readonly CheckButton _checkButton;
	private readonly WorkshopArrowButton _upButton;
	private readonly WorkshopArrowButton _downButton;
	private readonly Border _defaultBorder;
	private readonly Border _brokenBorder;
	private readonly Border _selectedBorder;

	private WorkshopItem _item;
	private Menu _actionMenu;
	private bool _downloading;
	private bool _selected;

	public WorkshopItemPanel( WorkshopDialog dialog, Panel parent, WorkshopItem item, WorkshopItemLayout layout ) : base( dialog.Vgui, parent, "WorkshopItemPanel" )
	{
		_dialog = dialog;
		_layout = layout;
		_item = item;

		var grid = layout == WorkshopItemLayout.Grid;

		SetSize( Scaled( grid ? GridSize : ListWide ), Scaled( grid ? GridSize : ListTall ) );

		_image = new WorkshopImagePanel( Vgui, this, "WorkshopImagePanel" );
		_titleBacking = new WorkshopImagePanel( Vgui, this, "WorkshopTitleBacking" );
		_title = new Label( Vgui, this, "WorkshopItemTitle", item.Title ) { MouseInputEnabled = false };
		_loading = new Label( Vgui, this, "WorkshopItemLoading", "#GameUI_Workshop_Downloading" ) { MouseInputEnabled = false };
		_desc = new Label( Vgui, this, "WorkshopItemDesc", item.Description ) { MouseInputEnabled = false };
		_playButton = new Button( Vgui, this, "WorkshopPlayButton", "#GameUI_Workshop_Play" );
		_editButton = new Button( Vgui, this, "WorkshopEditButton", "#GameUI_Workshop_EditItem" );
		_checkButton = new CheckButton( Vgui, this, "WorkshopCheckButton", "#GameUI_Workshop_Enabled" );
		_upButton = new WorkshopArrowButton( Vgui, this, "UpButton", "resource/icon_up" );
		_downButton = new WorkshopArrowButton( Vgui, this, "DownButton", "resource/icon_down" );

		LoadControlSettings( grid ? "Resource/WorkshopItemPanel_Grid.res" : "Resource/WorkshopItemPanel_List.res" );

		_defaultBorder = Vgui.Scheme.GetBorder( "ButtonBorder" );
		_brokenBorder = CreateBorder( "255 0 0 196" );
		_selectedBorder = CreateBorder( "255 155 0 196" );

		_image.Texture = item.LoadPreview();

		Refresh();
	}

	private Border CreateBorder( string color )
	{
		var border = new KeyValues( "WorkshopBorder" );

		border.SetString( "inset", "0 0 1 1" );

		foreach ( var (name, offset) in new[] { ("Left", "0 1"), ("Right", "0 1"), ("Top", "1 1"), ("Bottom", "0 0") } )
		{
			var line = border.FindKey( name, true ).FindKey( "1", true );

			line.SetString( "color", color );
			line.SetString( "offset", offset );
		}

		return new Border( Vgui.Scheme, border );
	}

	public void Refresh()
	{
		var known = Workshop.Find( _item.Key );

		if ( known is not null )
			_item = known;

		var installed = _item.IsInstalled;
		var downloading = _layout != WorkshopItemLayout.Edit && !installed && (_downloading || known is not null);
		var untitled = _layout == WorkshopItemLayout.Grid && _image.Texture is null;

		_image.DrawColor = downloading ? DownloadingColor : White;
		_loading.SetVisible( downloading );
		_title.SetVisible( _layout != WorkshopItemLayout.Grid || (untitled && !downloading) );
		_titleBacking.SetVisible( _layout == WorkshopItemLayout.Grid && (untitled || downloading) );
		_desc.SetVisible( _layout != WorkshopItemLayout.Grid );

		_playButton.SetText( installed ? "#GameUI_Workshop_Play" : "#GameUI_Workshop_Download" );
		_playButton.SetVisible( _layout == WorkshopItemLayout.Browse && !downloading && (_item.IsCampaign || !installed) );
		_playButton.SetEnabled( !_item.IsBroken );

		_editButton.SetVisible( _layout == WorkshopItemLayout.Edit );

		_checkButton.SetVisible( _layout is WorkshopItemLayout.List or WorkshopItemLayout.Browse && installed && !_item.IsCampaign );

		if ( installed )
			_checkButton.SetSelected( Workshop.IsEnabled( _item.Key ) );

		_upButton.SetVisible( _layout == WorkshopItemLayout.List );
		_downButton.SetVisible( _layout == WorkshopItemLayout.List );

		UpdateBorder();
		SetEnabled( !downloading );
	}

	public void SetPriority( int index, int count )
	{
		_upButton.SetEnabled( index > 0 );
		_downButton.SetEnabled( index < count - 1 );
	}

	private void UpdateBorder()
	{
		if ( _selected )
			SetBorder( _selectedBorder );
		else
			SetBorder( _item.IsBroken ? _brokenBorder : _defaultBorder );
	}

	private void Select()
	{
		foreach ( var panel in Parent.Children.OfType<WorkshopItemPanel>() )
		{
			panel._selected = panel == this;
			panel.UpdateBorder();
		}
	}

	private void Launch()
	{
		if ( Workshop.LaunchCampaign( _item.Key, true ) )
			_dialog.Close();
	}

	private async Task Download()
	{
		_downloading = true;

		Refresh();

		var item = await Workshop.Download( _item.Details );

		_downloading = false;

		if ( Deleted )
			return;

		if ( item is null )
			new MessageBox( Vgui, "#GameUI_Workshop_DownloadFailed_Title", "#GameUI_Workshop_DownloadFailed_Desc", _dialog ).DoModal( _dialog );

		Refresh();
	}

	public override void OnMousePressed( MouseCode code )
	{
		if ( code == MouseCode.Right )
		{
			OpenActionMenu();
			return;
		}

		if ( code == MouseCode.Left && _layout == WorkshopItemLayout.Grid )
			Select();
	}

	public override void OnMouseDoublePressed( MouseCode code )
	{
		if ( code == MouseCode.Left && _layout == WorkshopItemLayout.Grid )
			Launch();
		else
			OnMousePressed( code );
	}

	private void OpenActionMenu()
	{
		_actionMenu?.Delete();
		_actionMenu = new Menu( Vgui, this, "ActionMenu" );

		AddMenuText( _item.Title );

		if ( _item.IsBroken )
			AddMenuText( "#GameUI_Workshop_BrokenItem" );

		if ( _item.IsCampaign && _item.IsInstalled )
			AddMenuCommand( "#GameUI_Workshop_Play", "play" );

		if ( _item.Id != 0 )
		{
			AddMenuCommand( "#GameUI_Workshop_ViewOnWorkshop", "view" );
			AddMenuCommand( "#GameUI_Workshop_CopyToClipboard", "copy" );
			AddMenuCommand( "#GameUI_Workshop_VoteUp", "view" );
			AddMenuCommand( "#GameUI_Workshop_VoteDown", "view" );
			AddMenuCommand( Storage.IsSubscribed( _item.Id ) ? "#GameUI_Workshop_Unsubscribe" : "#GameUI_Workshop_Subscribe", "view" );
		}
		else if ( WorkshopUpload.IsFolder( _item.Key ) )
		{
			AddMenuCommand( "#GameUI_Workshop_CopyPath", "copypath" );
		}

		_actionMenu.AddActionSignalTarget( this );

		WorkshopDialog.OpenMenu( _actionMenu );
	}

	private void AddMenuText( string text )
	{
		_actionMenu.AddMenuItem( text, text, "", this );
		_actionMenu.SetItemEnabled( text, false );
	}

	private void AddMenuCommand( string text, string command ) => _actionMenu.AddMenuItem( text, text, command, this );

	public override void OnCommand( string command )
	{
		switch ( command )
		{
			case "addon_enabled":
				Workshop.SetEnabled( _item.Key, _checkButton.IsSelected );
				break;

			case "addon_up":
				Workshop.MovePriority( _item.Key, true );
				break;

			case "addon_down":
				Workshop.MovePriority( _item.Key, false );
				break;

			case "play" when _item.IsInstalled:
				Launch();
				break;

			case "play":
				_ = Download();
				break;

			case "edit":
				_dialog.EditItem( _item.Details );
				break;

			case "view":
				Game.Overlay.ViewWorkshopItem( (long)_item.Id, true );
				break;

			case "copy":
				Vgui.SetClipboardText( _item.Details.WorkshopUrl );
				break;

			case "copypath":
				Vgui.SetClipboardText( WorkshopUpload.GetFullPath( _item.Key ) );
				break;

			default:
				base.OnCommand( command );
				break;
		}
	}
}

public sealed class WorkshopArrowButton( Vgui vgui, Panel parent, string name, string imageName ) : Button( vgui, parent, name, "" )
{
	private static readonly Color32 EnabledColor = new( 255, 255, 255, 255 );
	private static readonly Color32 DisabledColor = new( 255, 255, 255, 64 );

	private readonly Image _image = new BitmapImage( vgui.Surface.LoadImage( imageName ) );

	public override void SetEnabled( bool state )
	{
		base.SetEnabled( state );

		_image.Color = state ? EnabledColor : DisabledColor;
	}

	public override void ApplySchemeSettings()
	{
		base.ApplySchemeSettings();

		SetTextImageIndex( -1 );
		SetImageAtIndex( 0, _image, 0 );
	}
}
