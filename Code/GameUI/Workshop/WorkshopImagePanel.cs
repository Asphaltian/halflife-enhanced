using System;

namespace GoldSrc.GameUI;

public sealed class WorkshopImagePanel : Panel
{
	private Color32 _fillColor;

	public Texture Texture { get; set; }

	public Color32 DrawColor { get; set; } = new( 255, 255, 255, 255 );

	public WorkshopImagePanel( Vgui vgui, Panel parent, string name ) : base( vgui, parent, name )
	{
		MouseInputEnabled = false;
	}

	public override void ApplySettings( KeyValues settings )
	{
		_fillColor = GetSchemeColor( settings.GetString( "fillcolor" ) );

		if ( settings.GetString( "border" ) is { Length: > 0 } border )
			SetBorder( Vgui.Scheme.GetBorder( border ) );

		base.ApplySettings( settings );
	}

	public override void PaintBackground()
	{
		Vgui.Surface.DrawSetColor( _fillColor );
		Vgui.Surface.DrawFilledRect( 0, 0, Wide, Tall );

		if ( Texture is not { IsLoaded: true, Width: > 0, Height: > 0 } )
			return;

		var scale = Math.Min( (float)Wide / Texture.Width, (float)Tall / Texture.Height );
		var wide = (int)(Texture.Width * scale);
		var tall = (int)(Texture.Height * scale);
		var x = (Wide - wide) / 2;
		var y = (Tall - tall) / 2;

		Vgui.Surface.DrawSetColor( DrawColor );
		Vgui.Surface.DrawTexturedRect( Texture, x, y, x + wide, y + tall );
	}
}
