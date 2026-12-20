using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Sandbox.Rendering;

namespace GoldSrc;

partial class Client
{
	private const byte LoadingTransparentIndex = 255;
	private const int LoadingPicHeaderSize = 8;
	private const int LoadingPicPaletteCountSize = 2;

	private bool _drawLoading;
	private bool _holdLoadingFrame;
	private Texture _loadingPic;
	private Texture _loadingFrame;
	private CommandList _loadingGrab;
	private int _frameCount;
	private int _loadingGrabFrame;
	private TaskCompletionSource _loadingPresented;
	private List<(int Frame, TaskCompletionSource Updated)> _screenUpdates = [];

	private static readonly Material FrameCopyShader = Material.FromShader( "shaders/postprocess/frame_copy.shader" );

	private static bool _disconnectError;
	private static string _disconnectReason = "";
	private static string _extendedDisconnectReason = "";

	private bool SinglePlayer => Server.Get( Scene ) is { Active: true } server ? server.MaxClients == 1 : _maxClients == 1;

	public void BeginLoadingPlaque()
	{
		Sound?.StopAllSounds();

		if ( _state is not (ClientState.Connected or ClientState.Uninitialized or ClientState.Active) || _signon != SignOns )
			return;

		_centerTimeOff = 0f;

		if ( !_drawLoading )
		{
			_drawLoading = true;

			if ( _holdLoadingFrame )
			{
				_holdLoadingFrame = false;
				_loadingGrabFrame = _frameCount;
			}
			else
			{
				GrabLoadingFrame();
				DrawLoading();
			}
		}

		_ = StartProgressBar( "Connecting", 12 );
		_ = SetProgressBarStatusText( "#GameUI_EstablishingConnection" );

		_gameUi?.LoadingStarted( "transition", "" );
	}

	public Task LoadingPlaquePresented()
	{
		if ( !_drawLoading )
			return Task.CompletedTask;

		_loadingPresented ??= new TaskCompletionSource();

		return _loadingPresented.Task;
	}

	private void LoadingFramePresented()
	{
		ReleaseLoadingGrab();

		var presented = _loadingPresented;

		_loadingPresented = null;

		presented?.SetResult();
	}

	public void EndLoadingPlaque()
	{
		if ( _drawLoading )
		{
			_drawLoading = false;

			ReleaseLoadingGrab();

			if ( InLevel )
				ReleaseLoadingFrame();
			else
				_holdLoadingFrame = true;
		}

		_gameUi?.LoadingFinished( "transition", "" );
	}

	public Task UpdateScreenPresented()
	{
		var updated = new TaskCompletionSource();

		_screenUpdates.Add( (_frameCount, updated) );

		return updated.Task;
	}

	private void ScreenUpdatesPresented()
	{
		for ( var i = _screenUpdates.Count - 1; i >= 0; i-- )
		{
			var (frame, updated) = _screenUpdates[i];

			if ( _frameCount < frame + 2 )
				continue;

			_screenUpdates.RemoveAt( i );

			updated.SetResult();
		}
	}

	public static Task StartProgressBar( string progressType, int progressSteps )
	{
		if ( Current is not { } client || client.SinglePlayer )
			return Task.CompletedTask;

		client.ActivateGameUi();

		if ( client._gameUi is null )
			return Task.CompletedTask;

		client._gameUi.StartProgressBar( progressType, progressSteps );

		return client.UpdateScreenPresented();
	}

	public static Task ContinueProgressBar( int progressPoint )
	{
		if ( Current is not { _gameUi: { } gameUi } client || !gameUi.ContinueProgressBar( progressPoint ) )
			return Task.CompletedTask;

		return client.UpdateScreenPresented();
	}

	public static Task SetProgressBarStatusText( string statusText )
	{
		if ( Current is not { _gameUi: { } gameUi } client || !gameUi.SetProgressBarStatusText( statusText ) )
			return Task.CompletedTask;

		return client.UpdateScreenPresented();
	}

