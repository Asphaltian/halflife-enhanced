using System;

namespace GoldSrc.GameUI;

public sealed class GameMenuLinkIcon( string fileName, SchemeFont font, SchemeFont sizeFont, Image text ) : Image
{
	private const float BoxScale = 0.8f;

	private Texture _texture;
	private int _builtFor = -1;
	private int _wide;
	private int _tall;
	private int _top;

	public override (int Wide, int Tall) GetSize()
	{
		Build();

		return (_wide, text.GetSize().Tall);
	}

	public override (int Wide, int Tall) GetContentSize() => GetSize();

	public override void Paint( Surface surface )
	{
		Build();

		if ( _texture is null )
			return;

		var x = X - font.Face.Padding;
		var y = Y + _top - font.Face.Padding;

		surface.DrawSetColor( Color );
		surface.DrawTexturedRect( _texture, x, y, x + _texture.Width, y + _texture.Height, font.Additive );
	}

	private void Build()
	{
		if ( font is null || sizeFont is null )
			return;

		var box = (int)(Surface.GetFontTall( sizeFont ) * BoxScale);
		var key = (Surface.GetFontTall( font ) << 16) | box;

		if ( key == _builtFor )
			return;

		_builtFor = key;
		_texture = null;
		_wide = 0;

		if ( box <= 0 || FileSystem.Mounted.ReadAllText( fileName ) is not { Length: > 0 } svg )
			return;

		using var bitmap = Bitmap.CreateFromSvgString( svg, box, box );

		var pixels = bitmap.GetPixels32();
		var (x0, y0, x1, y1) = (box, box, -1, -1);

		for ( var y = 0; y < box; y++ )
		{
			for ( var x = 0; x < box; x++ )
			{
				if ( pixels[(y * box) + x].a == 0 )
					continue;

				x0 = Math.Min( x0, x );
				y0 = Math.Min( y0, y );
				x1 = Math.Max( x1, x );
				y1 = Math.Max( y1, y );
			}
		}

		if ( x1 < x0 )
			return;

		_wide = x1 - x0 + 1;
		_tall = y1 - y0 + 1;

		var coverage = new byte[_wide * _tall];

		for ( var y = 0; y < _tall; y++ )
		{
			for ( var x = 0; x < _wide; x++ )
				coverage[(y * _wide) + x] = pixels[((y + y0) * box) + x + x0].a;
		}

		var (capTop, capBottom) = font.Face.CapExtent();

		_top = ((capTop + capBottom) / 2) - (_tall / 2);
		_texture = font.Face.RenderMask( coverage, _wide, _tall );
	}
}

public sealed class GameMenuLinkHighlight( Vgui vgui, Panel parent, string name, string iconFile ) : GameMenuItemHighlight( vgui, parent, name )
{
	private GameMenuLinkIcon _icon;

	public override void SetFgColor( Color32 color )
	{
		base.SetFgColor( color );

		if ( _icon is not null )
			_icon.Color = color;
	}

	public override void ApplySchemeSettings()
	{
		base.ApplySchemeSettings();

		_icon = new GameMenuLinkIcon( iconFile, Font, GetFont( "MenuLarge" ), TextImage ) { Color = GetFgColor() };

		SetScaleImages( false );
		SetTextImageIndex( 1 );
		SetImageAtIndex( 0, _icon, 0 );
		SetImageAtIndex( 1, TextImage, Scaled( GameMenuLink.IconGap ) );
	}

	public override void PerformLayout()
	{
		TextImage.ResizeImageToContent();

		base.PerformLayout();
	}
}

public sealed class GameMenuLink : Button
{
	public const int IconGap = 4;

	private readonly string _iconFile;
	private readonly GameMenuLinkHighlight _highlight;

	private GameMenuLinkIcon _icon;

	public GameMenuLink( Vgui vgui, Panel parent, string name, string text, string iconFile, string url ) : base( vgui, parent, name, text )
	{
		_iconFile = iconFile;

		SetCommand( url );

		_highlight = new GameMenuLinkHighlight( vgui, parent, name, iconFile );
		_highlight.MakeReadyForUse();
		_highlight.SetText( text );
		_highlight.SetVisible( false );
	}

