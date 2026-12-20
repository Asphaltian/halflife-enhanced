using System;

namespace GoldSrc.GameUI;

public sealed class MissingCampaignDialog : QueryBox
{
	private readonly ulong _id;

	private MissingCampaignDialog( Vgui vgui, ulong id, Panel parent ) : base( vgui, "#GameUI_Workshop_MissingCampaign_Title", "#GameUI_Workshop_MissingCampaign_Desc", parent )
	{
		_id = id;

		SetOKButtonText( "#GameUI_Workshop_ViewOnWorkshop" );
		SetCancelButtonText( "#GameUI_Close" );
	}

	public static void Open( Vgui vgui, string campaign, Panel parent )
	{
		var dialog = ulong.TryParse( campaign, out var id )
			? new MissingCampaignDialog( vgui, id, parent )
			: new MessageBox( vgui, "#GameUI_Workshop_MissingCampaign_Title", vgui.Localize( "#GameUI_Workshop_MissingCampaign_Folder" ).Replace( "%folder%", $"{Workshop.Directory}/{campaign}" ), parent );

		dialog.DoModal( parent );
	}

	public override void OnCommand( string command )
	{
		if ( command.Equals( "OK", StringComparison.OrdinalIgnoreCase ) )
			Game.Overlay.ViewWorkshopItem( (long)_id, true );

		base.OnCommand( command );
	}
}
