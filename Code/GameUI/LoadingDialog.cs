using System;

namespace GoldSrc.GameUI;

public sealed class LoadingDialog : Frame
{
	private const float SecondaryProgressStart = 0.99f;

	private readonly ProgressBar _progress;
	private readonly ProgressBar _secondaryProgress;
	private readonly Label _infoLabel;
	private readonly Button _cancelButton;
	private readonly Label _timeRemainingLabel;

	private int _rangeMin;
	private int _rangeMax;
	private int _progressPoint;
	private string _statusText = "";
	private string _failureReason;
	private string _extendedReason;
	private bool _showingSecondaryProgress;
	private float _secondaryFraction;
	private float _lastSecondaryProgressTime;
	private float _secondaryProgressStartTime;

	public LoadingDialog( Vgui vgui, Panel parent ) : base( vgui, parent, "LoadingDialog" )
	{
		SetHdProportional( true );
		SetSize( Scaled( 416 ), Scaled( 100 ) );
		SetTitle( "#GameUI_Loading" );

		_progress = new ProgressBar( vgui, this, "Progress" );
		_secondaryProgress = new ProgressBar( vgui, this, "Progress2" );
		_infoLabel = new Label( vgui, this, "InfoLabel", "" );
		_cancelButton = new Button( vgui, this, "CancelButton", "#GameUI_Cancel" );
		_timeRemainingLabel = new Label( vgui, this, "TimeRemainingLabel", "" );

		_cancelButton.SetCommand( "Cancel" );

		_infoLabel.SetBounds( Scaled( 20 ), Scaled( 32 ), Scaled( 392 ), Scaled( 24 ) );
		_progress.SetBounds( Scaled( 20 ), Scaled( 64 ), Scaled( 300 ), Scaled( 24 ) );
		_cancelButton.SetBounds( Scaled( 330 ), Scaled( 64 ), Scaled( 72 ), Scaled( 24 ) );

		_infoLabel.SetTextColorState( ColorState.Dull );

		SetCloseButtonVisible( false );
		SetSizeable( false );
		SetMoveable( false );

		_secondaryProgress.SetVisible( false );

		LoadControlSettings( "Resource/LoadingDialog.res" );
	}

	public void Open()
	{
		_failureReason = null;
		_extendedReason = null;

		SetTitle( "#GameUI_Loading" );

		Vgui.Surface.RestrictPaintToSinglePanel( this );

		Activate();

		_progress.SetVisible( true );

		if ( !ModInfo.IsSinglePlayerOnly && !ModInfo.GameName.Equals( "Opposing Force", StringComparison.OrdinalIgnoreCase ) )
			_infoLabel.SetVisible( true );

		SetStatusText( "" );

		_cancelButton.SetText( "#GameUI_Cancel" );
		_cancelButton.SetCommand( "Cancel" );
	}

	public void RestoreFrom( LoadingDialog previous )
	{
		if ( previous._failureReason is not null )
		{
			DisplayGenericError( previous._failureReason, previous._extendedReason );
			return;
		}

		SetProgressRange( previous._rangeMin, previous._rangeMax );
		SetProgressPoint( previous._progressPoint );
		Open();
		SetStatusText( previous._statusText );
	}

	public void SetProgressRange( int min, int max )
	{
		_rangeMin = min;
		_rangeMax = max;
	}

	public void SetProgressPoint( int progressPoint )
	{
		_progressPoint = progressPoint;

		_progress.SetProgress( Fraction );
	}

	private float Fraction => (float)_progressPoint / (float)(_rangeMax - _rangeMin);

	public void SetStatusText( string statusText )
	{
		_statusText = statusText;

		_infoLabel.SetText( statusText );
	}

	public void SetSecondaryProgress( float progress )
	{
		if ( !_showingSecondaryProgress )
		{
			if ( progress > SecondaryProgressStart )
				return;

			LoadControlSettings( "Resource/LoadingDialogDualProgress.res" );

			_showingSecondaryProgress = true;

			_progress.SetProgress( Fraction );
			_secondaryProgress.SetVisible( true );

			_secondaryProgressStartTime = (float)Host.RealTime;
		}

		if ( progress > _secondaryFraction )
		{
			_secondaryProgress.SetProgress( progress );

			_secondaryFraction = progress;
			_lastSecondaryProgressTime = (float)Host.RealTime;
		}
		else if ( progress < _secondaryFraction )
		{
			_secondaryProgress.SetProgress( progress );

			_secondaryFraction = progress;
			_lastSecondaryProgressTime = (float)Host.RealTime;
			_secondaryProgressStartTime = (float)Host.RealTime;
		}
	}

	public void SetSecondaryProgressText( string statusText ) => (FindChildByName( "SecondaryProgressLabel" ) as Label)?.SetText( statusText );

	public override void OnThink()
	{
		base.OnThink();

		if ( !_showingSecondaryProgress )
			return;

		if ( _secondaryFraction >= 1f )
			_timeRemainingLabel.SetText( "complete" );
		else
			_timeRemainingLabel.SetText( ProgressBar.TimeRemaining( Vgui, _secondaryProgressStartTime, _secondaryFraction, _lastSecondaryProgressTime, true ) ?? "" );
	}

	public void DisplayGenericError( string failureReason, string extendedReason )
	{
		_failureReason = failureReason;
		_extendedReason = extendedReason;

		SetupControlSettingsForErrorDisplay( "Resource/LoadingDialogError.res" );

		if ( string.IsNullOrEmpty( extendedReason ) )
		{
			_infoLabel.SetText( failureReason );
			return;
		}

		var extended = Vgui.Localize( extendedReason );
		var reason = Vgui.Localize( failureReason );

		_infoLabel.SetText( reason.Replace( "%s1", extended ) );
	}

	private void SetupControlSettingsForErrorDisplay( string settingsFile )
	{
		SetTitle( "#GameUI_Disconnected" );

		LoadControlSettings( settingsFile );

		Vgui.Surface.RestrictPaintToSinglePanel( this );

		Activate();

		_progress.SetVisible( false );
		_infoLabel.SetVisible( true );

		_cancelButton.SetText( "#GameUI_Close" );
		_cancelButton.SetCommand( "Close" );

		_infoLabel.SetText( "" );

		_cancelButton.RequestFocus();
	}

	public override void OnCommand( string command )
	{
		if ( command.Equals( "Cancel", StringComparison.OrdinalIgnoreCase ) )
		{
			Client.ClientCmd( "disconnect" );

			Close();
			return;
		}

		base.OnCommand( command );
	}

	public override void OnKeyCodePressed( KeyCode code )
	{
		if ( code == KeyCode.Escape )
		{
			OnCommand( "Cancel" );
			return;
		}

		base.OnKeyCodePressed( code );
	}

	public override void PerformLayout()
	{
		MoveToCenterOfScreen();

		base.PerformLayout();
	}

	public override void Close()
	{
		Vgui.Surface.RestrictPaintToSinglePanel( null );

		base.Close();

		MarkForDeletion();
	}
}
