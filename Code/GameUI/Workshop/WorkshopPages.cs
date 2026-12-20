using System;
using System.Threading.Tasks;

namespace GoldSrc.GameUI;

public abstract class WorkshopListPage : PropertyPage
{
	private const int PageWide = 624;
	private const int PageTall = 464;
	private const int ItemBuffer = 5;

	private readonly Label _emptyLabel;

	private int _revision = -1;

	protected WorkshopDialog Dialog { get; }

	protected PanelListPanel List { get; }

	protected WorkshopListPage( WorkshopDialog dialog, string name ) : base( dialog.Vgui, dialog, name )
	{
		Dialog = dialog;

		SetSize( Scaled( PageWide ), Scaled( PageTall ) );

		List = new PanelListPanel( Vgui, this, "ListyList" ) { ItemBuffer = ItemBuffer };
		_emptyLabel = new Label( Vgui, this, "EmptyLabel", "" ) { MouseInputEnabled = false };

		Vgui.AddTickSignal( this );
	}

	protected IEnumerable<WorkshopItemPanel> Items => Enumerable.Range( 0, List.ItemCount ).Select( List.GetItem ).OfType<WorkshopItemPanel>();

	protected void SetEmptyText( string text )
	{
		_emptyLabel.SetText( text ?? "" );
		_emptyLabel.SetVisible( text is not null );
	}

	public override void OnTick()
	{
		if ( !Visible || Workshop.Revision == _revision )
			return;

		_revision = Workshop.Revision;

		OnLibraryChanged();
	}

	protected abstract void OnLibraryChanged();

	protected void Refresh()
	{
		foreach ( var item in Items )
			item.Refresh();
	}
}

public sealed class WorkshopCampaignGrid( WorkshopDialog dialog, PanelListPanel list ) : Panel( dialog.Vgui, list, "CampaignGrid" )
{
	private const int Spacing = 8;
	private const int RowBuffer = 5;

	public void SetCampaigns( IEnumerable<WorkshopItem> campaigns )
	{
		while ( Children.Count > 0 )
			Children[^1].Delete();

		foreach ( var campaign in campaigns )
			_ = new WorkshopItemPanel( dialog, this, campaign, WorkshopItemLayout.Grid );

		InvalidateLayout();
	}

	public override void ApplySchemeSettings()
	{
		base.ApplySchemeSettings();

		SetPaintBackgroundEnabled( false );
	}

	public override void PerformLayout()
	{
		var size = Scaled( WorkshopItemPanel.GridSize );
		var spacing = Scaled( Spacing );
		var columns = Math.Max( 1, Wide / (size + (2 * spacing)) );
		var rows = (Children.Count + columns - 1) / columns;

		for ( var i = 0; i < Children.Count; i++ )
			Children[i].SetPos( (size + spacing) * (i % columns), (size + Scaled( RowBuffer )) * (i / columns) );

		SetSize( Wide, (size + Scaled( RowBuffer )) * rows );
	}

	public override void OnSizeChanged( int wide, int tall )
	{
		base.OnSizeChanged( wide, tall );

		list.InvalidateLayout();
	}
}

public sealed class WorkshopCampaignsPage : WorkshopListPage
{
	private readonly WorkshopCampaignGrid _grid;

	public WorkshopCampaignsPage( WorkshopDialog dialog ) : base( dialog, "CampaignsPage" )
	{
		_grid = new WorkshopCampaignGrid( dialog, List );

		List.AddItem( _grid );

		LoadControlSettings( "Resource/WorkshopCampaignsPage.res" );
	}

	protected override void OnLibraryChanged()
	{
		_grid.SetCampaigns( Workshop.Campaigns );

		SetEmptyText( Workshop.Campaigns.Any() ? null : "#GameUI_Workshop_NoCampaigns" );
	}
}

public sealed class WorkshopSubscribedPage : WorkshopListPage
{
	public WorkshopSubscribedPage( WorkshopDialog dialog ) : base( dialog, "SubscribedPage" )
	{
		LoadControlSettings( "Resource/WorkshopSubscribedPage.res" );
	}

	protected override void OnLibraryChanged()
	{
		List.DeleteAllItems();

		var assets = Workshop.Assets.ToList();

		for ( var i = 0; i < assets.Count; i++ )
		{
			var panel = new WorkshopItemPanel( Dialog, this, assets[i], WorkshopItemLayout.List );

			panel.SetPriority( i, assets.Count );

			List.AddItem( panel );
		}

		SetEmptyText( assets.Count > 0 ? null : "#GameUI_Workshop_NoAssets" );
	}

	public void SetAllEnabled( bool enabled )
	{
		Workshop.SetAllEnabled( enabled );

		Refresh();
	}
}

public abstract class WorkshopQueryPage : WorkshopListPage
{
	private Storage.QueryResult _result;
	private int _generation;
	private bool _loading;

	protected abstract WorkshopItemLayout ItemLayout { get; }

