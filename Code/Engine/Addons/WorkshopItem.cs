namespace GoldSrc;

public sealed class WorkshopItem
{
	public const string StartMapKey = "starting_map";

	public string Key { get; }

	public string Title { get; }

	public string StartMap { get; }

	public string Description => Details is null ? $"{Workshop.Directory}/{Key}" : Details.Description;

	public Storage.QueryItem Details { get; }

	public Addon Addon { get; }

	public ulong Id => Details?.Id ?? 0;

	public bool IsInstalled => Addon is not null;

	public bool IsCampaign => !string.IsNullOrEmpty( StartMap );

	public bool IsBroken => Details is not null && !IsCampaign && Details.Tags.Contains( Workshop.CampaignType );

	public WorkshopItem( string name, BaseFileSystem files )
	{
		Key = name;
		Addon = new Addon( name, files );
		Title = Addon.GetInfo( "game" ) ?? name;
		StartMap = Addon.GetInfo( "startmap" );
	}

	public WorkshopItem( Storage.QueryItem details, BaseFileSystem files )
	{
		Key = details.Id.ToString();
		Details = details;
		Title = details.Title;
		StartMap = details.KeyValues.GetValueOrDefault( StartMapKey );

		if ( files is not null )
			Addon = new Addon( $"{Key}_{details.Updated.ToUnixTimeSeconds()}", files );
	}

	public Texture LoadPreview()
	{
		if ( Details is not null )
			return string.IsNullOrEmpty( Details.Preview ) ? null : Texture.Load( Details.Preview, false );

		return WorkshopUpload.PreviewFiles.Where( Addon.FileExists ).Select( Addon.LoadImage ).FirstOrDefault();
	}
}
