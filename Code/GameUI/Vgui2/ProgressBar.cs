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

	public static string TimeRemaining( Vgui vgui, float startTime, float progress, float lastUpdateTime, bool addRemaining )
	{
		var elapsed = lastUpdateTime - startTime;
		var remaining = (elapsed / progress) - elapsed;

		if ( !float.IsFinite( remaining ) )
			return null;

		var seconds = (int)remaining;

		if ( seconds == 0 && remaining > 0f )
			seconds = 1;

		var minutes = 0;

		if ( seconds > 59 )
		{
			minutes = seconds / 60;
			seconds %= 60;
		}

		if ( minutes == 0 && seconds < 1 )
			return null;

		var suffix = addRemaining ? "Remaining" : "";
		var second = seconds == 1 ? "Second" : "Seconds";

		if ( minutes == 0 )
			return vgui.Localize( $"#vgui_TimeLeft{second}{suffix}" ).Replace( "%s1", $"{seconds}" );

		return vgui.Localize( $"#vgui_TimeLeft{(minutes == 1 ? "Minute" : "Minutes")}{second}{suffix}" ).Replace( "%s1", $"{minutes}" ).Replace( "%s2", $"{seconds}" );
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