	private void StopProgressBar()
	{
		if ( _state == ClientState.Active )
			HideGameUi();
		else
			ActivateGameUi();

		_gameUi?.StopProgressBar( _disconnectError, _disconnectReason, _extendedDisconnectReason );

		ClearDisconnectReason();
	}

	private static void ClearDisconnectReason()
	{
		_disconnectError = false;
		_disconnectReason = "";
		_extendedDisconnectReason = "";
	}

	public void LoadingStarted( string resourceType, string resourceName ) => _gameUi?.LoadingStarted( resourceType, resourceName );

	private void ReleaseLoadingFrame()
	{
		_holdLoadingFrame = false;
		_hudDraws.Clear();

		_loadingFrame?.Dispose();
		_loadingFrame = null;
	}

	private void GrabLoadingFrame()
	{
		if ( Scene.Camera is not { } camera )
			return;

		_loadingFrame?.Dispose();
		_loadingFrame = CreateLoadingFrame( ScreenWidth, ScreenHeight );

		_loadingGrabFrame = _frameCount;
		_loadingGrab = CreateLoadingGrab( _loadingFrame );

		camera.AddCommandList( _loadingGrab, Sandbox.Rendering.Stage.AfterPostProcess );

		_hudDraws.Insert( 0, new HudDraw( HudDrawMode.Normal, _loadingFrame, 0, 0, ScreenWidth, ScreenHeight, 0, 0, Color32.White, null ) );
	}

	private static Texture CreateLoadingFrame( int width, int height )
	{
		return Texture.CreateRenderTarget( "loading", ImageFormat.RGBA16161616F, new Vector2( width, height ) );
	}

	private static CommandList CreateLoadingGrab( Texture frame )
	{
		var grab = new CommandList( "LoadingPlaque" );

		grab.Attributes.GrabFrameTexture( "ColorBuffer" );
		grab.SetRenderTarget( RenderTarget.From( frame ) );
		grab.Blit( FrameCopyShader );
		grab.ClearRenderTarget();

		return grab;
	}

	private void ReleaseLoadingGrab()
	{
		if ( _loadingGrab is null )
			return;

		Scene.Camera?.RemoveCommandList( _loadingGrab );

		_loadingGrab = null;
	}

	private void DrawLoading()
	{
		_loadingPic ??= LoadLoadingPic();

		if ( _loadingPic is null )
			return;

		_hudDraws.Add( new HudDraw( HudDrawMode.Holes, _loadingPic, (ScreenWidth / 2) - (_loadingPic.Width / 2), (ScreenHeight / 2) - (_loadingPic.Height / 2), _loadingPic.Width, _loadingPic.Height, 0, 0, Color32.White, null ) );
	}

	private static Texture LoadLoadingPic()
	{
		if ( Server.LoadMountFile( "gfx.wad/lambda" ) is not { } data )
			return Server.FindOverlayPath( "gfx/lambda.png" ) is { } overlay ? Texture.LoadFromFileSystem( overlay, FileSystem.Mounted ) : null;

		var width = BitConverter.ToInt32( data, 0 );
		var height = BitConverter.ToInt32( data, 4 );
		var palette = LoadingPicHeaderSize + (width * height) + LoadingPicPaletteCountSize;
		var pixels = new byte[width * height * 4];

		for ( var i = 0; i < width * height; i++ )
		{
			var index = data[LoadingPicHeaderSize + i];

			pixels[(i * 4) + 0] = data[palette + (index * 3) + 0];
			pixels[(i * 4) + 1] = data[palette + (index * 3) + 1];
			pixels[(i * 4) + 2] = data[palette + (index * 3) + 2];
			pixels[(i * 4) + 3] = index == LoadingTransparentIndex ? (byte)0 : (byte)255;
		}

		return Texture.Create( width, height ).WithData( pixels ).Finish();
	}
}
