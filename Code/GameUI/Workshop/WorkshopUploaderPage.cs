using System;

namespace GoldSrc.GameUI;

public sealed class WorkshopUploaderPage : PropertyPage
{
	private const int PageWide = 624;
	private const int PageTall = 548;
	private const int FolderLines = 8;

	private static readonly (string Name, string Type)[] Types =
	[
		("#GameUI_Workshop_Upload_Campaign", Workshop.CampaignType),
		("#GameUI_Workshop_Upload_Content", Workshop.AssetsType)
	];

	private static readonly (string Name, Storage.Visibility Visibility)[] Visibilities =
	[
		("#GameUI_Workshop_Upload_Visibility_Public", Storage.Visibility.Public),
		("#GameUI_Workshop_Upload_Visibility_FriendsOnly", Storage.Visibility.FriendsOnly),
		("#GameUI_Workshop_Upload_Visibility_Private", Storage.Visibility.Private),
		("#GameUI_Workshop_Upload_Visibility_Unlisted", Storage.Visibility.Unlisted)
	];

	private readonly WorkshopImagePanel _image;
	private readonly Button _browseImageButton;
	private readonly TextEntry _title;
	private readonly TextEntry _description;
	private readonly ComboBox _type;
	private readonly ComboBox _visibility;
	private readonly TextEntry _startMap;
	private readonly ComboBox _content;
	private readonly Button _contentButton;
	private readonly Button _uploadButton;

	private WorkshopUpload _upload;
	private Menu _imageMenu;

	public ulong Id { get; private set; }

	private string Type => Types[Math.Max( _type.GetActiveItem(), 0 )].Type;

	public WorkshopUploaderPage( WorkshopDialog dialog, Storage.QueryItem details ) : base( dialog.Vgui, dialog, "WorkshopUploaderPage" )
	{
		SetSize( Scaled( PageWide ), Scaled( PageTall ) );

		_image = new WorkshopImagePanel( Vgui, this, "PreviewImage" );
		_browseImageButton = new Button( Vgui, this, "BrowseImage", "#GameUI_Workshop_Upload_Browse" );
		_title = new TextEntry( Vgui, this, "Title" );
		_description = new TextEntry( Vgui, this, "Description" );
		_type = new ComboBox( Vgui, this, "AddonType", Types.Length, false );
		_visibility = new ComboBox( Vgui, this, "Visibility", Visibilities.Length, false );
		_startMap = new TextEntry( Vgui, this, "StartingMap" );
		_content = new ComboBox( Vgui, this, "Content", FolderLines, true );
		_contentButton = new Button( Vgui, this, "BrowseContentFolder", "#GameUI_Workshop_CreateFolder" );
		_uploadButton = new Button( Vgui, this, "UploadButton", "#GameUI_Workshop_Upload_Upload" );

		_description.SetMultiline( true );
		_description.SetCatchEnterKey( true );
		_description.SetVerticalScrollbar( true );

		foreach ( var (name, _) in Types )
			_type.AddItem( name );

		foreach ( var (name, _) in Visibilities )
			_visibility.AddItem( name );

		FillFolders();

		LoadControlSettings( "Resource/WorkshopUploaderPage.res" );

		_type.ActivateItemByRow( Array.FindIndex( Types, x => x.Type == Workshop.AssetsType ) );
		_visibility.ActivateItemByRow( Array.FindIndex( Visibilities, x => x.Visibility == Storage.Visibility.Private ) );

		if ( details is not null )
			SetDetails( details );

		UpdateControls();
	}

	private void SetDetails( Storage.QueryItem details )
	{
		Id = details.Id;

		if ( WorkshopUpload.FindFolder( Id ) is { } folder )
		{
			_content.SetText( folder );

			SetFolder( folder );
		}

		_title.SetText( details.Title );
		_description.SetText( details.Description );
		_visibility.ActivateItemByRow( Array.FindIndex( Visibilities, x => (int)x.Visibility == details.Visibility ) );
		_type.ActivateItemByRow( Array.FindIndex( Types, x => details.Tags.Contains( x.Type ) ) );

		if ( details.KeyValues.GetValueOrDefault( WorkshopItem.StartMapKey ) is { } startMap )
			_startMap.SetText( startMap );

		_image.Texture ??= new WorkshopItem( details, null ).LoadPreview();
	}

