namespace GoldSrc.GameUI;

public class ProgressBar : Panel
{
	private float _progress;
	private int _segmentGap;
	private int _segmentWide;
	private readonly int _barInset;

	public ProgressBar( Vgui vgui, Panel parent, string name ) : base( vgui, parent, name )
	{
		_segmentWide = Scaled( 8 );
		_segmentGap = Scaled( 4 );
		_barInset = Scaled( 4 );
	}

	public float Progress => _progress;

	public void SetProgress( float progress )
	{
		if ( progress == _progress )
			return;

		_progress = progress >= 0f && progress <= 1f ? progress : progress > 1f ? 1f : 0f;
	}

	public void SetSegmentInfo( int gap, int wide )
	{
		_segmentGap = gap;
		_segmentWide = wide;
	}

	public override void ApplySchemeSettings()
	{
		base.ApplySchemeSettings();

		SetFgColor( GetSchemeColor( "BrightControlText" ) );
		SetBgColor( GetSchemeColor( "WindowBgColor" ) );
		SetBorder( Vgui.Scheme.GetBorder( "ButtonDepressedBorder" ) );
	}

	public override void ApplySettings( KeyValues settings )
	{
		_progress = settings.GetFloat( "progress" );

		base.ApplySettings( settings );
	}

	public override void PaintBackground()
	{
		var surface = Vgui.Surface;
		var wide = Wide;
		var tall = Tall;

		surface.DrawSetColor( GetBgColor() );
		surface.DrawFilledRect( 0, 0, wide, tall );

		var segments = (int)((float)(wide / (_segmentGap + _segmentWide)) * _progress);

		surface.DrawSetColor( GetFgColor() );

		var x = 0;

		for ( var i = 0; i < segments; i++ )
		{
			x += _segmentGap;

			surface.DrawFilledRect( x, _barInset, x + _segmentWide, tall - _barInset );

			x += _segmentWide;
		}
	}
}