	protected abstract string EmptyText { get; }

	protected WorkshopQueryPage( WorkshopDialog dialog, string name ) : base( dialog, name )
	{
	}

	protected abstract Storage.Query CreateQuery();

	public void Search()
	{
		List.DeleteAllItems();

		_result = null;
		_generation++;

		SetEmptyText( "#GameUI_Workshop_Loading" );

		_ = LoadResults( CreateQuery().Run() );
	}

	private async Task LoadResults( Task<Storage.QueryResult> query )
	{
		var generation = _generation;

		_loading = true;

		var result = await query;

		if ( Deleted || generation != _generation )
			return;

		_loading = false;
		_result = result;

		foreach ( var details in result.Items.Where( Workshop.IsWorkshopItem ) )
			List.AddItem( new WorkshopItemPanel( Dialog, this, new WorkshopItem( details, null ), ItemLayout ) );

		if ( List.ItemCount > 0 )
			SetEmptyText( null );
		else if ( !result.HasMoreResults() )
			SetEmptyText( result.Failed ? "#GameUI_Workshop_QueryFailed" : EmptyText );
	}

	public override void OnTick()
	{
		base.OnTick();

		if ( Visible && !_loading && _result is { Failed: false } && _result.HasMoreResults() && List.IsScrolledToEnd )
			_ = LoadResults( _result.GetNextResults() );
	}

	protected override void OnLibraryChanged() => Refresh();
}

public sealed class WorkshopBrowsePage : WorkshopQueryPage
{
	private const float SearchDelay = 0.5f;
	private const int ComboLines = 3;

	private static readonly (string Name, string Type)[] Types =
	[
		("#GameUI_Workshop_Type_All", null),
		("#GameUI_Workshop_Campaigns", Workshop.CampaignType),
		("#GameUI_Workshop_Upload_Content", Workshop.AssetsType)
	];

	private static readonly (string Name, Storage.SortOrder Order)[] Orders =
	[
		("#GameUI_Workshop_Sort_Popular", Storage.SortOrder.RankedByVote),
		("#GameUI_Workshop_Sort_Newest", Storage.SortOrder.RankedByPublicationDate),
		("#GameUI_Workshop_Sort_Trending", Storage.SortOrder.RankedByTrend)
	];

	private readonly TextEntry _search;
	private readonly ComboBox _type;
	private readonly ComboBox _sort;

	private float _searchTime;

	protected override WorkshopItemLayout ItemLayout => WorkshopItemLayout.Browse;

	protected override string EmptyText => "#GameUI_Workshop_NoResults";

	public WorkshopBrowsePage( WorkshopDialog dialog ) : base( dialog, "BrowsePage" )
	{
		_search = new TextEntry( Vgui, this, "Search" );
		_type = new ComboBox( Vgui, this, "Type", ComboLines, false );
		_sort = new ComboBox( Vgui, this, "Sort", ComboLines, false );

		foreach ( var (name, _) in Types )
			_type.AddItem( name );

		foreach ( var (name, _) in Orders )
			_sort.AddItem( name );

		_type.ActivateItemByRow( 0 );
		_sort.ActivateItemByRow( 0 );

		LoadControlSettings( "Resource/WorkshopBrowsePage.res" );
	}

	protected override Storage.Query CreateQuery()
	{
		var query = new Storage.Query
		{
			SearchText = _search.Text.Trim(),
			SortOrder = Orders[Math.Max( _sort.GetActiveItem(), 0 )].Order,
			KeyValues = { ["package"] = Game.Ident }
		};

		if ( Types[Math.Max( _type.GetActiveItem(), 0 )].Type is { } type )
			query.TagsRequired.Add( type );

		return query;
	}

	public override void OnMessage( Message message, Panel from )
	{
		if ( message.Name == "TextChanged" )
		{
			_searchTime = RealTime.Now + (message.Panel == _search ? SearchDelay : 0f);
			return;
		}

		base.OnMessage( message, from );
	}

	public override void OnTick()
	{
		base.OnTick();

		if ( !Visible || _searchTime == 0f || RealTime.Now < _searchTime )
			return;

		_searchTime = 0f;

		Search();
	}
}

public sealed class WorkshopMyUploadsPage : WorkshopQueryPage
{
	protected override WorkshopItemLayout ItemLayout => WorkshopItemLayout.Edit;

	protected override string EmptyText => "#GameUI_Workshop_NoUploads";

	public WorkshopMyUploadsPage( WorkshopDialog dialog ) : base( dialog, "MyUploadsPage" )
	{
		LoadControlSettings( "Resource/WorkshopMyUploadsPage.res" );
	}

	protected override Storage.Query CreateQuery() => new()
	{
		Author = Game.SteamId,
		SortOrder = Storage.SortOrder.RankedByPublicationDate,
		KeyValues = { ["package"] = Game.Ident }
	};

	protected override void OnPageShow() => Search();
}
