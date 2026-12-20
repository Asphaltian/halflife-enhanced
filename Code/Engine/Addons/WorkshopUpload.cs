using System;
using System.Text;

namespace GoldSrc;

public sealed class WorkshopUpload
{
	private const string InfoFile = "cfg/workshop_uploads.json";
	private const string ListFile = "liblist.gam";

	public static readonly string[] PreviewFiles = ["preview.png", "preview.jpg"];

	private static readonly string[] ImagePatterns = ["*.png", "*.jpg"];

	private sealed class Info
	{
		public ulong Id { get; set; }

		public string Title { get; set; }

		public string Description { get; set; }

		public string Image { get; set; }
	}

	private static readonly (string Pattern, string Tag)[] ContentTags =
	[
		("maps/*.bsp", "Maps"),
		("models/*.mdl", "Models"),
		("sound/*.wav", "Sounds"),
		("sprites/*.spr", "Sprites"),
		("*.wad", "Textures"),
		("*.csx", "Scripts")
	];

	public string Folder { get; private init; }

	public ulong Id { get; set; }

	public string Title { get; set; }

	public string Description { get; set; }

	public string Image { get; set; }

	public string StartMap { get; set; }

	public Storage.Visibility Visibility { get; set; } = Storage.Visibility.Private;

	private static BaseFileSystem Files => FileSystem.Data;

	private string Path => GetPath( Folder );

	private static string GetPath( string folder ) => $"{Workshop.Directory}/{folder}";

	public static IEnumerable<string> Folders => Files.DirectoryExists( Workshop.Directory ) ? Files.FindDirectory( Workshop.Directory ) : [];

	public static bool IsFolder( string name ) => Folders.Contains( name, StringComparer.OrdinalIgnoreCase );

	public static bool IsValidName( string name ) => name.Length > 0 && name.All( x => char.IsAsciiLetterOrDigit( x ) || x is '_' or '-' );

	public static string GetFullPath( string folder ) => Files.GetFullPath( GetPath( folder ) );

	public IEnumerable<string> Images => ImagePatterns.SelectMany( x => Files.FindFile( Path, x ) );

	public Texture LoadImage() => string.IsNullOrEmpty( Image ) ? null : Texture.LoadFromFileSystem( $"{Path}/{Image}", Files );

	private static Dictionary<string, Info> ReadInfo() => Files.ReadJsonOrDefault<Dictionary<string, Info>>( InfoFile ) ?? [];

	public static string FindFolder( ulong id ) => ReadInfo().FirstOrDefault( x => x.Value.Id == id && IsFolder( x.Key ) ).Key;

	public static WorkshopUpload Load( string folder )
	{
		var info = ReadInfo().GetValueOrDefault( folder );
		var upload = new WorkshopUpload { Folder = folder };
		var list = Files.FileExists( $"{upload.Path}/{ListFile}" ) ? Files.ReadAllText( $"{upload.Path}/{ListFile}" ) : "";
		var images = upload.Images.ToList();

		upload.Title = info?.Title ?? GameUI.ModInfo.Find( list, "game" ) ?? folder;
		upload.Description = info?.Description ?? "";
		upload.StartMap = GameUI.ModInfo.Find( list, "startmap" ) ?? "";
		upload.Image = images.Find( x => x == info?.Image ) ?? images.Find( x => PreviewFiles.Contains( x, StringComparer.OrdinalIgnoreCase ) ) ?? images.FirstOrDefault();

		upload.Id = info?.Id ?? 0;

		return upload;
	}

	private void Save()
	{
		var uploads = ReadInfo();

		uploads[Folder] = new Info { Id = Id, Title = Title, Description = Description, Image = Image };

		Server.WriteFile( InfoFile, Encoding.UTF8.GetBytes( Json.Serialize( uploads ) ) );
	}

	public static void CreateFolder( string name )
	{
		Server.WriteFile( $"{GetPath( name )}/{ListFile}", Encoding.UTF8.GetBytes( $"game \"{name}\"\n" ) );
	}

	public void Publish( string type, Action<ulong> complete )
	{
		foreach ( var stale in Storage.GetAll( type ) )
			stale.Delete();

		var entry = Storage.CreateEntry( type );

		foreach ( var file in Files.FindFile( Path, "*", true ) )
		{
			var name = Addon.Normalize( file );

			if ( System.IO.Path.GetDirectoryName( name ) is { Length: > 0 } directory )
				entry.Files.CreateDirectory( directory );

			entry.Files.WriteAllBytes( name, Files.ReadAllBytes( $"{Path}/{name}" ).ToArray() );
		}

		using var image = Bitmap.CreateFromBytes( Files.ReadAllBytes( $"{Path}/{Image}" ).ToArray() );

		entry.SetThumbnail( image );

		var options = new Sandbox.Modals.WorkshopPublishOptions
		{
			Title = Title,
			Description = Description,
			Visibility = Visibility,
			PublishedFileId = Id,
			KeyValues = [],
			Tags = [Game.Ident, .. ContentTags.Where( x => HasContent( x.Pattern ) ).Select( x => x.Tag )],
			OnComplete = id =>
			{
				entry.Delete();

				if ( id == 0 )
					return;

				Id = id;

				Save();

				complete( id );
			}
		};

		if ( type == Workshop.CampaignType )
			options.KeyValues[WorkshopItem.StartMapKey] = StartMap;

		entry.Publish( options );
	}

	private bool HasContent( string pattern )
	{
		var directory = $"{Path}/{System.IO.Path.GetDirectoryName( pattern )}";

		return Files.DirectoryExists( directory ) && Files.FindFile( directory, System.IO.Path.GetFileName( pattern ), true ).Any();
	}
}
