using System;
using GoldSrc;

namespace HalfLife;

public abstract class Plugin
{
	private static List<Plugin> _loaded = [];
	private static HashSet<string> _errors = [];

	protected Server Server { get; private set; }

	protected GlobalVars Globals => Server.Globals;

	public virtual void Precache()
	{
	}

	public virtual void ServerActivate()
	{
	}

	public virtual void StartFrame()
	{
	}

	public virtual void ClientPutInServer( Player player )
	{
	}

	public virtual void ClientDisconnect( Player player )
	{
	}

	public virtual bool ClientCommand( Player player, string command ) => false;

	public virtual void PlayerSpawn( Player player )
	{
	}

	public virtual void PlayerKilled( Player player, Edict killer, Edict inflictor )
	{
	}

	public virtual void MonsterKilled( BaseMonster monster, BaseEntity killer )
	{
	}

	public static void Load( Server server )
	{
		_loaded = [];
		_errors = [];

		foreach ( var type in Game.TypeLibrary.GetTypes<Plugin>().Where( x => !x.IsAbstract ).OrderBy( x => x.FullName, StringComparer.Ordinal ) )
		{
			var plugin = type.Create<Plugin>();

			plugin.Server = server;

			_loaded.Add( plugin );
		}

		Run( x => x.Precache() );
	}

	public static void Unload() => _loaded = [];

	public static void Run( Action<Plugin> action )
	{
		foreach ( var plugin in _loaded.Where( x => x is not null ) )
		{
			try
			{
				action( plugin );
			}
			catch ( Exception exception )
			{
				PrintError( plugin.GetType().Name, exception );
			}
		}
	}

	public static bool RunClientCommand( Player player, string command )
	{
		var handled = false;

		Run( x => handled = handled || x.ClientCommand( player, command ) );

		return handled;
	}

	public static bool IsAddonError( BaseEntity entity, Exception exception )
	{
		if ( Game.TypeLibrary.GetType( entity.GetType() ).Namespace == nameof( HalfLife ) )
			return false;

		PrintError( entity.ClassName, exception );

		return true;
	}

	private static void PrintError( string name, Exception exception )
	{
		if ( _errors.Add( $"{Workshop.ScriptRevision} {name}: {exception.Message}" ) )
			Log.Error( exception, name );
	}

	public static IEnumerable<(TypeDescription Type, string ClassName)> FindClasses<T>()
	{
		return Game.TypeLibrary.GetTypesWithAttribute<LinkEntityToClassAttribute>( false )
			.Where( x => x.Type.TargetType.IsAssignableTo( typeof( T ) ) && x.Type.Namespace != nameof( HalfLife ) )
			.Select( x => (x.Type, x.Attribute.ClassName) )
			.OrderBy( x => x.ClassName, StringComparer.Ordinal );
	}
}
