using System;
using System.Security.Cryptography;

namespace GoldSrc;

partial class Client
{
	private const string LogoFileName = "tempdecal.wad";
	private const string CustomizationPrefix = "!MD5";
	private const int CustomizationNameLength = 36;

	[ConVar( "cl_allowupload", ConVarFlags.Saved )]
	private static float AllowUpload { get; set; } = 1f;

	private Customization PlayerCustomization( int player )
	{
		return (uint)player < Server.MaxClientsLimit && _players[player] is { Customizations.Count: > 0 } info ? info.Customizations[0] : null;
	}

	private (string Name, int Width, int Height) DecalTexture( int index )
	{
		if ( index >= 0 )
			return DecalWad.Textures[index];

		var player = ~index;

		if ( PlayerCustomization( player ) is not { InUse: true, Info: { } wad, Buffer: { } buffer } customization )
			throw HostError( $"Failed to load custom decal for player #{player}:{GetPlayerInfo( player )?.Name} using default decal 0.\n" );

		return wad.CacheGet( buffer, customization.UserData1 ) is { } image ? ("", image.Width, image.Height) : DecalWad.Textures[0];
	}

	private void ClearCustomizationList( List<Customization> list, bool cleanDecals )
	{
		foreach ( var customization in list )
		{
			if ( cleanDecals && _state == ClientState.Active && customization is { InUse: true, Info: not null, Resource.Type: ResourceKind.Decal } )
				DecalRemoveAll( ~customization.Resource.PlayerNum );
		}

		list.Clear();
	}

	private void ClearCustomizationLists( bool cleanDecals )
	{
		foreach ( var player in _players )
		{
			if ( player is not null )
				ClearCustomizationList( player.Customizations, cleanDecals );
		}
	}

	private void RegisterLogo()
	{
		if ( _state == ClientState.Dedicated )
			return;

		Hpak.FlushHostQueue();

		if ( Server.ReadFile( LogoFileName ) is not { Length: > 0 } data )
			return;

		if ( _customResources.Count >= Resource.MaxResources )
			throw HostError( "Too many resources on client." );

		var resource = new Resource
		{
			Type = ResourceKind.Decal,
			Name = LogoFileName,
			Flags = Resource.Custom,
			DownloadSize = data.Length,
			Md5 = MD5.HashData( data )
		};

		_customResources.Add( resource );

		Hpak.AddLump( false, Hpak.Custom, resource, data );
	}

	private void CreateLocalCustomizations()
	{
		ClearCustomizationLists( true );

		var list = GetPlayerInfo( _playerNum ).Customizations;

		for ( var i = 0; i < _customResources.Count; i++ )
		{
			if ( !Customization.Create( list, _customResources[i], _playerNum, 0, out _ ) )
				Con.DPrintf( $"Problem with client customization {i}, ignoring..." );
		}
	}

	private void ParseCustomization( MessageReader message )
	{
		var player = message.ReadByte();

		if ( player < 0 || player >= Server.MaxClientsLimit )
			throw HostError( "Bogus player index during customization parsing.\n" );

		var resource = new Resource { Type = (ResourceKind)message.ReadByte() };
		var name = message.ReadString();

		resource.Name = name.Length > Resource.MaxNameLength ? name[..Resource.MaxNameLength] : name;
		resource.Index = message.ReadShort();
		resource.DownloadSize = message.ReadLong();

		var flags = message.ReadByte();

		resource.Flags = flags & ~Resource.WasMissing;

		if ( (flags & Resource.Custom) != 0 )
			message.ReadBuf( Resource.Md5Size, resource.Md5 );

		resource.PlayerNum = player;

		if ( AllowDownload == 0f )
		{
			Con.DPrintf( "Refusing new resource, cl_allow_download set to 0\n" );
			return;
		}

		if ( _state == ClientState.Active && DownloadInGame == 0f )
		{
			Con.DPrintf( "Refusing new resource, cl_download_ingame set to 0\n" );
			return;
		}

		var list = GetPlayerInfo( player ).Customizations;

		if ( list.Find( x => x.Resource.Type == resource.Type ) is { } existing )
		{
			if ( _state == ClientState.Active && existing is { InUse: true, Info: not null, Resource.Type: ResourceKind.Decal } )
				DecalRemoveAll( ~player );

			list.Remove( existing );
		}

		var duplicate = list.Exists( x => x.Resource.Md5.AsSpan().SequenceEqual( resource.Md5 ) );

		if ( !Hpak.GetDataPointer( Hpak.Custom, resource ) )
		{
			resource.Flags |= Resource.WasMissing;

			_resourcesNeeded.Add( resource );

			Con.Printf( $"Requesting {resource.Name} from server\n" );

			StartResourceDownloading( "Custom resource propagation...\n", true );
			return;
		}

		if ( duplicate )
			Con.DPrintf( "Duplicate resource ignored for local client\n" );
		else if ( !Customization.Create( list, resource, player, Customization.FromHpak, out _ ) )
			Con.DPrintf( "Error loading customization\n" );
	}