	private void FillFolders()
	{
		_content.DeleteAllItems();

		foreach ( var folder in WorkshopUpload.Folders )
			_content.AddItem( folder );
	}

	private void SetFolder( string folder )
	{
		_upload = WorkshopUpload.Load( folder );

		if ( Id == 0 )
			Id = _upload.Id;

		_title.SetText( _upload.Title );
		_description.SetText( _upload.Description );
		_startMap.SetText( _upload.StartMap );
		_type.ActivateItemByRow( Array.FindIndex( Types, x => x.Type == (_upload.StartMap.Length > 0 ? Workshop.CampaignType : Workshop.AssetsType) ) );
		_image.Texture = _upload.LoadImage();
	}

	private void OnContentChanged()
	{
		var folder = _content.Text.Trim();

		if ( _upload is not null && _upload.Folder == folder )
			return;

		_upload = null;

		if ( WorkshopUpload.IsFolder( folder ) )
			SetFolder( folder );
	}

	private void UpdateControls()
	{
		var campaign = Type == Workshop.CampaignType;
		var startMap = _startMap.Text.Trim();

		_startMap.SetEnabled( campaign );
		_browseImageButton.SetEnabled( _upload is not null );

		_contentButton.SetText( _upload is null ? "#GameUI_Workshop_CreateFolder" : "#GameUI_Workshop_CopyPath" );
		_contentButton.SetEnabled( _upload is not null || WorkshopUpload.IsValidName( _content.Text.Trim() ) );

		_uploadButton.SetText( Id == 0 ? "#GameUI_Workshop_Upload_Upload" : "#GameUI_Workshop_Upload_Update" );
		_uploadButton.SetEnabled( _upload is { Image: not null }
			&& _title.Text.Trim().Length > 0
			&& _description.Text.Trim().Length > 0
			&& (!campaign || (startMap.Length > 0 && startMap.All( x => char.IsAsciiLetterOrDigit( x ) || x == '_' ))) );
	}

	private void OpenImageMenu()
	{
		_imageMenu?.Delete();
		_imageMenu = new Menu( Vgui, this, "ImageMenu" );

		foreach ( var image in _upload.Images )
			_imageMenu.AddMenuItem( image, image, new Message( "ImageSelected" ) { Text = image }, this );

		if ( _imageMenu.ItemCount == 0 )
		{
			_imageMenu.AddMenuItem( "NoImages", "#GameUI_Workshop_NoImages", "", this );
			_imageMenu.SetItemEnabled( "NoImages", false );
		}

		WorkshopDialog.OpenMenu( _imageMenu );
	}

	private void Upload()
	{
		_upload.Id = Id;
		_upload.Title = _title.Text.Trim();
		_upload.Description = _description.Text.Trim();
		_upload.StartMap = _startMap.Text.Trim();
		_upload.Visibility = Visibilities[Math.Max( _visibility.GetActiveItem(), 0 )].Visibility;

		_upload.Publish( Type, id =>
		{
			Id = id;

			if ( !Deleted )
				UpdateControls();
		} );
	}

	public override void OnMessage( Message message, Panel from )
	{
		switch ( message.Name )
		{
			case "TextChanged":
				if ( message.Panel == _content )
					OnContentChanged();

				UpdateControls();
				break;

			case "ImageSelected":
				_upload.Image = message.Text;
				_image.Texture = _upload.LoadImage();
				UpdateControls();
				break;

			default:
				base.OnMessage( message, from );
				break;
		}
	}

	public override void OnCommand( string command )
	{
		switch ( command )
		{
			case "BrowseImage":
				OpenImageMenu();
				break;

			case "BrowseContentFolder" when _upload is null:
				WorkshopUpload.CreateFolder( _content.Text.Trim() );
				Workshop.FindLocal();
				FillFolders();
				OnContentChanged();
				UpdateControls();
				break;

			case "BrowseContentFolder":
				Vgui.SetClipboardText( WorkshopUpload.GetFullPath( _upload.Folder ) );
				break;

			case "DoUpload":
				Upload();
				break;

			default:
				base.OnCommand( command );
				break;
		}
	}
}