	public override void SetArmed( bool state )
	{
		if ( state != IsArmed )
		{
			if ( state )
			{
				_highlight.SetSize( Wide + Scaled( 18 ), Tall + Scaled( 16 ) );
				_highlight.SetPos( X, Y - Scaled( 8 ) );
				_highlight.Show();
			}
			else
			{
				_highlight.FadeOut();
			}
		}

		base.SetArmed( state );
	}

	public override void SetFgColor( Color32 color )
	{
		base.SetFgColor( color );

		if ( _icon is not null )
			_icon.Color = color;
	}

	public override void ApplySchemeSettings()
	{
		SetProportional( true );

		base.ApplySchemeSettings();

		var menuColor = GetSchemeColor( "InGameDesktop/MenuColor" );

		SetFgColor( menuColor );
		SetBgColor( default );
		SetDefaultColor( menuColor, default );
		SetArmedColor( GetSchemeColor( "InGameDesktop/ArmedMenuColor" ), default );
		SetDepressedColor( GetSchemeColor( "InGameDesktop/DepressedMenuColor" ), default );
		SetContentAlignment( Alignment.West );
		SetBorder( null );
		SetDefaultBorder( null );
		SetDepressedBorder( null );
		SetKeyFocusBorder( null );
		SetFont( GetFont( "MenuLarge" ) );
		SetTextInset( Scaled( 4 ), 0 );
		SetDepressedSound( "sound/UI/launch_selectmenu.wav" );
		SetButtonActivationType( ActivationType.OnPressed );

		_icon = new GameMenuLinkIcon( _iconFile, Font, Font, TextImage ) { Color = GetFgColor() };

		SetScaleImages( false );
		SetTextImageIndex( 1 );
		SetImageAtIndex( 0, _icon, 0 );
		SetImageAtIndex( 1, TextImage, Scaled( IconGap ) );
	}

	public override void PerformLayout()
	{
		TextImage.ResizeImageToContent();

		base.PerformLayout();
	}
}

public sealed class GameMenuLinks : Panel
{
	private const string DiscordUrl = "https://discord.gg/rbCJdZjewf";
	private const string GitHubUrl = "https://github.com/Asphaltian/halflife-enhanced";
	private const int Spacing = 32;
	private const int HighlightWide = 18;
	private const int HighlightTall = 8;

	private readonly GameMenuLink[] _links;

	private int _itemTall;

	public GameMenuLinks( Vgui vgui, Panel parent ) : base( vgui, parent, "GameMenuLinks" )
	{
		SetHdProportional( true );

		_links =
		[
			new GameMenuLink( vgui, this, "DiscordLink", "Discord", "ui/discord.svg", DiscordUrl ),
			new GameMenuLink( vgui, this, "GitHubLink", "GitHub", "ui/github.svg", GitHubUrl )
		];

		foreach ( var link in _links )
			link.AddActionSignalTarget( this );
	}

	public void SetRow( int right, int top, int tall )
	{
		if ( _itemTall != tall )
		{
			_itemTall = tall;

			InvalidateLayout();
		}

		SetPos( right - Wide + Scaled( HighlightWide ), top - Scaled( HighlightTall ) );
	}

	public override void ApplySchemeSettings()
	{
		base.ApplySchemeSettings();

		SetBgColor( default );
		SetBorder( null );
	}

	public override void PerformLayout()
	{
		base.PerformLayout();

		var x = 0;

		foreach ( var link in _links )
		{
			var (wide, _) = link.GetContentSize();

			link.SetSize( wide, _itemTall );
			link.SetPos( x, Scaled( HighlightTall ) );

			x += wide + Scaled( Spacing );
		}

		SetSize( x - Scaled( Spacing ) + Scaled( HighlightWide ), _itemTall + Scaled( HighlightTall * 2 ) );
	}

	public override void OnCommand( string command ) => Game.Overlay.OpenUrl( command );
}
