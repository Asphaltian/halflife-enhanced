namespace GoldSrc.GameUI;

public sealed class WorkshopPresetsDialog : Frame
{
	private const int DialogWide = 336;
	private const int DialogTall = 120;
	private const int ComboLines = 8;

	private readonly ComboBox _name;
	private readonly Button _saveButton;
	private readonly Button _loadButton;
	private readonly Button _deleteButton;

	private string PresetName => _name.Text.Trim();

	public WorkshopPresetsDialog( Vgui vgui, Panel parent ) : base( vgui, parent, "WorkshopPresetsDialog" )
	{
		SetHdProportional( true );
		SetDeleteSelfOnClose( true );
		SetBounds( 0, 0, Scaled( DialogWide ), Scaled( DialogTall ) );
		SetSizeable( false );
		SetTitle( "#GameUI_Workshop_Presets" );

		_ = new Label( vgui, this, "PresetNameLabel", "#GameUI_Workshop_PresetName" );
		_name = new ComboBox( vgui, this, "PresetName", ComboLines, true );
		_saveButton = new Button( vgui, this, "SavePreset", "#GameUI_Save" );
		_loadButton = new Button( vgui, this, "LoadPreset", "#GameUI_Load" );
		_deleteButton = new Button( vgui, this, "DeletePreset", "#GameUI_Workshop_Delete" );

		LoadControlSettings( "Resource/WorkshopPresetsDialog.res" );

		FillPresets();
	}

	private void FillPresets()
	{
		_name.DeleteAllItems();

		foreach ( var (name, _) in Workshop.Presets )
			_name.AddItem( name );

		UpdateButtons();
	}

	private void UpdateButtons()
	{
		var known = Workshop.Presets.Any( x => x.Name == PresetName );

		_saveButton.SetEnabled( PresetName.Length > 0 );
		_loadButton.SetEnabled( known );
		_deleteButton.SetEnabled( known );
	}

	public override void OnMessage( Message message, Panel from )
	{
		if ( message.Name == "TextChanged" )
		{
			UpdateButtons();
			return;
		}

		base.OnMessage( message, from );
	}

	public override void OnCommand( string command )
	{
		switch ( command )
		{
			case "SavePreset":
				Workshop.SavePreset( PresetName );
				FillPresets();
				break;

			case "LoadPreset":
				Workshop.LoadPreset( PresetName );
				break;

			case "DeletePreset":
				Workshop.DeletePreset( PresetName );
				FillPresets();
				break;

			default:
				base.OnCommand( command );
				break;
		}
	}
}