	private void ProcessCustomizationFile( Resource resource )
	{
		if ( _netchan.TempBuffer is not { } data )
			return;

		if ( resource.DownloadSize != data.Length )
		{
			Con.Printf( $"CL_ProcessFile:  Downloaded {data.Length} bytes for purported {resource.DownloadSize} byte file, ignoring download\n" );
			return;
		}

		if ( (resource.Flags & Resource.Custom) == 0 )
			return;

		Hpak.AddLump( true, Hpak.Custom, resource, data );

		var list = GetPlayerInfo( resource.PlayerNum ).Customizations;

		if ( list.Exists( x => x.Resource.Md5.AsSpan().SequenceEqual( resource.Md5 ) ) )
			Con.DPrintf( "Duplicate resource received and ignored.\n" );
		else if ( !Customization.Create( list, resource, resource.PlayerNum, Customization.FromHpak, out _ ) )
			Con.Printf( $"Unable to create custom decal for player {resource.PlayerNum}\n" );
	}

	[ConCmd( "upload" )]
	private static void BeginUploadCommand( params string[] arguments ) => Current?.BeginUpload( arguments.Length > 0 ? arguments[0] : "" );

	private void BeginUpload( string name )
	{
		if ( name.Length == 0 )
		{
			Con.Printf( "Upload without filename\n" );
			return;
		}

		if ( AllowUpload == 0f )
		{
			Con.Printf( "Ingoring decal upload ( cl_allow_upload is 0 )\n" );
			return;
		}

		if ( name.Length != CustomizationNameLength || !name.StartsWith( CustomizationPrefix, StringComparison.OrdinalIgnoreCase ) )
		{
			Con.Printf( "Ingoring upload of non-customization\n" );
			return;
		}

		_ = ContinueProgressBar( 10 );

		var hash = Hpak.HexConvert( name[CustomizationPrefix.Length..], Resource.Md5Size * 2 );

		byte[] data = null;

		if ( Hpak.ResourceForHash( Hpak.Custom, hash, out var resource ) )
		{
			if ( !hash.AsSpan().SequenceEqual( resource.Md5 ) )
			{
				Con.DPrintf( "Bogus data retrieved from custom.hpk, attempting to delete entry\n" );

				Hpak.RemoveLump( name, resource );
				return;
			}

			if ( Hpak.GetDataPointer( Hpak.Custom, resource, out data ) )
			{
				var actual = MD5.HashData( data );

				if ( !actual.AsSpan().SequenceEqual( resource.Md5 ) )
				{
					Con.Printf( "HPAK_AddLump called with bogus lump, md5 mismatch\n" );
					Con.Printf( $"Purported:  {Hpak.Md5Print( resource.Md5 )}\n" );
					Con.Printf( $"Actual   :  {Hpak.Md5Print( actual )}\n" );
					Con.Printf( "Removing conflicting lump\n" );

					Hpak.RemoveLump( name, resource );
					return;
				}
			}
		}

		if ( data is not { Length: > 0 } )
		{
			Con.Printf( "Ingoring customization upload, couldn't find decal locally\n" );
			return;
		}

		_netchan.CreateFileFragmentsFromBuffer( name, data );
		_netchan.FragSend();
	}

	private Texture CustomDecalTexture( int player )
	{
		if ( PlayerCustomization( player ) is not { Info: { } wad, Buffer: { } buffer } customization || wad.CacheGet( buffer, customization.UserData1 ) is not { } image )
			return DecalWad.LoadTexture( 0 );

		return image.Texture ??= CreateCustomDecalTexture( image );
	}

	private static Texture CreateCustomDecalTexture( CustomDecalImage image )
	{
		var count = image.Width * image.Height;
		var last = (image.Palette.Length / 3 - 1) * 3;
		var pixels = new byte[count * 4];

		for ( var i = 0; i < count; i++ )
		{
			var index = image.Pixels[i];

			if ( image.AlphaTest && index == 255 )
				continue;

			var color = image.AlphaTest ? index * 3 : last;

			pixels[(i * 4) + 0] = image.Palette[color + 0];
			pixels[(i * 4) + 1] = image.Palette[color + 1];
			pixels[(i * 4) + 2] = image.Palette[color + 2];
			pixels[(i * 4) + 3] = image.AlphaTest ? (byte)255 : index;
		}

		GoldSrcMount.TextureUpload.ApplyGamma( pixels, image.Width, image.Height, GoldSrcMount.TextureType.AlphaGradient );

		return GoldSrcMount.TextureUpload.CreateTexture( pixels, image.Width, image.Height );
	}
}
